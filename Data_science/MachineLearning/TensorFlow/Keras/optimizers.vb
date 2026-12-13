' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/optimizers.vb
'
'  优化器：SGD / Adam / AdamW / RMSprop。
'  更新在主机数组上就地完成，随后调用 MarkHostModified() 使设备端缓存失效。
' /********************************************************************************/

Imports System.Text.Json.Nodes
Imports std = System.Math

Namespace Keras
    Public Module optimizers

    ''' <summary>单个权重的优化器状态槽。</summary>
    Public Class OptimizerState

        Friend Momentum As Tensor
        Friend Velocity As Tensor
        Friend MomentumF As TensorF
        Friend VelocityF As TensorF

    End Class

    ''' <summary>
    ''' 优化器基类（对应 <c>keras.optimizers.Optimizer</c>）。
    ''' </summary>
    ''' <remarks>
    ''' 与 PyTorch 的优化器不同，这里不在构造时固定参数列表，而是每步接收
    ''' <see cref="Weight"/> 集合（与 Keras 的 <c>apply_gradients</c> 一致），
    ''' 状态按权重引用惰性创建。
    ''' </remarks>
    Public MustInherit Class Optimizer

        Private ReadOnly _states As New Dictionary(Of Weight, OptimizerState)()

        ''' <summary>学习率。</summary>
        Public Property LearningRate As Double

        ''' <summary>已执行的更新步数（Adam 偏差校正用）。</summary>
        Public Property Iterations As Integer

        ''' <summary>优化器名（存档 / 日志用）。</summary>
        Public MustOverride ReadOnly Property Name As String

        ''' <summary>创建优化器。</summary>
        ''' <param name="learningRate">学习率</param>
        Protected Sub New(learningRate As Double)
            Me.LearningRate = learningRate
        End Sub

        ''' <summary>按各自梯度更新一批权重。</summary>
        Public MustOverride Sub ApplyGradients(weights As IReadOnlyList(Of Weight))

        ''' <summary>清空全部权重的梯度。</summary>
        Public Overridable Sub ZeroGrad(weights As IReadOnlyList(Of Weight))
            For Each weight As Weight In weights
                Call weight.ZeroGrad()
            Next
        End Sub

        ''' <summary>导出配置。</summary>
        Public Overridable Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("learning_rate") = JsonValue.Create(LearningRate)
            Return config
        End Function

        ''' <summary>取得（必要时创建）某个权重的状态槽。</summary>
        Protected Function GetState(weight As Weight) As OptimizerState
            Dim state As OptimizerState = Nothing

            If Not _states.TryGetValue(weight, state) Then
                state = New OptimizerState()
                _states(weight) = state
            End If

            Return state
        End Function

        ''' <summary>按参数形状创建零张量。</summary>
        Protected Shared Function Zeros(weight As Weight) As Tensor
            Return Tensor.Zeros(CType(weight.Shape.Clone(), Integer()))
        End Function

        ''' <summary>按参数形状创建单精度零张量。</summary>
        Protected Shared Function ZerosF(weight As Weight) As TensorF
            Return TensorF.Zeros(CType(weight.Shape.Clone(), Integer()))
        End Function

        ''' <summary>就地应用 <c>p -= delta</c> 并失效设备缓存。</summary>
        Protected Shared Sub ApplyDelta(weight As Weight, delta As Double())
            Dim values As Double() = weight.Data.Data

            If values.Length <> delta.Length Then
                Throw New ArgumentException(
                    $"权重 '{weight.Path}' 共 {values.Length} 个元素，但更新量有 {delta.Length} 个")
            End If

            For i As Integer = 0 To values.Length - 1
                values(i) -= delta(i)
            Next

            Call weight.Data.MarkHostModified()
        End Sub

        ''' <summary>就地应用 <c>p -= delta</c>（单精度）。</summary>
        Protected Shared Sub ApplyDeltaF(weight As Weight, delta As Single())
            Dim values As Single() = weight.DataF.Data

            If values.Length <> delta.Length Then
                Throw New ArgumentException(
                    $"权重 '{weight.Path}' 共 {values.Length} 个元素，但更新量有 {delta.Length} 个")
            End If

            For i As Integer = 0 To values.Length - 1
                values(i) -= delta(i)
            Next

            Call weight.DataF.MarkHostModified()
        End Sub

        Public Overrides Function ToString() As String
            Return $"{Name}(lr={LearningRate})"
        End Function

    End Class

    ''' <summary>随机梯度下降（支持动量 / Nesterov / 权重衰减）。</summary>
    Public Class SGD
        Inherits Optimizer

        ''' <summary>动量系数。</summary>
        Public Property Momentum As Double

        ''' <summary>是否使用 Nesterov 动量。</summary>
        Public Property Nesterov As Boolean

        ''' <summary>解耦权重衰减系数。</summary>
        Public Property WeightDecay As Double

        ''' <summary>创建 SGD。</summary>
        ''' <param name="learningRate">学习率</param>
        ''' <param name="momentum">动量</param>
        ''' <param name="nesterov">是否使用 Nesterov</param>
        ''' <param name="weightDecay">权重衰减</param>
        Public Sub New(Optional learningRate As Double = 0.01,
                       Optional momentum As Double = 0.0,
                       Optional nesterov As Boolean = False,
                       Optional weightDecay As Double = 0.0)
            MyBase.New(learningRate)
            Me.Momentum = momentum
            Me.Nesterov = nesterov
            Me.WeightDecay = weightDecay
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "SGD"
            End Get
        End Property

        Public Overrides Sub ApplyGradients(weights As IReadOnlyList(Of Weight))
            Iterations += 1

            For Each weight As Weight In weights
                If Not weight.HasGradient Then
                    Continue For
                End If

                If weight.DType = DType.Float32 Then
                    Call ApplySgdF(weight)
                    Continue For
                End If

                Dim gradient As Double() = weight.Gradient.Data
                Dim update(gradient.Length - 1) As Double

                If Momentum > 0.0 Then
                    Dim state As OptimizerState = GetState(weight)

                    If state.Momentum Is Nothing Then
                        state.Momentum = Zeros(weight)
                    End If

                    Dim velocity As Double() = state.Momentum.Data

                    For i As Integer = 0 To update.Length - 1
                        velocity(i) = Momentum * velocity(i) + gradient(i)
                    Next

                    If Nesterov Then
                        For i As Integer = 0 To update.Length - 1
                            update(i) = gradient(i) + Momentum * velocity(i)
                        Next
                    Else
                        Call Array.Copy(velocity, update, update.Length)
                    End If
                Else
                    Call Array.Copy(gradient, update, update.Length)
                End If

                For i As Integer = 0 To update.Length - 1
                    Dim decay As Double = If(WeightDecay > 0.0, WeightDecay * weight.Data.Data(i), 0.0)
                    update(i) = LearningRate * (update(i) + decay)
                Next

                Call ApplyDelta(weight, update)
                Call weight.ZeroGrad()
            Next
        End Sub

        Private Sub ApplySgdF(weight As Weight)
            Dim gradient As Single() = weight.GradientF.Data
            Dim update(gradient.Length - 1) As Single

            If Momentum > 0.0 Then
                Dim state As OptimizerState = GetState(weight)

                If state.MomentumF Is Nothing Then
                    state.MomentumF = ZerosF(weight)
                End If

                Dim velocity As Single() = state.MomentumF.Data
                Dim momentum As Single = CSng(Momentum)

                For i As Integer = 0 To update.Length - 1
                    velocity(i) = momentum * velocity(i) + gradient(i)
                Next

                If Nesterov Then
                    For i As Integer = 0 To update.Length - 1
                        update(i) = gradient(i) + momentum * velocity(i)
                    Next
                Else
                    Call Array.Copy(velocity, update, update.Length)
                End If
            Else
                Call Array.Copy(gradient, update, update.Length)
            End If

            Dim lr As Single = CSng(LearningRate)
            Dim decay As Single = CSng(WeightDecay)
            Dim values As Single() = weight.DataF.Data

            For i As Integer = 0 To update.Length - 1
                update(i) = lr * (update(i) + If(decay > 0.0F, decay * values(i), 0.0F))
            Next

            Call ApplyDeltaF(weight, update)
            Call weight.ZeroGrad()
        End Sub

        Public Overrides Function GetConfig() As JsonObject
            Dim config As JsonObject = MyBase.GetConfig()
            config("momentum") = JsonValue.Create(Momentum)
            config("nesterov") = JsonValue.Create(Nesterov)
            config("weight_decay") = JsonValue.Create(WeightDecay)
            Return config
        End Function

    End Class

    ''' <summary>Adam 优化器（可退化为 AdamW）。</summary>
    Public Class Adam
        Inherits Optimizer

        ''' <summary>一阶矩衰减率。</summary>
        Public Property Beta1 As Double = 0.9

        ''' <summary>二阶矩衰减率。</summary>
        Public Property Beta2 As Double = 0.999

        ''' <summary>数值稳定项。</summary>
        Public Property Epsilon As Double = 0.0000001

        ''' <summary>解耦权重衰减系数（大于 0 即为 AdamW）。</summary>
        Public Property WeightDecay As Double

        ''' <summary>创建 Adam / AdamW。</summary>
        ''' <param name="learningRate">学习率</param>
        ''' <param name="beta1">一阶矩衰减率</param>
        ''' <param name="beta2">二阶矩衰减率</param>
        ''' <param name="epsilon">数值稳定项</param>
        ''' <param name="weightDecay">解耦权重衰减</param>
        Public Sub New(Optional learningRate As Double = 0.001,
                       Optional beta1 As Double = 0.9,
                       Optional beta2 As Double = 0.999,
                       Optional epsilon As Double = 0.0000001,
                       Optional weightDecay As Double = 0.0)
            MyBase.New(learningRate)
            Me.Beta1 = beta1
            Me.Beta2 = beta2
            Me.Epsilon = epsilon
            Me.WeightDecay = weightDecay
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return If(WeightDecay > 0.0, "AdamW", "Adam")
            End Get
        End Property

        Public Overrides Sub ApplyGradients(weights As IReadOnlyList(Of Weight))
            Iterations += 1

            Dim t As Integer = Iterations
            Dim bc1 As Double = 1.0 - std.Pow(Beta1, t)
            Dim bc2 As Double = 1.0 - std.Pow(Beta2, t)

            For Each weight As Weight In weights
                If Not weight.HasGradient Then
                    Continue For
                End If

                If weight.DType = DType.Float32 Then
                    Call ApplyAdamF(weight, bc1, bc2)
                    Continue For
                End If

                Dim state As OptimizerState = GetState(weight)

                If state.Momentum Is Nothing Then
                    state.Momentum = Zeros(weight)
                    state.Velocity = Zeros(weight)
                End If

                Dim handled As Boolean = Tensor.computeKernel.TryAdamWStep(
                    weight.Data, weight.Gradient, state.Momentum, state.Velocity,
                    LearningRate, Beta1, Beta2, Epsilon, bc1, bc2, WeightDecay)

                If Not handled Then
                    Dim gradient As Double() = weight.Gradient.Data
                    Dim m As Double() = state.Momentum.Data
                    Dim v As Double() = state.Velocity.Data
                    Dim p As Double() = weight.Data.Data
                    Dim update(gradient.Length - 1) As Double

                    For i As Integer = 0 To gradient.Length - 1
                        Dim g As Double = gradient(i)
                        m(i) = Beta1 * m(i) + (1.0 - Beta1) * g
                        v(i) = Beta2 * v(i) + (1.0 - Beta2) * g * g

                        Dim mHat As Double = m(i) / bc1
                        Dim vHat As Double = v(i) / bc2
                        Dim upd As Double = LearningRate * mHat / (std.Sqrt(vHat) + Epsilon)

                        If WeightDecay > 0.0 Then
                            upd += LearningRate * WeightDecay * p(i)
                        End If

                        update(i) = upd
                    Next

                    Call ApplyDelta(weight, update)
                End If

                Call weight.ZeroGrad()
            Next
        End Sub

        Private Sub ApplyAdamF(weight As Weight, bc1 As Double, bc2 As Double)
            Dim state As OptimizerState = GetState(weight)

            If state.MomentumF Is Nothing Then
                state.MomentumF = ZerosF(weight)
                state.VelocityF = ZerosF(weight)
            End If

            Dim handled As Boolean = TensorF.computeKernelF.TryAdamWStep(
                weight.DataF, weight.GradientF, state.MomentumF, state.VelocityF,
                LearningRate, Beta1, Beta2, Epsilon, bc1, bc2, WeightDecay)

            If Not handled Then
                Dim gradient As Single() = weight.GradientF.Data
                Dim m As Single() = state.MomentumF.Data
                Dim v As Single() = state.VelocityF.Data
                Dim p As Single() = weight.DataF.Data
                Dim update(gradient.Length - 1) As Single
                Dim b1 As Single = CSng(Beta1)
                Dim b2 As Single = CSng(Beta2)
                Dim eps As Single = CSng(Epsilon)
                Dim lr As Single = CSng(LearningRate)
                Dim wd As Single = CSng(WeightDecay)
                Dim c1 As Single = CSng(bc1)
                Dim c2 As Single = CSng(bc2)

                For i As Integer = 0 To gradient.Length - 1
                    Dim g As Single = gradient(i)
                    m(i) = b1 * m(i) + (1.0F - b1) * g
                    v(i) = b2 * v(i) + (1.0F - b2) * g * g

                    Dim upd As Single = lr * (m(i) / c1) / (CSng(std.Sqrt(v(i) / c2)) + eps)

                    If wd > 0.0F Then
                        upd += lr * wd * p(i)
                    End If

                    update(i) = upd
                Next

                Call ApplyDeltaF(weight, update)
            End If

            Call weight.ZeroGrad()
        End Sub

        Public Overrides Function GetConfig() As JsonObject
            Dim config As JsonObject = MyBase.GetConfig()
            config("beta_1") = JsonValue.Create(Beta1)
            config("beta_2") = JsonValue.Create(Beta2)
            config("epsilon") = JsonValue.Create(Epsilon)
            config("weight_decay") = JsonValue.Create(WeightDecay)
            Return config
        End Function

    End Class

    ''' <summary>RMSprop 优化器。</summary>
    Public Class RMSprop
        Inherits Optimizer

        ''' <summary>二阶矩滑动平均系数。</summary>
        Public Property Rho As Double = 0.9

        ''' <summary>数值稳定项。</summary>
        Public Property Epsilon As Double = 0.0000001

        ''' <summary>解耦权重衰减系数。</summary>
        Public Property WeightDecay As Double

        ''' <summary>创建 RMSprop。</summary>
        ''' <param name="learningRate">学习率</param>
        ''' <param name="rho">滑动平均系数</param>
        ''' <param name="epsilon">数值稳定项</param>
        ''' <param name="weightDecay">权重衰减</param>
        Public Sub New(Optional learningRate As Double = 0.001,
                       Optional rho As Double = 0.9,
                       Optional epsilon As Double = 0.0000001,
                       Optional weightDecay As Double = 0.0)
            MyBase.New(learningRate)
            Me.Rho = rho
            Me.Epsilon = epsilon
            Me.WeightDecay = weightDecay
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "RMSprop"
            End Get
        End Property

        Public Overrides Sub ApplyGradients(weights As IReadOnlyList(Of Weight))
            Iterations += 1

            For Each weight As Weight In weights
                If Not weight.HasGradient Then
                    Continue For
                End If

                If weight.DType = DType.Float32 Then
                    Call ApplyRmspropF(weight)
                    Continue For
                End If

                Dim state As OptimizerState = GetState(weight)

                If state.Velocity Is Nothing Then
                    state.Velocity = Zeros(weight)
                End If

                Dim gradient As Double() = weight.Gradient.Data
                Dim v As Double() = state.Velocity.Data
                Dim p As Double() = weight.Data.Data
                Dim update(gradient.Length - 1) As Double

                For i As Integer = 0 To gradient.Length - 1
                    Dim g As Double = gradient(i)
                    v(i) = Rho * v(i) + (1.0 - Rho) * g * g

                    Dim upd As Double = LearningRate * g / (std.Sqrt(v(i)) + Epsilon)

                    If WeightDecay > 0.0 Then
                        upd += LearningRate * WeightDecay * p(i)
                    End If

                    update(i) = upd
                Next

                Call ApplyDelta(weight, update)
                Call weight.ZeroGrad()
            Next
        End Sub

        Private Sub ApplyRmspropF(weight As Weight)
            Dim state As OptimizerState = GetState(weight)

            If state.VelocityF Is Nothing Then
                state.VelocityF = ZerosF(weight)
            End If

            Dim gradient As Single() = weight.GradientF.Data
            Dim v As Single() = state.VelocityF.Data
            Dim p As Single() = weight.DataF.Data
            Dim update(gradient.Length - 1) As Single
            Dim rho As Single = CSng(Rho)
            Dim eps As Single = CSng(Epsilon)
            Dim lr As Single = CSng(LearningRate)
            Dim wd As Single = CSng(WeightDecay)

            For i As Integer = 0 To gradient.Length - 1
                Dim g As Single = gradient(i)
                v(i) = rho * v(i) + (1.0F - rho) * g * g

                Dim upd As Single = lr * g / (CSng(std.Sqrt(v(i))) + eps)

                If wd > 0.0F Then
                    upd += lr * wd * p(i)
                End If

                update(i) = upd
            Next

            Call ApplyDeltaF(weight, update)
            Call weight.ZeroGrad()
        End Sub

        Public Overrides Function GetConfig() As JsonObject
            Dim config As JsonObject = MyBase.GetConfig()
            config("rho") = JsonValue.Create(Rho)
            config("epsilon") = JsonValue.Create(Epsilon)
            config("weight_decay") = JsonValue.Create(WeightDecay)
            Return config
        End Function

    End Class


        ''' <summary>按名字取优化器（<c>sgd</c> / <c>adam</c> / <c>adamw</c> / <c>rmsprop</c>）。</summary>
        Public Function create(name As String) As Optimizer
            Select Case name.Trim().ToLowerInvariant()
                Case "sgd"
                    Return New SGD()
                Case "adam"
                    Return New Adam()
                Case "adamw"
                    Return New Adam(weightDecay:=0.004)
                Case "rmsprop"
                    Return New RMSprop()
                Case Else
                    Throw New ArgumentException($"未知的优化器：{name}")
            End Select
        End Function

        ''' <summary>按类名与配置重建优化器（存档用）。</summary>
        Public Function from_config(className As String, config As JsonObject) As Optimizer
            Dim lr As Double = JsonHelper.GetDouble(config, "learning_rate", 0.001)

            Select Case className
                Case "SGD"
                    Return New SGD(lr,
                                   JsonHelper.GetDouble(config, "momentum", 0.0),
                                   JsonHelper.GetBool(config, "nesterov", False),
                                   JsonHelper.GetDouble(config, "weight_decay", 0.0))
                Case "Adam"
                    Return New Adam(lr,
                                    JsonHelper.GetDouble(config, "beta_1", 0.9),
                                    JsonHelper.GetDouble(config, "beta_2", 0.999),
                                    JsonHelper.GetDouble(config, "epsilon", 0.0000001),
                                    JsonHelper.GetDouble(config, "weight_decay", 0.0))
                Case "RMSprop"
                    Return New RMSprop(lr,
                                       JsonHelper.GetDouble(config, "rho", 0.9),
                                       JsonHelper.GetDouble(config, "epsilon", 0.0000001),
                                       JsonHelper.GetDouble(config, "weight_decay", 0.0))
                Case Else
                    Throw New ArgumentException($"未知的优化器类型：{className}")
            End Select
        End Function

    End Module

End Namespace
