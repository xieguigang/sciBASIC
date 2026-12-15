' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5Checkpoint.vb
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Terminal.ProgressBar.Tqdm
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Transformer.T5

    ''' <summary>
    ''' HuggingFace T5 权重名（<c>encoder.block.N.layer.0.SelfAttention.q.weight</c>）
    ''' 到本模块运行布局的映射。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 只消费"名称 → 张量"的字典，不负责读文件；调用方可以用 <c>PtFile</c>、
    ''' safetensors 或任何其他来源构造这个字典。
    ''' </para>
    ''' <para>
    ''' 映射规则：
    ''' <list type="bullet">
    ''' <item>Q/K/V：HF 为 <c>[inner_dim, d_model]</c>，按头切成 <c>[d_model, d_kv]</c>；</item>
    ''' <item>O：HF 为 <c>[d_model, inner_dim]</c>，转置成 <c>[inner_dim, d_model]</c>；</item>
    ''' <item><c>wi/wi_0/wi_1/wo</c>：HF 为 <c>[d_ff, d_model]</c> / <c>[d_model, d_ff]</c>，统一转置成运行布局；</item>
    ''' <item>相对位置偏置只在 <c>block.0</c>，全部层共享；</item>
    ''' <item><c>layer_norm.weight</c> 直接绑定 RMSNorm 的 γ（无 bias）。</item>
    ''' </list>
    ''' </para>
    ''' </remarks>
    Public Module T5Checkpoint

        ''' <summary>判断一个 state dict 是否为 HF T5 编码器布局。</summary>
        Public Function IsHuggingFace(weights As IDictionary(Of String, Tensor)) As Boolean
            If weights Is Nothing Then Return False

            Return weights.ContainsKey("shared.weight") AndAlso
                   weights.Keys.Any(Function(name) name.StartsWith("encoder.block.", StringComparison.Ordinal))
        End Function

        ''' <summary>
        ''' 把一个 HF 编码器 state dict 装入 <see cref="T5Model"/>（解码器保持为空）。
        ''' </summary>
        Public Sub LoadEncoder(model As T5Model, weights As IDictionary(Of String, Tensor), Optional strict As Boolean = True)
            If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
            If weights Is Nothing Then Throw New ArgumentNullException(NameOf(weights))
            If model.EncoderLayers.Count = 0 Then Throw New InvalidOperationException("模型没有编码器层")

            Dim config As T5Config = model.Config

            Call copy(weights, "shared.weight", model.Embedding.Weights, strict)

            Dim biasName As String = "encoder.block.0.layer.0.SelfAttention.relative_attention_bias.weight"

            Call copy(weights, biasName, model.EncoderBias.Table, strict)
            Call "load T5 checkpoint model layers".info

            For Each i As Integer In TqdmWrapper.Range(0, model.EncoderLayers.Count)
                Dim layer As T5EncoderLayer = model.EncoderLayers(i)
                Dim prefix As String = $"encoder.block.{i}.layer.0."

                Call loadHeads(weights, prefix & "SelfAttention.q.weight", layer.SelfAttention.QueryWeights, config, strict)
                Call loadHeads(weights, prefix & "SelfAttention.k.weight", layer.SelfAttention.KeyWeights, config, strict)
                Call loadHeads(weights, prefix & "SelfAttention.v.weight", layer.SelfAttention.ValueWeights, config, strict)
                Call transposeInto(weights, prefix & "SelfAttention.o.weight", layer.SelfAttention.OutputWeights, strict)

                Call copy(weights, prefix & "layer_norm.weight", layer.Norm1.Gamma, strict)

                Dim ffnPrefix As String = $"encoder.block.{i}.layer.1."

                Select Case config.FeedForward
                    Case T5FeedForwardKind.Relu
                        Call transposeInto(weights, ffnPrefix & "DenseReluDense.wi.weight", layer.FeedForward.Wi0, strict)
                        Call transposeInto(weights, ffnPrefix & "DenseReluDense.wo.weight", layer.FeedForward.Wo, strict)
                    Case Else
                        Call transposeInto(weights, ffnPrefix & "DenseReluDense.wi_0.weight", layer.FeedForward.Wi0, strict)
                        Call transposeInto(weights, ffnPrefix & "DenseReluDense.wi_1.weight", layer.FeedForward.Wi1, strict)
                        Call transposeInto(weights, ffnPrefix & "DenseReluDense.wo.weight", layer.FeedForward.Wo, strict)
                End Select

                Call copy(weights, ffnPrefix & "layer_norm.weight", layer.Norm2.Gamma, strict)
            Next

            Call copy(weights, "encoder.final_layer_norm.weight", model.EncoderNorm.Gamma, strict)
        End Sub

        ''' <summary>Q/K/V：<c>[inner, dModel]</c> → 逐头 <c>[dModel, dKv]</c>。</summary>
        Private Sub loadHeads(weights As IDictionary(Of String, Tensor), name As String,
                              targets As Tensor(), config As T5Config, strict As Boolean)
            Dim source As Tensor = Nothing

            If Not weights.TryGetValue(name, source) Then
                If strict Then Throw New KeyNotFoundException("缺少 T5 权重：" & name)
                Return
            End If

            Dim expected As Integer() = {config.InnerDim, config.DModel}

            If Not source.Shape.SequenceEqual(expected) Then
                Throw New InvalidDataException(
                    $"T5 权重 {name} 形状应为 [{String.Join(",", expected)}]，实际 [{String.Join(",", source.Shape)}]")
            End If

            Dim inner As Double() = source.Data

            For h As Integer = 0 To config.NHeads - 1
                Dim target = targets(h)
                Dim dst = target.Data
                Dim headBase As Integer = h * config.DKv

                For c As Integer = 0 To config.DModel - 1
                    Dim targetBase As Integer = c * config.DKv

                    For r As Integer = 0 To config.DKv - 1
                        dst(targetBase + r) = inner((headBase + r) * config.DModel + c)
                    Next
                Next

                Call target.MarkHostModified()
            Next
        End Sub

        ''' <summary>把 <c>[out, in]</c> 的权重转置装入 <c>[in, out]</c> 的目标张量。</summary>
        Private Sub transposeInto(weights As IDictionary(Of String, Tensor), name As String,
                                  target As Tensor, strict As Boolean)
            Dim source As Tensor = Nothing

            If Not weights.TryGetValue(name, source) Then
                If strict Then Throw New KeyNotFoundException("缺少 T5 权重：" & name)
                Return
            End If

            If target Is Nothing Then Throw New InvalidOperationException($"目标张量缺失：{name}")
            If source.Rank <> 2 OrElse target.Rank <> 2 Then
                Throw New InvalidDataException($"权重 {name} 必须是二维张量")
            End If

            Dim outDim As Integer = source.Shape(0)
            Dim inDim As Integer = source.Shape(1)

            If target.Shape(0) <> inDim OrElse target.Shape(1) <> outDim Then
                Throw New InvalidDataException(
                    $"权重 {name} 转置后应为 [{inDim},{outDim}]，目标为 [{String.Join(",", target.Shape)}]")
            End If

            Dim src = source.Data
            Dim dst = target.Data

            For o As Integer = 0 To outDim - 1
                Dim rowBase As Integer = o * inDim

                For k As Integer = 0 To inDim - 1
                    dst(k * outDim + o) = src(rowBase + k)
                Next
            Next

            Call target.MarkHostModified()
        End Sub

        Private Sub copy(weights As IDictionary(Of String, Tensor), name As String,
                         target As Tensor, strict As Boolean)
            Dim source As Tensor = Nothing

            If Not weights.TryGetValue(name, source) Then
                If strict Then Throw New KeyNotFoundException("缺少 T5 权重：" & name)
                Return
            End If

            If target Is Nothing Then Throw New InvalidOperationException($"目标张量缺失：{name}")
            If Not source.Shape.SequenceEqual(target.Shape) Then
                Throw New InvalidDataException(
                    $"T5 权重 {name} 形状不匹配：归档 [{String.Join(",", source.Shape)}]，" &
                    $"模型 [{String.Join(",", target.Shape)}]")
            End If

            Call Array.Copy(source.Data, target.Data, target.Length)
            Call target.MarkHostModified()
        End Sub

    End Module

End Namespace
