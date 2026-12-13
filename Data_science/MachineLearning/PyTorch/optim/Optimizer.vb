' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\optim\Optimizer.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports TensorKernel = Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute.ITensorCompute

Namespace optim

    ''' <summary>
    ''' 优化器基类：持有参数列表，负责清梯度、状态存取与按梯度更新参数。
    ''' </summary>
    ''' <remarks>
    ''' 更新走主机循环（直接读写参数的底层数组），不依赖后端是否提供融合优化算子；
    ''' 每次更新后都会调用 <see cref="Tensor.MarkHostModified"/>，避免设备端缓存读到过期数据。
    ''' </remarks>
    Public MustInherit Class Optimizer

        Private ReadOnly _parameters As Parameter()

        ''' <summary>学习率。</summary>
        Public Property LearningRate As Double

        ''' <summary>创建优化器。</summary>
        ''' <param name="parameters">待优化的参数</param>
        ''' <param name="learningRate">学习率</param>
        Public Sub New(parameters As IEnumerable(Of Parameter), learningRate As Double)
            If parameters Is Nothing Then
                Throw New ArgumentNullException(NameOf(parameters))
            End If

            _parameters = parameters.ToArray()

            If _parameters.Length = 0 Then
                Throw New ArgumentException("优化器至少需要一个参数", NameOf(parameters))
            End If

            Me.LearningRate = learningRate
        End Sub

        ''' <summary>被优化的参数（顺序固定，优化器状态按序号索引）。</summary>
        Public ReadOnly Property Parameters As IReadOnlyList(Of Parameter)
            Get
                Return _parameters
            End Get
        End Property

        ''' <summary>清空全部参数的梯度。</summary>
        Public Sub ZeroGrad()
            For Each parameter As Parameter In _parameters
                Call parameter.ZeroGrad()
            Next
        End Sub

        ''' <summary>执行一次参数更新（对应 <c>optimizer.step()</c>）。</summary>
        Public MustOverride Sub [Step]()

        ''' <summary>导出优化器状态（动量 / 矩估计 / 步数），可落盘到 <c>.pt</c>。</summary>
        Public Overridable Function StateDict() As PtStateDict
            Return New PtStateDict()
        End Function

        ''' <summary>从状态字典恢复优化器状态；缺失的项保持不变。</summary>
        ''' <param name="state">状态字典</param>
        Public Overridable Sub LoadStateDict(state As PtStateDict)
        End Sub

        ''' <summary>统一的算子后端。</summary>
        Protected Shared Function Kernel() As TensorKernel
            Return Tensor.computeKernel
        End Function

        ''' <summary>就地更新：<c>parameter -= scale × delta</c>。</summary>
        ''' <param name="parameter">待更新参数</param>
        ''' <param name="delta">更新方向</param>
        ''' <param name="scale">缩放系数（一般为学习率）</param>
        Protected Shared Sub ApplyDelta(parameter As Parameter, delta As Tensor, scale As Double)
            Dim values As Double() = parameter.Data.Data
            Dim direction As Double() = delta.Data

            If values.Length <> direction.Length Then
                Throw New ArgumentException(
                    $"参数 '{parameter.Name}' 共 {values.Length} 个元素，但更新量有 {direction.Length} 个")
            End If

            For i As Integer = 0 To values.Length - 1
                values(i) -= scale * direction(i)
            Next

            Call parameter.Data.MarkHostModified()
        End Sub

        ''' <summary>取形如 <c>{index}.{suffix}</c> 的状态张量；不存在时返回 <c>Nothing</c>。</summary>
        Protected Shared Function TryGetState(state As PtStateDict, index As Integer, suffix As String) As Tensor
            Dim value As Tensor = Nothing

            If state.TryGetTensor($"{index}.{suffix}", value) Then
                Return value
            End If

            Return Nothing
        End Function

    End Class

    ''' <summary>随机梯度下降（含动量 / Nesterov / 权重衰减）。</summary>
    Public Class SGD
        Inherits Optimizer

        Private ReadOnly _velocity As New Dictionary(Of Integer, Tensor)()

        ''' <summary>动量系数。</summary>
        Public Property Momentum As Double

        ''' <summary>阻尼系数。</summary>
        Public Property Dampening As Double

        ''' <summary>L2 权重衰减系数。</summary>
        Public Property WeightDecay As Double

        ''' <summary>是否使用 Nesterov 动量。</summary>
        Public Property Nesterov As Boolean

        ''' <summary>创建 SGD。</summary>
        ''' <param name="parameters">待优化参数</param>
        ''' <param name="learningRate">学习率</param>
        ''' <param name="momentum">动量系数</param>
        ''' <param name="weightDecay">权重衰减系数</param>
        ''' <param name="dampening">阻尼系数</param>
        ''' <param name="nesterov">是否使用 Nesterov 动量</param>
        Public Sub New(parameters As IEnumerable(Of Parameter), Optional learningRate As Double = 0.01,
                       Optional momentum As Double = 0.0, Optional weightDecay As Double = 0.0,
                       Optional dampening As Double = 0.0, Optional nesterov As Boolean = False)
            MyBase.New(parameters, learningRate)
            Me.Momentum = momentum
            Me.WeightDecay = weightDecay
            Me.Dampening = dampening
            Me.Nesterov = nesterov
        End Sub

        ''' <summary>执行一次更新。</summary>
        Public Overrides Sub [Step]()
            For i As Integer = 0 To Parameters.Count - 1
                Dim parameter As Parameter = Parameters(i)
                Dim gradient As Tensor = parameter.Gradient

                If gradient Is Nothing Then
                    Continue For
                End If

                If WeightDecay <> 0.0 Then
                    gradient = Kernel().Add(gradient, Kernel().MultiplyScalar(parameter.Data, WeightDecay))
                End If

                If Momentum <> 0.0 Then
                    Dim buffer As Tensor = Nothing

                    If Not _velocity.TryGetValue(i, buffer) Then
                        buffer = Tensor.Zeros(parameter.Shape)
                    End If

                    buffer = Kernel().Add(
                        Kernel().MultiplyScalar(buffer, Momentum),
                        Kernel().MultiplyScalar(gradient, 1.0 - Dampening))
                    _velocity(i) = buffer
                    gradient = If(Nesterov, Kernel().Add(gradient, Kernel().MultiplyScalar(buffer, Momentum)), buffer)
                End If

                Call ApplyDelta(parameter, gradient, LearningRate)
            Next
        End Sub

        ''' <summary>导出动量缓冲。</summary>
        Public Overrides Function StateDict() As PtStateDict
            Dim state As New PtStateDict()

            For Each item As KeyValuePair(Of Integer, Tensor) In _velocity
                Call state.Add($"{item.Key}.momentum", item.Value, PtElementType.Float32, False)
            Next

            Return state
        End Function

        ''' <summary>恢复动量缓冲。</summary>
        ''' <param name="state">状态字典</param>
        Public Overrides Sub LoadStateDict(state As PtStateDict)
            For i As Integer = 0 To Parameters.Count - 1
                Dim value As Tensor = TryGetState(state, i, "momentum")

                If value IsNot Nothing Then
                    _velocity(i) = value
                End If
            Next
        End Sub

    End Class

End Namespace
