' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5Attention.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace Transformer.T5

    ''' <summary>
    ''' T5 注意力：无 bias 的 Q/K/V/O 投影、可选相对位置偏置、可选因果/填充掩码。
    ''' T5 默认不乘 <c>1/√d_k</c>。
    ''' </summary>
    ''' <remarks>
    ''' Q/K/V 以逐头 <c>[dModel, dKv]</c> 存放，O 为 <c>[innerDim, dModel]</c>；
    ''' 因此 <c>innerDim = NHeads * DKv</c> 可以大于 <c>dModel</c>，与 HF 的
    ''' <c>[inner_dim, d_model]</c> 权重一一对应（加载时按头切片并转置）。
    ''' </remarks>
    Public Class T5Attention

        Private ReadOnly _dModel As Integer
        Private ReadOnly _nHeads As Integer
        Private ReadOnly _dKv As Integer
        Private ReadOnly _causal As Boolean
        Private ReadOnly _scale As Double

        Public Property QueryWeights As Tensor()
        Public Property KeyWeights As Tensor()
        Public Property ValueWeights As Tensor()
        Public Property OutputWeights As Tensor

        Private ReadOnly _qOpt As Optimizer()
        Private ReadOnly _kOpt As Optimizer()
        Private ReadOnly _vOpt As Optimizer()
        Private ReadOnly _oOpt As Optimizer

        Public Sub New(dModel As Integer, nHeads As Integer, dKv As Integer,
                       Optional causal As Boolean = False,
                       Optional scale As Double = 1.0,
                       Optional seed As Integer = 42)
            If dModel <= 0 OrElse nHeads <= 0 OrElse dKv <= 0 Then
                Throw New ArgumentException("注意力维度必须为正数")
            End If

            _dModel = dModel
            _nHeads = nHeads
            _dKv = dKv
            _causal = causal
            _scale = scale

            QueryWeights = New Tensor(nHeads - 1) {}
            KeyWeights = New Tensor(nHeads - 1) {}
            ValueWeights = New Tensor(nHeads - 1) {}
            _qOpt = New Optimizer(nHeads - 1) {}
            _kOpt = New Optimizer(nHeads - 1) {}
            _vOpt = New Optimizer(nHeads - 1) {}

            For h As Integer = 0 To nHeads - 1
                TensorOps.Seed = seed + h
                QueryWeights(h) = TensorOps.HeNormalInit(New Integer() {dModel, dKv})
                TensorOps.Seed = seed + 100 + h
                KeyWeights(h) = TensorOps.HeNormalInit(New Integer() {dModel, dKv})
                TensorOps.Seed = seed + 200 + h
                ValueWeights(h) = TensorOps.HeNormalInit(New Integer() {dModel, dKv})
                _qOpt(h) = New Optimizer(QueryWeights(h))
                _kOpt(h) = New Optimizer(KeyWeights(h))
                _vOpt(h) = New Optimizer(ValueWeights(h))
            Next

            TensorOps.Seed = seed + 300
            OutputWeights = TensorOps.HeNormalInit(New Integer() {InnerDim, dModel})
            _oOpt = New Optimizer(OutputWeights)
        End Sub

        ''' <summary>融合投影宽度 <c>NHeads * DKv</c>。</summary>
        Public ReadOnly Property InnerDim As Integer
            Get
                Return _nHeads * _dKv
            End Get
        End Property

        Public ReadOnly Property NumHeads As Integer
            Get
                Return _nHeads
            End Get
        End Property

        Public ReadOnly Property HeadSize As Integer
            Get
                Return _dKv
            End Get
        End Property

        Public Class Cache

            Public Property Input As Tensor
            Public Property QueriesInput As Tensor
            Public Property KInput As Tensor
            Public Property VInput As Tensor
            Public Property Qf As Tensor()
            Public Property Kf As Tensor()
            Public Property Vf As Tensor()
            Public Property Probs As Tensor()
            Public Property Concat As Tensor
            Public Property BiasCache As T5RelativePositionBias.Cache
            Public Property Mask As Boolean(,)
            Public Property KeyMask As Boolean(,)
            Public Property CrossAttention As Boolean
            Public Property Batch As Integer
            Public Property SeqLen As Integer

        End Class

        Private _lastCache As Cache

        Public ReadOnly Property LastCache As Cache
            Get
                Return _lastCache
            End Get
        End Property

        Public Function ForwardSelf(x As Tensor, mask As Boolean(,),
                                    biasCache As T5RelativePositionBias.Cache) As Tensor
            Return calculate(x, x, x, mask, mask, biasCache, False)
        End Function

        Public Function ForwardCross(encoderOutput As Tensor, queries As Tensor,
                                     queryMask As Boolean(,), encoderMask As Boolean(,)) As Tensor
            Return calculate(queries, encoderOutput, encoderOutput, queryMask, encoderMask, Nothing, True)
        End Function

        Private Function calculate(queries As Tensor, kInput As Tensor, vInput As Tensor,
                                   queryMask As Boolean(,), keyMask As Boolean(,),
                                   biasCache As T5RelativePositionBias.Cache,
                                   crossAttention As Boolean) As Tensor
            Dim batch As Integer = queries.Shape(0)
            Dim seqLen As Integer = queries.Shape(1)
            Dim Qf(_nHeads - 1) As Tensor
            Dim Kf(_nHeads - 1) As Tensor
            Dim Vf(_nHeads - 1) As Tensor
            Dim probs(_nHeads - 1) As Tensor
            Dim heads(_nHeads - 1) As Tensor

            For h As Integer = 0 To _nHeads - 1
                Qf(h) = TensorOps.BatchedMatMul(queries, QueryWeights(h))
                Kf(h) = TensorOps.BatchedMatMul(kInput, KeyWeights(h))
                Vf(h) = TensorOps.BatchedMatMul(vInput, ValueWeights(h))

                Dim scores = TensorOps.BatchedMatMul(Qf(h), TensorOps.TransposeLastTwo(Kf(h)))

                If _scale <> 1.0 Then scores = TensorOps.Scale(scores, _scale)

                If biasCache IsNot Nothing AndAlso _bias IsNot Nothing Then
                    Call _bias.Apply(scores, biasCache, h)
                End If

                Call applyMask(scores, queryMask, keyMask, batch, seqLen)

                probs(h) = TensorOps.SoftmaxLastDim(scores)
                heads(h) = TensorOps.BatchedMatMul(probs(h), Vf(h))
            Next

            Dim concat = TensorOps.ConcatLastDim(heads)
            Dim result = TensorOps.BatchedMatMul(concat, OutputWeights)

            _lastCache = New Cache With {
                .Input = queries,
                .QueriesInput = queries,
                .KInput = kInput,
                .VInput = vInput,
                .Qf = Qf,
                .Kf = Kf,
                .Vf = Vf,
                .Probs = probs,
                .Concat = concat,
                .BiasCache = biasCache,
                .Mask = queryMask,
                .KeyMask = keyMask,
                .CrossAttention = crossAttention,
                .Batch = batch,
                .SeqLen = seqLen
            }

            Return result
        End Function

        Public Function Backward(cache As Cache, dOut As Tensor, ByRef dEncoderOutput As Tensor) As Tensor
            If cache Is Nothing Then cache = _lastCache
            If cache Is Nothing Then Throw New InvalidOperationException("必须先执行前向传播")

            Dim dConcat As Tensor = Nothing, dWo As Tensor = Nothing
            Call TensorOps.BatchedMatMulBackward(dOut, cache.Concat, OutputWeights, dConcat, dWo)
            Call TensorOps.Accumulate(_oOpt.Gradient, dWo)

            Dim dHeads = TensorOps.SplitLastDim(dConcat, _nHeads)
            Dim dQueries As Tensor = Nothing
            Dim dEncoder As Tensor = Nothing

            For h As Integer = 0 To _nHeads - 1
                Dim dProbs As Tensor = Nothing, dVf As Tensor = Nothing
                Call TensorOps.BatchedMatMulBackward(dHeads(h), cache.Probs(h), cache.Vf(h), dProbs, dVf)

                Dim dVInput As Tensor = Nothing, dWv As Tensor = Nothing
                Call TensorOps.BatchedMatMulBackward(dVf, cache.VInput, ValueWeights(h), dVInput, dWv)
                Call TensorOps.Accumulate(_vOpt(h).Gradient, dWv)

                Dim dScores = TensorOps.SoftmaxBackward(cache.Probs(h), dProbs)
                Call zeroMasked(dScores, cache, h)

                If cache.BiasCache IsNot Nothing Then
                    Dim biasGradient = dScores
                    If _scale <> 1.0 Then biasGradient = TensorOps.Scale(dScores, _scale)
                    Call biasAccumulate(cache, h, biasGradient)
                End If

                If _scale <> 1.0 Then Call TensorOps.ScaleInPlace(dScores, _scale)

                Dim dQf As Tensor = Nothing, dKfT As Tensor = Nothing
                Call TensorOps.BatchedMatMulBackward(dScores, cache.Qf(h),
                                                     TensorOps.TransposeLastTwo(cache.Kf(h)),
                                                     dQf, dKfT)
                Dim dKf = TensorOps.TransposeLastTwo(dKfT)

                Dim dQInput As Tensor = Nothing, dWq As Tensor = Nothing
                Dim dKInput As Tensor = Nothing, dWk As Tensor = Nothing
                Call TensorOps.BatchedMatMulBackward(dQf, cache.QueriesInput, QueryWeights(h), dQInput, dWq)
                Call TensorOps.BatchedMatMulBackward(dKf, cache.KInput, KeyWeights(h), dKInput, dWk)
                Call TensorOps.Accumulate(_qOpt(h).Gradient, dWq)
                Call TensorOps.Accumulate(_kOpt(h).Gradient, dWk)

                If dQueries Is Nothing Then dQueries = TensorOps.ZerosLike(dQInput)
                Call TensorOps.Accumulate(dQueries, dQInput)

                If cache.CrossAttention Then
                    If dEncoder Is Nothing Then dEncoder = TensorOps.ZerosLike(dKInput)
                    Call TensorOps.Accumulate(dEncoder, dKInput)
                    Call TensorOps.Accumulate(dEncoder, dVInput)
                Else
                    Call TensorOps.Accumulate(dQueries, dKInput)
                    Call TensorOps.Accumulate(dQueries, dVInput)
                End If
            Next

            dEncoderOutput = dEncoder
            Return dQueries
        End Function

        Public Sub ZeroGradients()
            For h As Integer = 0 To _nHeads - 1
                _qOpt(h).ZeroGrad()
                _kOpt(h).ZeroGrad()
                _vOpt(h).ZeroGrad()
            Next
            _oOpt.ZeroGrad()
        End Sub

        Public Sub Update(learningRate As Double, updateStep As Integer)
            For h As Integer = 0 To _nHeads - 1
                _qOpt(h).MakeTrainingStep(learningRate, updateStep, QueryWeights(h))
                _kOpt(h).MakeTrainingStep(learningRate, updateStep, KeyWeights(h))
                _vOpt(h).MakeTrainingStep(learningRate, updateStep, ValueWeights(h))
            Next
            _oOpt.MakeTrainingStep(learningRate, updateStep, OutputWeights)
        End Sub

        Private Sub applyMask(scores As Tensor, queryMask As Boolean(,), keyMask As Boolean(,),
                              batch As Integer, seqLen As Integer)
            If queryMask Is Nothing AndAlso keyMask Is Nothing AndAlso Not _causal Then Return

            Dim data = scores.Data

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To seqLen - 1
                    Dim queryValid As Boolean = queryMask Is Nothing OrElse queryMask(b, i)

                    For j As Integer = 0 To seqLen - 1
                        Dim valid As Boolean = queryValid AndAlso
                                               (keyMask Is Nothing OrElse keyMask(b, j)) AndAlso
                                               (Not _causal OrElse j <= i)

                        If Not valid Then
                            data((b * seqLen + i) * seqLen + j) = If(queryValid, Double.NegativeInfinity, 0.0)
                        End If
                    Next
                Next
            Next

            Call scores.MarkHostModified()
        End Sub

        Private Sub zeroMasked(dScores As Tensor, cache As Cache, head As Integer)
            If cache.Mask Is Nothing AndAlso cache.KeyMask Is Nothing AndAlso Not _causal Then Return

            Dim data = dScores.Data
            Dim seqLen = cache.SeqLen

            For b As Integer = 0 To cache.Batch - 1
                For i As Integer = 0 To seqLen - 1
                    Dim queryValid As Boolean = cache.Mask Is Nothing OrElse cache.Mask(b, i)

                    For j As Integer = 0 To seqLen - 1
                        Dim valid As Boolean = queryValid AndAlso
                                               (cache.KeyMask Is Nothing OrElse cache.KeyMask(b, j)) AndAlso
                                               (Not _causal OrElse j <= i)

                        If Not valid Then data((b * seqLen + i) * seqLen + j) = 0.0
                    Next
                Next
            Next
        End Sub

        Private Sub biasAccumulate(cache As Cache, head As Integer, dScores As Tensor)
            If cache.BiasCache Is Nothing Then Return
            If _bias IsNot Nothing Then Call _bias.Accumulate(cache.BiasCache, head, dScores)
        End Sub

        Private _bias As T5RelativePositionBias

        Friend Property Bias As T5RelativePositionBias
            Get
                Return _bias
            End Get
            Set(value As T5RelativePositionBias)
                _bias = value
            End Set
        End Property

    End Class

End Namespace
