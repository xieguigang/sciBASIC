' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\optim\Adam.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace optim

    ''' <summary>Adam 优化器（权重衰减为耦合式，与 <c>torch.optim.Adam</c> 一致）。</summary>
    Public Class Adam
        Inherits Optimizer

        Private ReadOnly _firstMoment As New Dictionary(Of Integer, Tensor)()
        Private ReadOnly _secondMoment As New Dictionary(Of Integer, Tensor)()

        ''' <summary>一阶矩衰减率。</summary>
        Public Property Beta1 As Double = 0.9

        ''' <summary>二阶矩衰减率。</summary>
        Public Property Beta2 As Double = 0.999

        ''' <summary>数值稳定项。</summary>
        Public Property Eps As Double = 1.0E-08

        ''' <summary>权重衰减系数。</summary>
        Public Property WeightDecay As Double

        ''' <summary>已执行的更新次数（用于偏差校正）。</summary>
        Public Property StepCount As Long

        ''' <summary>权重衰减是否为解耦式（AdamW 为 <c>True</c>）。</summary>
        Protected Overridable ReadOnly Property DecoupledWeightDecay As Boolean
            Get
                Return False
            End Get
        End Property

        ''' <summary>创建 Adam。</summary>
        ''' <param name="parameters">待优化参数</param>
        ''' <param name="learningRate">学习率</param>
        ''' <param name="beta1">一阶矩衰减率</param>
        ''' <param name="beta2">二阶矩衰减率</param>
        ''' <param name="eps">数值稳定项</param>
        ''' <param name="weightDecay">权重衰减系数</param>
        Public Sub New(parameters As IEnumerable(Of Parameter), Optional learningRate As Double = 0.001,
                       Optional beta1 As Double = 0.9, Optional beta2 As Double = 0.999,
                       Optional eps As Double = 1.0E-08, Optional weightDecay As Double = 0.0)
            MyBase.New(parameters, learningRate)
            Me.Beta1 = beta1
            Me.Beta2 = beta2
            Me.Eps = eps
            Me.WeightDecay = weightDecay
        End Sub

        ''' <summary>执行一次更新。</summary>
        Public Overrides Sub [Step]()
            StepCount += 1

            Dim correction1 As Double = 1.0 - Beta1 ^ StepCount
            Dim correction2 As Double = 1.0 - Beta2 ^ StepCount

            For i As Integer = 0 To Parameters.Count - 1
                Dim parameter As Parameter = Parameters(i)
                Dim gradient As Tensor = parameter.Gradient

                If gradient Is Nothing Then
                    Continue For
                End If

                If WeightDecay <> 0.0 AndAlso Not DecoupledWeightDecay Then
                    gradient = Kernel().Add(gradient, Kernel().MultiplyScalar(parameter.Data, WeightDecay))
                End If

                Dim first As Tensor = Moment(_firstMoment, i, parameter.Shape)
                Dim second As Tensor = Moment(_secondMoment, i, parameter.Shape)

                first = Kernel().Add(
                    Kernel().MultiplyScalar(first, Beta1),
                    Kernel().MultiplyScalar(gradient, 1.0 - Beta1))
                second = Kernel().Add(
                    Kernel().MultiplyScalar(second, Beta2),
                    Kernel().MultiplyScalar(Kernel().Multiply(gradient, gradient), 1.0 - Beta2))

                _firstMoment(i) = first
                _secondMoment(i) = second

                Dim correctedFirst As Tensor = Kernel().MultiplyScalar(first, 1.0 / correction1)
                Dim correctedSecond As Tensor = Kernel().MultiplyScalar(second, 1.0 / correction2)
                Dim denominator As Tensor = Kernel().AddScalar(Kernel().Sqrt(correctedSecond), Eps)
                Dim direction As Tensor = Kernel().Divide(correctedFirst, denominator)

                Call ApplyDelta(parameter, direction, LearningRate)

                If DecoupledWeightDecay AndAlso WeightDecay <> 0.0 Then
                    Call ApplyDelta(parameter, parameter.Data, LearningRate * WeightDecay)
                End If
            Next
        End Sub

        Private Shared Function Moment(storage As Dictionary(Of Integer, Tensor), index As Integer,
                                       shape As Integer()) As Tensor
            Dim value As Tensor = Nothing

            If Not storage.TryGetValue(index, value) Then
                value = Tensor.Zeros(shape)
            End If

            Return value
        End Function

        ''' <summary>导出矩估计与步数。</summary>
        Public Overrides Function StateDict() As PtStateDict
            Dim state As New PtStateDict()

            For Each item As KeyValuePair(Of Integer, Tensor) In _firstMoment
                Call state.Add($"{item.Key}.exp_avg", item.Value, PtElementType.Float32, False)
            Next

            For Each item As KeyValuePair(Of Integer, Tensor) In _secondMoment
                Call state.Add($"{item.Key}.exp_avg_sq", item.Value, PtElementType.Float32, False)
            Next

            Call state.Add("step", Tensor.Scalar(StepCount), PtElementType.Int64, False)

            Return state
        End Function

        ''' <summary>恢复矩估计与步数。</summary>
        ''' <param name="state">状态字典</param>
        Public Overrides Sub LoadStateDict(state As PtStateDict)
            For i As Integer = 0 To Parameters.Count - 1
                Dim first As Tensor = TryGetState(state, i, "exp_avg")
                Dim second As Tensor = TryGetState(state, i, "exp_avg_sq")

                If first IsNot Nothing Then
                    _firstMoment(i) = first
                End If

                If second IsNot Nothing Then
                    _secondMoment(i) = second
                End If
            Next

            Dim stepTensor As Tensor = Nothing

            If state.TryGetTensor("step", stepTensor) AndAlso stepTensor.Length > 0 Then
                Me.StepCount = CLng(stepTensor.Data(0))
            End If
        End Sub

    End Class

    ''' <summary>AdamW 优化器（解耦式权重衰减，与 <c>torch.optim.AdamW</c> 一致）。</summary>
    Public Class AdamW
        Inherits Adam

        ''' <summary>创建 AdamW。</summary>
        ''' <param name="parameters">待优化参数</param>
        ''' <param name="learningRate">学习率</param>
        ''' <param name="beta1">一阶矩衰减率</param>
        ''' <param name="beta2">二阶矩衰减率</param>
        ''' <param name="eps">数值稳定项</param>
        ''' <param name="weightDecay">解耦权重衰减系数</param>
        Public Sub New(parameters As IEnumerable(Of Parameter), Optional learningRate As Double = 0.001,
                       Optional beta1 As Double = 0.9, Optional beta2 As Double = 0.999,
                       Optional eps As Double = 1.0E-08, Optional weightDecay As Double = 0.01)
            MyBase.New(parameters, learningRate, beta1, beta2, eps, weightDecay)
        End Sub

        ''' <summary>解耦式权重衰减。</summary>
        Protected Overrides ReadOnly Property DecoupledWeightDecay As Boolean
            Get
                Return True
            End Get
        End Property

    End Class

End Namespace
