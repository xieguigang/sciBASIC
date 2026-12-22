' Gpt2Model —— 原版 GPT-2 的前向、反向、KV Cache 推理与权重读写。

Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualBasic.DeepLearning.LLM
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Weights
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Microsoft.VisualBasic.MachineLearning.Transformer
Imports SysIO = System.IO
Imports std = System.Math

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Gpt2

    ''' <summary>
    ''' 原版 GPT-2（GPT2LMHeadModel 结构）的完整实现：可学习位置嵌入、Pre-LayerNorm、
    ''' 因果多头自注意力、tanh 近似 GELU 前馈网络、tied LM head，以及手写反向传播。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 参数名称与 HuggingFace GPT-2 state dict 对齐（<c>transformer.wte.weight</c>、
    ''' <c>transformer.h.0.attn.c_attn.weight</c> 等），可直接从 safetensors /
    ''' pytorch_model.bin 导入权重。
    ''' </para>
    ''' <para>
    ''' 优化器梯度累加、AdamW 更新和梯度裁剪复用 <see cref="ParameterSet"/>；
    ''' 由于嵌入查表、LayerNorm 与 GELU 仍由主机循环执行，本实现的参数不走设备常驻
    ''' 更新，但批量矩阵乘、softmax 等后端算子仍可在宿主注册 CUDA 后走 GPU。
    ''' </para>
    ''' </remarks>
    Public Class Gpt2Model

        Private Const FileMagic As Integer = &H32545047 ' "GPT2" little-endian
        Private Const FileVersion As Integer = 1

        Private Const WteName As String = "transformer.wte.weight"
        Private Const WpeName As String = "transformer.wpe.weight"
        Private Const LnfWeightName As String = "transformer.ln_f.weight"
        Private Const LnfBiasName As String = "transformer.ln_f.bias"

        Private Class LayerParameters
            Public Ln1Weight As Tensor
            Public Ln1Bias As Tensor
            Public AttnWeight As Tensor
            Public AttnBias As Tensor
            Public AttnProjWeight As Tensor
            Public AttnProjBias As Tensor
            Public Ln2Weight As Tensor
            Public Ln2Bias As Tensor
            Public FcWeight As Tensor
            Public FcBias As Tensor
            Public MlpProjWeight As Tensor
            Public MlpProjBias As Tensor
        End Class

        Private Class BlockCache
            Public Training As Boolean
            Public Input As Tensor
            Public Mean1 As Double()
            Public InvStd1 As Double()
            Public Norm1 As Tensor
            Public QHeads As Tensor
            Public VHeads As Tensor
            Public KTransposed As Tensor
            Public Probs As Tensor
            Public ProbsUsed As Tensor
            Public AttnDropoutMask As Boolean()
            Public MergedContext As Tensor
            Public AttnResidDropoutMask As Boolean()
            Public Input2 As Tensor
            Public Mean2 As Double()
            Public InvStd2 As Double()
            Public Norm2 As Tensor
            Public Fc As Tensor
            Public Activation As Tensor
            Public MlpResidDropoutMask As Boolean()
        End Class

        Private Class ForwardCache
            Public Training As Boolean
            Public BatchSize As Integer
            Public SeqLen As Integer
            Public TokenIndices As Integer()
            Public PositionIndices As Integer()
            Public EmbedDropoutMask As Boolean()
            Public Blocks As New List(Of BlockCache)()
            Public FinalNormInput As Tensor
            Public FinalNormOutput As Tensor
            Public MeanF As Double()
            Public InvStdF As Double()
        End Class

        Private ReadOnly _config As Gpt2Config
        Private ReadOnly _parameters As ParameterSet
        Private ReadOnly _rng As Random
        Private ReadOnly _wte As Tensor
        Private ReadOnly _wpe As Tensor
        Private ReadOnly _layers As New List(Of LayerParameters)()
        Private ReadOnly _lnfWeight As Tensor
        Private ReadOnly _lnfBias As Tensor
        Private _lastCache As ForwardCache

        ''' <summary>
        ''' 构造随机初始化的 GPT-2 模型。
        ''' </summary>
        ''' <param name="config">GPT-2 结构配置。</param>
        ''' <param name="weightDecay">权重矩阵的解耦权重衰减系数；偏置与 LayerNorm 不衰减。</param>
        ''' <param name="seed">初始化与 dropout 使用的随机种子；为空时使用系统随机数。</param>
        Public Sub New(config As Gpt2Config,
                       Optional weightDecay As Double = 0.01,
                       Optional seed As Integer? = Nothing)

            If config Is Nothing Then Throw New ArgumentNullException(NameOf(config))
            If Double.IsNaN(weightDecay) OrElse Double.IsInfinity(weightDecay) OrElse weightDecay < 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(weightDecay), "weightDecay 必须为有限非负数")
            End If

            Call config.Validate()

            _config = config
            _rng = If(seed.HasValue, New Random(seed.Value), New Random())
            _parameters = New ParameterSet()

            _wte = AddParameter(WteName, InitializeNormal(New Integer() {config.VocabSize, config.EmbeddingSize}, 0.02), weightDecay)
            _wpe = AddParameter(WpeName, InitializeNormal(New Integer() {config.ContextLength, config.EmbeddingSize}, 0.02), weightDecay)

            Dim embedding = config.EmbeddingSize
            Dim ffn = config.EffectiveFeedForwardSize
            Dim residualStd = 0.02 / std.Sqrt(2.0 * config.NumLayers)

            For layer As Integer = 0 To config.NumLayers - 1
                Dim p As New LayerParameters()

                p.Ln1Weight = AddParameter(LayerParameterName(layer, "ln_1.weight"), InitializeConstant(New Integer() {embedding}, 1.0), 0.0)
                p.Ln1Bias = AddParameter(LayerParameterName(layer, "ln_1.bias"), New Tensor(embedding), 0.0)
                p.AttnWeight = AddParameter(LayerParameterName(layer, "attn.c_attn.weight"), InitializeNormal(New Integer() {embedding, 3 * embedding}, 0.02), weightDecay)
                p.AttnBias = AddParameter(LayerParameterName(layer, "attn.c_attn.bias"), New Tensor(3 * embedding), 0.0)
                p.AttnProjWeight = AddParameter(LayerParameterName(layer, "attn.c_proj.weight"), InitializeNormal(New Integer() {embedding, embedding}, residualStd), weightDecay)
                p.AttnProjBias = AddParameter(LayerParameterName(layer, "attn.c_proj.bias"), New Tensor(embedding), 0.0)

                p.Ln2Weight = AddParameter(LayerParameterName(layer, "ln_2.weight"), InitializeConstant(New Integer() {embedding}, 1.0), 0.0)
                p.Ln2Bias = AddParameter(LayerParameterName(layer, "ln_2.bias"), New Tensor(embedding), 0.0)
                p.FcWeight = AddParameter(LayerParameterName(layer, "mlp.c_fc.weight"), InitializeNormal(New Integer() {embedding, ffn}, 0.02), weightDecay)
                p.FcBias = AddParameter(LayerParameterName(layer, "mlp.c_fc.bias"), New Tensor(ffn), 0.0)
                p.MlpProjWeight = AddParameter(LayerParameterName(layer, "mlp.c_proj.weight"), InitializeNormal(New Integer() {ffn, embedding}, residualStd), weightDecay)
                p.MlpProjBias = AddParameter(LayerParameterName(layer, "mlp.c_proj.bias"), New Tensor(embedding), 0.0)

                _layers.Add(p)
            Next

            _lnfWeight = AddParameter(LnfWeightName, InitializeConstant(New Integer() {embedding}, 1.0), 0.0)
            _lnfBias = AddParameter(LnfBiasName, New Tensor(embedding), 0.0)
        End Sub

        ''' <summary>模型结构配置。</summary>
        Public ReadOnly Property Config As Gpt2Config
            Get
                Return _config
            End Get
        End Property

        ''' <summary>参数集合（含 AdamW 梯度累加器与动量状态）。</summary>
        Public ReadOnly Property Parameters As ParameterSet
            Get
                Return _parameters
            End Get
        End Property

        ''' <summary>可训练参数总数（tied 输出头只计一份）。</summary>
        Public ReadOnly Property TotalParameters As Long
            Get
                Return _parameters.TotalParameters
            End Get
        End Property

        ''' <summary>参数张量条目数。</summary>
        Public ReadOnly Property ParameterCount As Integer
            Get
                Return _parameters.Entries.Count
            End Get
        End Property

        ''' <summary>清零全部参数梯度累加器。</summary>
        Public Sub ZeroGradients()
            _parameters.ZeroGradients()
        End Sub

#Region "Forward / Backward"

        ''' <summary>
        ''' 批量前向传播，返回 <c>[batch, time, vocab]</c> 的 logits。
        ''' </summary>
        ''' <param name="ids">token 下标矩阵，形状 <c>[batch, time]</c>，且 <c>time &lt;= ContextLength</c>。</param>
        ''' <param name="isTraining">
        ''' 是否启用 dropout 并保留反向缓存。调用 <see cref="Backward"/> 前必须以
        ''' <see langword="True"/> 调用本方法。
        ''' </param>
        Public Function Forward(ids As Integer(,), Optional isTraining As Boolean = False) As Tensor
            If ids Is Nothing Then Throw New ArgumentNullException(NameOf(ids))

            Dim batch = ids.GetLength(0)
            Dim time = ids.GetLength(1)

            If batch <= 0 OrElse time <= 0 Then Throw New ArgumentException("输入 token 矩阵不能为空")
            If time > _config.ContextLength Then
                Throw New ArgumentException($"序列长度 {time} 超过模型上下文长度 {_config.ContextLength}", NameOf(ids))
            End If

            Dim count = batch * time
            Dim tokenIndices(count - 1) As Integer
            Dim positionIndices(count - 1) As Integer

            For b As Integer = 0 To batch - 1
                For t As Integer = 0 To time - 1
                    Dim id = ids(b, t)

                    If id < 0 OrElse id >= _config.VocabSize Then
                        Throw New ArgumentOutOfRangeException(NameOf(ids), $"token id {id} 超出词表范围 [0, {_config.VocabSize - 1}]")
                    End If

                    Dim flat = b * time + t
                    tokenIndices(flat) = id
                    positionIndices(flat) = t
                Next
            Next

            Dim tokenRows = LLMTensorOps.GatherRows(_wte, tokenIndices)
            Dim positionRows = LLMTensorOps.GatherRows(_wpe, positionIndices)
            Dim sum = TensorOpsEx.AddTensors(tokenRows, positionRows)
            Dim embedRate = If(isTraining, _config.EmbedDropout, 0.0)
            Dim embedMask As Boolean() = Nothing
            Dim embedded = TensorOpsEx.DropoutForward(sum, embedRate, embedMask, _rng)
            Dim x = Tensor.Wrap(embedded, batch, time, _config.EmbeddingSize)

            Dim cache As New ForwardCache With {
                .Training = isTraining,
                .BatchSize = batch,
                .SeqLen = time,
                .TokenIndices = tokenIndices,
                .PositionIndices = positionIndices,
                .EmbedDropoutMask = embedMask
            }

            For layer As Integer = 0 To _layers.Count - 1
                Dim blockCache As New BlockCache()
                x = ForwardBlock(_layers(layer), x, isTraining, blockCache)
                cache.Blocks.Add(blockCache)
            Next

            cache.FinalNormInput = x

            Dim meanF As Double() = Nothing
            Dim invStdF As Double() = Nothing
            Dim xf = TensorOpsEx.LayerNormForward(x, _lnfWeight, _lnfBias, meanF, invStdF, _config.LayerNormEps)
            cache.MeanF = meanF
            cache.InvStdF = invStdF
            cache.FinalNormOutput = xf

            Dim logits = TensorOps.BatchedMatMul(xf, TensorOps.TransposeLastTwo(_wte))

            _lastCache = If(isTraining, cache, Nothing)

            Return logits
        End Function

        ''' <summary>
        ''' 反向传播，把梯度累加到 <see cref="Parameters"/> 中各参数的梯度累加器。
        ''' </summary>
        ''' <param name="dLogits">对 logits 的梯度，形状与最近一次训练前向输出一致。</param>
        Public Sub Backward(dLogits As Tensor)
            Dim cache = _lastCache

            If cache Is Nothing Then
                Throw New InvalidOperationException("Backward 需要先以 isTraining:=True 调用 Forward")
            End If
            If dLogits Is Nothing Then Throw New ArgumentNullException(NameOf(dLogits))

            Dim expected As Integer() = {cache.BatchSize, cache.SeqLen, _config.VocabSize}

            If Not dLogits.Shape.SequenceEqual(expected) Then
                Throw New ArgumentException(
                    $"dLogits 形状 [{String.Join(",", dLogits.Shape)}] 与期望 [{String.Join(",", expected)}] 不一致")
            End If

            ' 输出头：logits = xf · wteᵀ，wte 同时接收输出头与词嵌入两条梯度。
            Dim wteT = TensorOps.TransposeLastTwo(_wte)
            Dim dXf As Tensor = Nothing
            Dim dWteT As Tensor = Nothing
            Call TensorOps.BatchedMatMulBackward(dLogits, cache.FinalNormOutput, wteT, dXf, dWteT)
            Call AccumulateParameter(WteName, TensorOps.TransposeLastTwo(dWteT))

            Dim dGammaF As Tensor = Nothing
            Dim dBetaF As Tensor = Nothing
            Dim dX = TensorOpsEx.LayerNormBackward(
                dXf, cache.FinalNormInput, _lnfWeight, cache.MeanF, cache.InvStdF, dGammaF, dBetaF)
            Call AccumulateParameter(LnfWeightName, dGammaF)
            Call AccumulateParameter(LnfBiasName, dBetaF)

            For layer As Integer = _layers.Count - 1 To 0 Step -1
                dX = BackwardBlock(layer, _layers(layer), cache.Blocks(layer), dX)
            Next

            Dim embedRate = If(cache.Training, _config.EmbedDropout, 0.0)
            dX = TensorOpsEx.DropoutBackward(dX, cache.EmbedDropoutMask, embedRate)

            Dim dFlat = Tensor.Wrap(dX, cache.BatchSize * cache.SeqLen, _config.EmbeddingSize)
            Call LLMTensorOps.ScatterAddRows(_parameters.Find(WteName).Gradient, cache.TokenIndices, dFlat)
            Call LLMTensorOps.ScatterAddRows(_parameters.Find(WpeName).Gradient, cache.PositionIndices, dFlat)
        End Sub

        Private Function ForwardBlock(lp As LayerParameters,
                                      x As Tensor,
                                      training As Boolean,
                                      cache As BlockCache) As Tensor

            Dim batch = x.Shape(0)
            Dim time = x.Shape(1)
            Dim embedding = _config.EmbeddingSize
            Dim heads = _config.NumHeads
            Dim headDim = _config.HeadDim
            Dim attnRate = If(training, _config.AttentionDropout, 0.0)
            Dim residRate = If(training, _config.ResidDropout, 0.0)

            cache.Training = training
            cache.Input = x

            Dim mean1 As Double() = Nothing
            Dim invStd1 As Double() = Nothing
            Dim norm1 = TensorOpsEx.LayerNormForward(x, lp.Ln1Weight, lp.Ln1Bias, mean1, invStd1, _config.LayerNormEps)
            cache.Mean1 = mean1
            cache.InvStd1 = invStd1
            cache.Norm1 = norm1

            Dim qkv = TensorOpsEx.LinearForward(norm1, lp.AttnWeight, lp.AttnBias)
            Dim parts = TensorOps.SplitLastDim(qkv, 3)
            Dim qHeads = ReshapeHeads(parts(0), batch, time, heads, headDim)
            Dim kHeads = ReshapeHeads(parts(1), batch, time, heads, headDim)
            Dim vHeads = ReshapeHeads(parts(2), batch, time, heads, headDim)
            Dim kTransposed = TensorOps.TransposeLastTwo(kHeads)

            cache.QHeads = qHeads
            cache.VHeads = vHeads
            cache.KTransposed = kTransposed

            Dim scores = TensorOps.Scale(TensorOps.BatchedMatMul(qHeads, kTransposed), 1.0 / std.Sqrt(headDim))
            Call TensorOps.MaskUpperTriangular(scores)

            Dim probs = TensorOps.SoftmaxLastDim(scores)
            cache.Probs = probs

            Dim attnMask As Boolean() = Nothing
            Dim probsUsed = TensorOpsEx.DropoutForward(probs, attnRate, attnMask, _rng)
            cache.AttnDropoutMask = attnMask
            cache.ProbsUsed = probsUsed

            Dim contextHeads = TensorOps.BatchedMatMul(probsUsed, vHeads)
            Dim mergedContext = MergeHeads(contextHeads, batch, time, heads, headDim)
            cache.MergedContext = mergedContext

            Dim attnOut = TensorOpsEx.LinearForward(mergedContext, lp.AttnProjWeight, lp.AttnProjBias)
            Dim attnResidMask As Boolean() = Nothing
            Dim attnResidual = TensorOpsEx.DropoutForward(attnOut, residRate, attnResidMask, _rng)
            cache.AttnResidDropoutMask = attnResidMask

            Dim x2 = TensorOpsEx.AddTensors(x, attnResidual)
            cache.Input2 = x2

            Dim mean2 As Double() = Nothing
            Dim invStd2 As Double() = Nothing
            Dim norm2 = TensorOpsEx.LayerNormForward(x2, lp.Ln2Weight, lp.Ln2Bias, mean2, invStd2, _config.LayerNormEps)
            cache.Mean2 = mean2
            cache.InvStd2 = invStd2
            cache.Norm2 = norm2

            Dim fc = TensorOpsEx.LinearForward(norm2, lp.FcWeight, lp.FcBias)
            cache.Fc = fc

            Dim activation = TensorOpsEx.Gelu(fc)
            cache.Activation = activation

            Dim mlpOut = TensorOpsEx.LinearForward(activation, lp.MlpProjWeight, lp.MlpProjBias)
            Dim mlpResidMask As Boolean() = Nothing
            Dim mlpResidual = TensorOpsEx.DropoutForward(mlpOut, residRate, mlpResidMask, _rng)
            cache.MlpResidDropoutMask = mlpResidMask

            Return TensorOpsEx.AddTensors(x2, mlpResidual)
        End Function

        Private Function BackwardBlock(layer As Integer,
                                       lp As LayerParameters,
                                       cache As BlockCache,
                                       dOut As Tensor) As Tensor

            Dim batch = cache.Input.Shape(0)
            Dim time = cache.Input.Shape(1)
            Dim heads = _config.NumHeads
            Dim headDim = _config.HeadDim
            Dim attnRate = If(cache.Training, _config.AttentionDropout, 0.0)
            Dim residRate = If(cache.Training, _config.ResidDropout, 0.0)

            ' ---- MLP 分支 ----
            Dim dX2Residual = dOut
            Dim dMlpOut = TensorOpsEx.DropoutBackward(dOut, cache.MlpResidDropoutMask, residRate)

            Dim dMlpProjW As Tensor = Nothing
            Dim dMlpProjB As Tensor = Nothing
            Dim dActivation = TensorOpsEx.LinearBackward(dMlpOut, cache.Activation, lp.MlpProjWeight, dMlpProjW, dMlpProjB)
            Call AccumulateParameter(LayerParameterName(layer, "mlp.c_proj.weight"), dMlpProjW)
            Call AccumulateParameter(LayerParameterName(layer, "mlp.c_proj.bias"), dMlpProjB)

            Dim dFc = TensorOpsEx.GeluBackward(dActivation, cache.Fc)

            Dim dFcW As Tensor = Nothing
            Dim dFcB As Tensor = Nothing
            Dim dNorm2 = TensorOpsEx.LinearBackward(dFc, cache.Norm2, lp.FcWeight, dFcW, dFcB)
            Call AccumulateParameter(LayerParameterName(layer, "mlp.c_fc.weight"), dFcW)
            Call AccumulateParameter(LayerParameterName(layer, "mlp.c_fc.bias"), dFcB)

            Dim dLn2W As Tensor = Nothing
            Dim dLn2B As Tensor = Nothing
            Dim dX2FromMlp = TensorOpsEx.LayerNormBackward(
                dNorm2, cache.Input2, lp.Ln2Weight, cache.Mean2, cache.InvStd2, dLn2W, dLn2B)
            Call AccumulateParameter(LayerParameterName(layer, "ln_2.weight"), dLn2W)
            Call AccumulateParameter(LayerParameterName(layer, "ln_2.bias"), dLn2B)

            Dim dX2 = TensorOpsEx.AddTensors(dX2Residual, dX2FromMlp)

            ' ---- 注意力分支 ----
            Dim dXResidual = dX2
            Dim dAttnOut = TensorOpsEx.DropoutBackward(dX2, cache.AttnResidDropoutMask, residRate)

            Dim dAttnProjW As Tensor = Nothing
            Dim dAttnProjB As Tensor = Nothing
            Dim dMerged = TensorOpsEx.LinearBackward(
                dAttnOut, cache.MergedContext, lp.AttnProjWeight, dAttnProjW, dAttnProjB)
            Call AccumulateParameter(LayerParameterName(layer, "attn.c_proj.weight"), dAttnProjW)
            Call AccumulateParameter(LayerParameterName(layer, "attn.c_proj.bias"), dAttnProjB)

            Dim dContextHeads = ReshapeHeads(dMerged, batch, time, heads, headDim)
            Dim dProbsUsed As Tensor = Nothing
            Dim dVHeads As Tensor = Nothing
            Call TensorOps.BatchedMatMulBackward(dContextHeads, cache.ProbsUsed, cache.VHeads, dProbsUsed, dVHeads)

            Dim dProbs = TensorOpsEx.DropoutBackward(dProbsUsed, cache.AttnDropoutMask, attnRate)
            Dim dScores = TensorOps.SoftmaxBackward(cache.Probs, dProbs)
            dScores = TensorOps.Scale(dScores, 1.0 / std.Sqrt(headDim))

            Dim dQHeads As Tensor = Nothing
            Dim dKTransposed As Tensor = Nothing
            Call TensorOps.BatchedMatMulBackward(dScores, cache.QHeads, cache.KTransposed, dQHeads, dKTransposed)

            Dim dKHeads = TensorOps.TransposeLastTwo(dKTransposed)
            Dim dQRaw = MergeHeads(dQHeads, batch, time, heads, headDim)
            Dim dKRaw = MergeHeads(dKHeads, batch, time, heads, headDim)
            Dim dVRaw = MergeHeads(dVHeads, batch, time, heads, headDim)
            Dim dQkv = TensorOps.ConcatLastDim(New Tensor() {dQRaw, dKRaw, dVRaw})

            Dim dAttnW As Tensor = Nothing
            Dim dAttnB As Tensor = Nothing
            Dim dNorm1 = TensorOpsEx.LinearBackward(dQkv, cache.Norm1, lp.AttnWeight, dAttnW, dAttnB)
            Call AccumulateParameter(LayerParameterName(layer, "attn.c_attn.weight"), dAttnW)
            Call AccumulateParameter(LayerParameterName(layer, "attn.c_attn.bias"), dAttnB)

            Dim dLn1W As Tensor = Nothing
            Dim dLn1B As Tensor = Nothing
            Dim dXFromAttn = TensorOpsEx.LayerNormBackward(
                dNorm1, cache.Input, lp.Ln1Weight, cache.Mean1, cache.InvStd1, dLn1W, dLn1B)
            Call AccumulateParameter(LayerParameterName(layer, "ln_1.weight"), dLn1W)
            Call AccumulateParameter(LayerParameterName(layer, "ln_1.bias"), dLn1B)

            Return TensorOpsEx.AddTensors(dXResidual, dXFromAttn)
        End Function

#End Region

#Region "KV Cache 推理"

        ''' <summary>为单序列增量解码创建 KV Cache。</summary>
        ''' <param name="maxSeq">缓存容量；&lt;= 0 时使用模型上下文长度。</param>
        Public Function CreateKvCache(Optional maxSeq As Integer = 0) As Gpt2KvCache
            Return New Gpt2KvCache(_config, maxSeq)
        End Function

        ''' <summary>
        ''' 带 KV Cache 的单序列前向传播：把 <paramref name="ids"/> 追加到缓存并返回
        ''' <c>[time, vocab]</c> 的 logits。
        ''' </summary>
        ''' <remarks>
        ''' 第一次调用传入完整 prompt，此后每次传入一个新 token 即可实现 O(t) 单步解码。
        ''' 该路径关闭 dropout，不构建训练反向缓存。
        ''' </remarks>
        public Function ForwardCached(ids As Integer(), cache As Gpt2KvCache) As Tensor
            If ids Is Nothing OrElse ids.Length = 0 Then Throw New ArgumentException("输入 token 不能为空", NameOf(ids))
            If cache Is Nothing Then Throw New ArgumentNullException(NameOf(cache))

            If cache.NumLayers <> _config.NumLayers OrElse cache.EmbeddingSize <> _config.EmbeddingSize Then
                Throw New ArgumentException("KV Cache 与当前模型的层数或嵌入维度不一致", NameOf(cache))
            End If

            Dim time = ids.Length
            Dim start = cache.Length
            Dim total = start + time

            If total > cache.MaxSeq Then
                Throw new ArgumentException($"追加 {time} 个 token 后总长度 {total} 超过 KV Cache 容量 {cache.MaxSeq}", NameOf(cache))
            End If

            For i As Integer = 0 To time - 1
                If ids(i) < 0 OrElse ids(i) >= _config.VocabSize Then
                    Throw New ArgumentOutOfRangeException(NameOf(ids), $"token id {ids(i)} 超出词表范围")
                End If
            Next

            Dim tokenRows = LLMTensorOps.GatherRows(_wte, ids)
            Dim positionIndices(time - 1) As Integer

            For i As Integer = 0 To time - 1
                positionIndices(i) = start + i
            Next

            Dim positionRows = LLMTensorOps.GatherRows(_wpe, positionIndices)
            Dim x = TensorOpsEx.AddTensors(tokenRows, positionRows)

            For layer As Integer = 0 To _layers.Count - 1
                x = ForwardBlockCached(_layers(layer), x, layer, cache, start, time, total)
            Next

            Dim meanF As Double() = Nothing
            Dim invStdF As Double() = Nothing
            Dim xf = TensorOpsEx.LayerNormForward(x, _lnfWeight, _lnfBias, meanF, invStdF, _config.LayerNormEps)
            Dim logits = TensorOps.BatchedMatMul(xf, TensorOps.TransposeLastTwo(_wte))

            cache.Length = total

            Return logits
        End Function

        Private Function ForwardBlockCached(lp As LayerParameters,
                                            x As Tensor,
                                            layer As Integer,
                                            cache As Gpt2KvCache,
                                            startPos As Integer,
                                            time As Integer,
                                            totalLen As Integer) As Tensor

            Dim embedding = _config.EmbeddingSize
            Dim heads = _config.NumHeads
            Dim headDim = _config.HeadDim

            Dim mean1 As Double() = Nothing
            Dim invStd1 As Double() = Nothing
            Dim norm1 = TensorOpsEx.LayerNormForward(x, lp.Ln1Weight, lp.Ln1Bias, mean1, invStd1, _config.LayerNormEps)

            Dim qkv = TensorOpsEx.LinearForward(norm1, lp.AttnWeight, lp.AttnBias)
            Dim parts = TensorOps.SplitLastDim(qkv, 3)
            Dim qHeads = ReshapeHeadsSingle(parts(0), time, heads, headDim)
            Dim kHeads = ReshapeHeadsSingle(parts(1), time, heads, headDim)
            Dim vHeads = ReshapeHeadsSingle(parts(2), time, heads, headDim)

            Dim kCache = cache.K(layer)
            Dim vCache = cache.V(layer)
            Dim kData = kHeads.Data
            Dim vData = vHeads.Data

            For h As Integer = 0 To heads - 1
                For ti As Integer = 0 To time - 1
                    Dim pos = startPos + ti
                    Dim srcBase = (h * time + ti) * headDim
                    Dim dstBase = pos * embedding + h * headDim

                    Call Array.Copy(kData, srcBase, kCache, dstBase, headDim)
                    Call Array.Copy(vData, srcBase, vCache, dstBase, headDim)
                Next
            Next

            ' 把截至当前的位置缓存整理成 [heads, totalLen, headDim] 供批量注意力使用。
            Dim kFull As New Tensor(heads, totalLen, headDim)
            Dim vFull As New Tensor(heads, totalLen, headDim)
            Dim kFullData = kFull.Data
            Dim vFullData = vFull.Data

            For h As Integer = 0 To heads - 1
                For pos As Integer = 0 To totalLen - 1
                    Dim srcBase = pos * embedding + h * headDim
                    Dim dstBase = (h * totalLen + pos) * headDim

                    Call Array.Copy(kCache, srcBase, kFullData, dstBase, headDim)
                    Call Array.Copy(vCache, srcBase, vFullData, dstBase, headDim)
                Next
            Next

            Call kFull.MarkHostModified()
            Call vFull.MarkHostModified()

            Dim scores = TensorOps.Scale(
                TensorOps.BatchedMatMul(qHeads, TensorOps.TransposeLastTwo(kFull)),
                1.0 / std.Sqrt(headDim))
            Call ApplyCausalMask(scores, startPos, totalLen)

            Dim probs = TensorOps.SoftmaxLastDim(scores)
            Dim contextHeads = TensorOps.BatchedMatMul(probs, vFull)
            Dim merged = MergeHeadsSingle(contextHeads, time, heads, headDim)

            Dim attnOut = TensorOpsEx.LinearForward(merged, lp.AttnProjWeight, lp.AttnProjBias)
            Dim x2 = TensorOpsEx.AddTensors(x, attnOut)

            Dim mean2 As Double() = Nothing
            Dim invStd2 As Double() = Nothing
            Dim norm2 = TensorOpsEx.LayerNormForward(x2, lp.Ln2Weight, lp.Ln2Bias, mean2, invStd2, _config.LayerNormEps)
            Dim fc = TensorOpsEx.LinearForward(norm2, lp.FcWeight, lp.FcBias)
            Dim activation = TensorOpsEx.Gelu(fc)
            Dim mlpOut = TensorOpsEx.LinearForward(activation, lp.MlpProjWeight, lp.MlpProjBias)

            Return TensorOpsEx.AddTensors(x2, mlpOut)
        End Function

        ''' <summary>对新追加的 query 行应用因果掩码（query 起始位置为 <paramref name="queryStart"/>）。</summary>
        Private Shared Sub ApplyCausalMask(scores As Tensor, queryStart As Integer, keyLen As Integer)
            Dim heads = scores.Shape(0)
            Dim queries = scores.Shape(1)
            Dim keys = scores.Shape(2)

            If keys <> keyLen Then
                Throw New ArgumentException($"注意力分数键长 {keys} 与期望 {keyLen} 不一致")
            End If

            Dim data = scores.Data

            For h As Integer = 0 To heads - 1
                For qi As Integer = 0 To queries - 1
                    Dim maxKey = queryStart + qi

                    For kj As Integer = maxKey + 1 To keys - 1
                        data((h * queries + qi) * keys + kj) = Double.NegativeInfinity
                    Next
                Next
            Next

            Call scores.MarkHostModified()
        End Sub

#End Region

#Region "保存 / 加载 / HuggingFace 权重"

        ''' <summary>
        ''' 把配置与全部参数保存为单个 <c>.gpt2</c> 文件（小端二进制）。
        ''' </summary>
        public Sub Save(path As String)
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("保存路径不能为空", NameOf(path))

            Using stream As New SysIO.FileStream(path, SysIO.FileMode.Create, SysIO.FileAccess.Write)
                Using writer As New SysIO.BinaryWriter(stream)
                    Call writer.Write(FileMagic)
                    Call writer.Write(FileVersion)
                    Call WriteConfig(writer, _config)
                    Call writer.Write(_parameters.Entries.Count)

                    For Each entry In _parameters.Entries
                        Call writer.Write(entry.Name)
                        Call writer.Write(entry.Value.Rank)

                        For i As Integer = 0 To entry.Value.Rank - 1
                            Call writer.Write(entry.Value.Shape(i))
                        Next

                        Dim data = entry.Value.Data

                        For i As Integer = 0 To data.Length - 1
                            Call writer.Write(data(i))
                        Next
                    Next
                End Using
            End Using
        End Sub

        ''' <summary>从 <see cref="Save"/> 写出的文件恢复 GPT-2 模型。</summary>
        Public Shared Function Load(path As String, Optional seed As Integer? = Nothing) As Gpt2Model
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("加载路径不能为空", NameOf(path))
            If Not SysIO.File.Exists(path) Then Throw New SysIO.FileNotFoundException("找不到 GPT-2 权重文件", path)

            Using stream As New SysIO.FileStream(path, SysIO.FileMode.Open, SysIO.FileAccess.Read)
                Using reader As New SysIO.BinaryReader(stream)
                    Try
                        If reader.ReadInt32() <> FileMagic Then
                            Throw New SysIO.InvalidDataException("文件头不匹配，不是本实现导出的 GPT-2 文件")
                        End If

                        Dim version = reader.ReadInt32()

                        If version <> FileVersion Then
                            Throw New SysIO.InvalidDataException($"不支持的 GPT-2 文件版本：{version}")
                        End If

                        Dim config = ReadConfig(reader)

                        Try
                            Call config.Validate()
                        Catch ex As ArgumentException
                            Throw New SysIO.InvalidDataException("GPT-2 文件中的配置不合法", ex)
                        End Try

                        Dim model As New Gpt2Model(config, weightDecay:=0.01, seed:=seed)
                        Dim count = reader.ReadInt32()

                        If count <> model.Parameters.Entries.Count Then
                            Throw New SysIO.InvalidDataException(
                                $"参数条目数量不匹配：文件 {count}，模型 {model.Parameters.Entries.Count}")
                        End If

                        Dim restored As New HashSet(Of String)(StringComparer.Ordinal)

                        For i As Integer = 0 To count - 1
                            Dim name = reader.ReadString()
                            Dim rank = reader.ReadInt32()

                            If rank <= 0 Then Throw New SysIO.InvalidDataException($"参数 '{name}' 的秩非法：{rank}")

                            Dim shape(rank - 1) As Integer
                            Dim length As Long = 1

                            For d As Integer = 0 To rank - 1
                                shape(d) = reader.ReadInt32()
                                If shape(d) < 0 Then Throw New SysIO.InvalidDataException($"参数 '{name}' 的形状包含负数")
                                length *= shape(d)
                            Next

                            If length > Integer.MaxValue Then
                                Throw New SysIO.InvalidDataException($"参数 '{name}' 的元素个数超过数组上限")
                            End If

                            Dim data(CInt(length) - 1) As Double

                            For j As Integer = 0 To data.Length - 1
                                data(j) = reader.ReadDouble()
                            Next

                            Dim entry = model.Parameters.Find(name)

                            If entry Is Nothing Then
                                Throw New SysIO.InvalidDataException($"文件中包含未知参数 '{name}'")
                            End If
                            If Not entry.Value.Shape.SequenceEqual(shape) Then
                                Throw New SysIO.InvalidDataException(
                                    $"参数 '{name}' 形状不匹配：文件 [{String.Join(",", shape)}]，模型 [{String.Join(",", entry.Value.Shape)}]")
                            End If

                            Call Array.Copy(data, entry.Value.Data, data.Length)
                            Call entry.Value.MarkHostModified()
                            Call restored.Add(name)
                        Next

                        If restored.Count <> model.Parameters.Entries.Count Then
                            Throw New SysIO.InvalidDataException("GPT-2 文件不完整，存在缺失参数")
                        End If

                        Return model
                    Catch ex As SysIO.EndOfStreamException
                        Throw New SysIO.InvalidDataException("GPT-2 权重文件被截断", ex)
                    End Try
                End Using
            End Using
        End Function

        ''' <summary>
        ''' 从 HuggingFace GPT-2 模型目录加载配置与权重（safetensors / pytorch_model.bin / ONNX）。
        ''' </summary>
        ''' <remarks>
        ''' 要求目录内存在 <c>config.json</c>；权重名称支持带或不带 <c>transformer.</c> 前缀。
        ''' 本方法只加载模型，不加载分词器；文本生成请另行构造 <c>GptTokenizer</c>。
        ''' </remarks>
        Public Shared Function LoadHuggingFace(directory As String, Optional seed As Integer? = Nothing) As Gpt2Model
            If String.IsNullOrWhiteSpace(directory) Then Throw New ArgumentException("模型目录不能为空", NameOf(directory))
            If Not SysIO.Directory.Exists(directory) Then
                Throw New SysIO.DirectoryNotFoundException($"GPT-2 模型目录不存在：{directory}")
            End If

            Dim configPath = SysIO.Path.Combine(directory, "config.json")

            If Not SysIO.File.Exists(configPath) Then
                Throw New SysIO.FileNotFoundException("GPT-2 模型目录缺少 config.json", configPath)
            End If

            Dim config = Gpt2Config.FromHuggingFaceJson(SysIO.File.ReadAllText(configPath))
            Dim model As New Gpt2Model(config, weightDecay:=0.01, seed:=seed)
            Dim store = ModelWeightStore.Open(directory)
            Dim weights = store.LoadWeights()

            Call model.LoadHuggingFaceWeights(weights)

            Return model
        End Function

        ''' <summary>
        ''' 把 HuggingFace GPT-2 权重集合载入当前模型，校验名称、形状与 tied LM head 一致性。
        ''' </summary>
        public Sub LoadHuggingFaceWeights(weights As HuggingFaceWeightSet)
            If weights Is Nothing Then Throw New ArgumentNullException(NameOf(weights))

            For Each entry In _parameters.Entries
                Dim source = FindHuggingFaceWeight(weights, entry.Name)

                If source Is Nothing Then
                    Throw New SysIO.InvalidDataException($"HuggingFace 权重缺少参数 '{entry.Name}'")
                End If

                Dim tensor = source.GetTensor()

                If Not tensor.Shape.SequenceEqual(entry.Value.Shape) Then
                    Throw New SysIO.InvalidDataException(
                        $"参数 '{entry.Name}' 形状不匹配：权重 [{String.Join(",", tensor.Shape)}]，模型 [{String.Join(",", entry.Value.Shape)}]")
                End If

                Call Array.Copy(tensor.Data, entry.Value.Data, tensor.Length)
                Call entry.Value.MarkHostModified()
            Next

            Dim lmHead As SafeTensorEntry = Nothing
            If weights.TryGetEntry("lm_head.weight", lmHead) Then
                Dim lm = lmHead.GetTensor()
                Dim expected As Integer() = {_config.VocabSize, _config.EmbeddingSize}

                If Not lm.Shape.SequenceEqual(expected) Then
                    Throw New SysIO.InvalidDataException(
                        $"lm_head.weight 形状 [{String.Join(",", lm.Shape)}] 与期望 [{String.Join(",", expected)}] 不一致")
                End If

                Dim wteData = _wte.Data
                Dim lmData = lm.Data
                Dim maxDiff As Double = 0.0

                For i As Integer = 0 To wteData.Length - 1
                    maxDiff = std.Max(maxDiff, std.Abs(wteData(i) - lmData(i)))
                Next

                If maxDiff > 0.00001 Then
                    Throw New NotSupportedException("检测到未与 wte 共享权重的 lm_head.weight；本实现仅支持 tied LM head")
                End If
            End If

            Call ZeroGradients()
        End Sub

        Private Shared Function FindHuggingFaceWeight(weights As HuggingFaceWeightSet, name As String) As SafeTensorEntry
            Dim entry As SafeTensorEntry = Nothing

            If weights.TryGetEntry(name, entry) Then Return entry

            Const prefix As String = "transformer."

            If name.StartsWith(prefix, StringComparison.Ordinal) Then
                Dim shortName = name.Substring(prefix.Length)
                If weights.TryGetEntry(shortName, entry) Then Return entry
            End If

            Return Nothing
        End Function

        Private Shared Sub WriteConfig(writer As SysIO.BinaryWriter, config As Gpt2Config)
            Call writer.Write(config.VocabSize)
            Call writer.Write(config.ContextLength)
            Call writer.Write(config.EmbeddingSize)
            Call writer.Write(config.NumLayers)
            Call writer.Write(config.NumHeads)
            Call writer.Write(config.FeedForwardSize)
            Call writer.Write(config.LayerNormEps)
            Call writer.Write(config.EmbedDropout)
            Call writer.Write(config.ResidDropout)
            Call writer.Write(config.AttentionDropout)
        End Sub

        Private Shared Function ReadConfig(reader As SysIO.BinaryReader) As Gpt2Config
            Return New Gpt2Config With {
                .VocabSize = reader.ReadInt32(),
                .ContextLength = reader.ReadInt32(),
                .EmbeddingSize = reader.ReadInt32(),
                .NumLayers = reader.ReadInt32(),
                .NumHeads = reader.ReadInt32(),
                .FeedForwardSize = reader.ReadInt32(),
                .LayerNormEps = reader.ReadDouble(),
                .EmbedDropout = reader.ReadDouble(),
                .ResidDropout = reader.ReadDouble(),
                .AttentionDropout = reader.ReadDouble()
            }
        End Function

#End Region

#Region "参数与形状辅助"

        Private Function AddParameter(name As String, value As Tensor, weightDecay As Double) As Tensor
            Call _parameters.Add(name, value, weightDecay, deviceResident:=False)
            Return value
        End Function

        Private Sub AccumulateParameter(name As String, grad As Tensor)
            If grad Is Nothing Then Return

            Dim entry = _parameters.Find(name)

            If entry Is Nothing Then Throw New InvalidOperationException($"未登记的参数 '{name}'")

            Call TensorOps.Accumulate(entry.Gradient, grad)
        End Sub

        Private Shared Function LayerParameterName(layer As Integer, suffix As String) As String
            Return $"transformer.h.{layer}.{suffix}"
        End Function

        Private Function InitializeNormal(shape As Integer(), stdDev As Double) As Tensor
            Dim result As New Tensor(shape)
            Dim data = result.Data

            For i As Integer = 0 To data.Length - 1
                Dim u1 = 1.0 - _rng.NextDouble()
                Dim u2 = _rng.NextDouble()
                data(i) = stdDev * std.Sqrt(-2.0 * std.Log(u1)) * std.Cos(2.0 * std.PI * u2)
            Next

            Call result.MarkHostModified()

            Return result
        End Function

        Private Shared Function InitializeConstant(shape As Integer(), value As Double) As Tensor
            Dim result As New Tensor(shape)

            If value <> 0.0 Then
                Call Array.Fill(result.Data, value)
            End If

            Call result.MarkHostModified()

            Return result
        End Function

        ''' <summary>[batch, time, channels] → [batch, heads, time, headDim]。</summary>
        Private Shared Function ReshapeHeads(source As Tensor, batch As Integer, time As Integer,
                                             heads As Integer, headDim As Integer) As Tensor

            Dim channels = heads * headDim
            Dim result As New Tensor(batch, heads, time, headDim)
            Dim src = source.Data
            Dim dst = result.Data

            For b As Integer = 0 To batch - 1
                For t As Integer = 0 To time - 1
                    Dim srcBase = (b * time + t) * channels

                    For h As Integer = 0 To heads - 1
                        Dim dstBase = ((b * heads + h) * time + t) * headDim
                        Call Array.Copy(src, srcBase + h * headDim, dst, dstBase, headDim)
                    Next
                Next
            Next

            Call result.MarkHostModified()

            Return result
        End Function

        ''' <summary>[batch, heads, time, headDim] → [batch, time, channels]。</summary>
        Private Shared Function MergeHeads(source As Tensor, batch As Integer, time As Integer,
                                          heads As Integer, headDim As Integer) As Tensor

            Dim channels = heads * headDim
            Dim result As New Tensor(batch, time, channels)
            Dim src = source.Data
            Dim dst = result.Data

            For b As Integer = 0 To batch - 1
                For h As Integer = 0 To heads - 1
                    For t As Integer = 0 To time - 1
                        Dim srcBase = ((b * heads + h) * time + t) * headDim
                        Dim dstBase = (b * time + t) * channels + h * headDim
                        Call Array.Copy(src, srcBase, dst, dstBase, headDim)
                    Next
                Next
            Next

            Call result.MarkHostModified()

            Return result
        End Function

        ''' <summary>[time, channels] → [heads, time, headDim]，用于单序列 KV Cache 推理。</summary>
        Private Shared Function ReshapeHeadsSingle(source As Tensor, time As Integer,
                                                  heads As Integer, headDim As Integer) As Tensor

            Dim result As New Tensor(heads, time, headDim)
            Dim src = source.Data
            Dim dst = result.Data

            For t As Integer = 0 To time - 1
                For h As Integer = 0 To heads - 1
                    Dim srcBase = (t * heads + h) * headDim
                    Dim dstBase = (h * time + t) * headDim
                    Call Array.Copy(src, srcBase, dst, dstBase, headDim)
                Next
            Next

            Call result.MarkHostModified()

            Return result
        End Function

        ''' <summary>[heads, time, headDim] → [time, channels]，用于单序列 KV Cache 推理。</summary>
        Private Shared Function MergeHeadsSingle(source As Tensor, time As Integer,
                                                heads As Integer, headDim As Integer) As Tensor

            Dim channels = heads * headDim
            Dim result As New Tensor(time, channels)
            Dim src = source.Data
            Dim dst = result.Data

            For h As Integer = 0 To heads - 1
                For t As Integer = 0 To time - 1
                    Dim srcBase = (h * time + t) * headDim
                    Dim dstBase = t * channels + h * headDim
                    Call Array.Copy(src, srcBase, dst, dstBase, headDim)
                Next
            Next

            Call result.MarkHostModified()

            Return result
        End Function

#End Region

        ''' <summary>输出模型规模摘要。</summary>
        Public Overrides Function ToString() As String
            Return $"{_config}; params={TotalParameters:N0}"
        End Function

    End Class

End Namespace
