' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5FeedForward.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Transformer.T5

    ''' <summary>
    ''' T5 前馈网络，支持两种变体：
    ''' <c>relu(wi(x)) · wo</c> 与 <c>(gelu(wi_0(x)) ⊙ wi_1(x)) · wo</c>。
    ''' </summary>
    Public Class T5FeedForward

        Public Property Kind As T5FeedForwardKind

        ''' <summary>门控变体的上投影 <c>wi_1</c>；<see cref="T5FeedForwardKind.Relu"/> 时为 Nothing。</summary>
        Public Property Wi1 As Tensor

        ''' <summary>门控变体的激活投影 <c>wi_0</c>，或 relu 变体的 <c>wi</c>。</summary>
        Public Property Wi0 As Tensor

        Public Property Wo As Tensor

        Private ReadOnly _i0Opt As Optimizer
        Private ReadOnly _i1Opt As Optimizer
        Private ReadOnly _oOpt As Optimizer

        Public Sub New(dModel As Integer, dff As Integer, kind As T5FeedForwardKind,
                       Optional seed As Integer = 42)
            Me.Kind = kind

            TensorOps.Seed = seed
            Wi0 = TensorOps.HeNormalInit(New Integer() {dModel, dff})

            If kind = T5FeedForwardKind.GatedGelu Then
                TensorOps.Seed = seed + 1
                Wi1 = TensorOps.HeNormalInit(New Integer() {dModel, dff})
                _i1Opt = New Optimizer(Wi1)
            End If

            TensorOps.Seed = seed + 2
            Wo = TensorOps.HeNormalInit(New Integer() {dff, dModel})

            _i0Opt = New Optimizer(Wi0)
            _oOpt = New Optimizer(Wo)
        End Sub

        Public Class Cache

            Public Property Input As Tensor
            Public Property Gate As Tensor
            Public Property Up As Tensor
            Public Property Activation As Tensor

        End Class

        Private _lastCache As Cache

        Public ReadOnly Property LastCache As Cache
            Get
                Return _lastCache
            End Get
        End Property

        Public Function Forward(x As Tensor) As Tensor
            Dim pre = TensorOps.BatchedMatMul(x, Wi0)

            If Kind = T5FeedForwardKind.Relu Then
                Dim activated = TensorOps.ElementwiseMultiply(pre, TensorOps.Heaviside(pre))
                Dim y = TensorOps.BatchedMatMul(activated, Wo)

                _lastCache = New Cache With {
                    .Input = x,
                    .Gate = pre,
                    .Up = Nothing,
                    .Activation = activated
                }

                Return y
            End If

            Dim up = TensorOps.BatchedMatMul(x, Wi1)
            Dim gelu = TensorOpsEx.Gelu(pre)
            Dim a = gelu.Data
            Dim u = up.Data
            Dim resultActivation = New Tensor(pre.Shape)
            Dim dst = resultActivation.Data

            For i As Integer = 0 To a.Length - 1
                dst(i) = a(i) * u(i)
            Next

            Call resultActivation.MarkHostModified()

            Dim gated = TensorOps.BatchedMatMul(resultActivation, Wo)

            _lastCache = New Cache With {
                .Input = x,
                .Gate = pre,
                .Up = up,
                .Activation = resultActivation
            }

            Return gated
        End Function

        Public Function Backward(cache As Cache, dOut As Tensor) As Tensor
            If cache Is Nothing Then cache = _lastCache
            If cache Is Nothing Then Throw New InvalidOperationException("必须先执行前向传播")

            Dim dActivation As Tensor = Nothing, dWo As Tensor = Nothing
            Call TensorOps.BatchedMatMulBackward(dOut, cache.Activation, Wo, dActivation, dWo)
            Call TensorOps.Accumulate(_oOpt.Gradient, dWo)

            If Kind = T5FeedForwardKind.Relu Then
                Dim dPre = TensorOps.ElementwiseMultiply(dActivation, TensorOps.Heaviside(cache.Gate))
                Dim dX As Tensor = Nothing, dWi As Tensor = Nothing

                Call TensorOps.BatchedMatMulBackward(dPre, cache.Input, Wi0, dX, dWi)
                Call TensorOps.Accumulate(_i0Opt.Gradient, dWi)

                Return dX
            End If

            Dim dAct As Double() = dActivation.Data
            Dim gate = cache.Gate
            Dim up = cache.Up
            Dim g = gate.Data
            Dim u = up.Data
            Dim gelu = TensorOpsEx.Gelu(gate)
            Dim geluData = gelu.Data
            Dim dGatePre = New Tensor(gate.Shape)
            Dim dUpTensor = New Tensor(up.Shape)
            Dim dGateData = dGatePre.Data
            Dim dUpData = dUpTensor.Data

            For i As Integer = 0 To dAct.Length - 1
                dUpData(i) = dAct(i) * geluData(i)
                dGateData(i) = dAct(i) * u(i)
            Next

            Call dGatePre.MarkHostModified()
            Call dUpTensor.MarkHostModified()

            Dim dGate = TensorOpsEx.GeluBackward(dGatePre, gate)
            Dim dX0 As Tensor = Nothing, dWi0 As Tensor = Nothing
            Dim dX1 As Tensor = Nothing, dWi1 As Tensor = Nothing

            Call TensorOps.BatchedMatMulBackward(dGate, cache.Input, Wi0, dX0, dWi0)
            Call TensorOps.BatchedMatMulBackward(dUpTensor, cache.Input, Wi1, dX1, dWi1)
            Call TensorOps.Accumulate(_i0Opt.Gradient, dWi0)
            Call TensorOps.Accumulate(_i1Opt.Gradient, dWi1)

            Call TensorOps.Accumulate(dX0, dX1)

            Return dX0
        End Function

        Public Sub ZeroGradients()
            _i0Opt.ZeroGrad()

            If _i1Opt IsNot Nothing Then _i1Opt.ZeroGrad()

            _oOpt.ZeroGrad()
        End Sub

        Public Sub Update(learningRate As Double, updateStep As Integer)
            _i0Opt.MakeTrainingStep(learningRate, updateStep, Wi0)

            If _i1Opt IsNot Nothing Then _i1Opt.MakeTrainingStep(learningRate, updateStep, Wi1)

            _oOpt.MakeTrainingStep(learningRate, updateStep, Wo)
        End Sub

    End Class

End Namespace
