' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/layers/Recurrent.vb
'
'  SimpleRNN / LSTM / GRU。逐时间步用 ops 组合，BPTT 由 tape 自动完成。
' /********************************************************************************/

Imports System.Text.Json.Nodes

Namespace Keras

    Namespace layers

        ''' <summary>循环层共用的输入整理与时间步工具。</summary>
        Friend Module RecurrentUtil

            ''' <summary>把 (N,F) 视为长度 1 的序列，统一成 (N,T,F)。</summary>
            Friend Function AsTimeMajor(x As Variable) As Variable
                If x.Rank = 3 Then
                    Return x
                End If

                If x.Rank = 2 Then
                    Return ops.reshape(x, x.Shape(0), 1, x.Shape(1))
                End If

                Throw New ArgumentException(
                    $"循环层需要 (N,T,F) 或 (N,F) 输入，实际为 [{String.Join(", ", x.Shape)}]")
            End Function

            ''' <summary>取出第 <paramref name="t"/> 个时间步，形状 (N,F)。</summary>
            Friend Function TimeStep(x As Variable, t As Integer) As Variable
                Dim batch As Integer = x.Shape(0)
                Dim features As Integer = x.Shape(2)
                Dim slice As Variable = ops.slice(x, 1, t, 1)
                Return ops.reshape(slice, batch, features)
            End Function

            ''' <summary>时间步遍历顺序（支持反向）。</summary>
            Friend Function StepOrder(steps As Integer, goBackwards As Boolean) As IEnumerable(Of Integer)
                If goBackwards Then
                    Return Enumerable.Range(0, steps).Reverse()
                End If

                Return Enumerable.Range(0, steps)
            End Function

        End Module

        ''' <summary>简单循环层：<c>h_t = activation(x_t·W + h_{t-1}·U + b)</c>。</summary>
        Public Class SimpleRNN
            Inherits Layer

            Private ReadOnly _units As Integer
            Private ReadOnly _returnSequences As Boolean
            Private ReadOnly _goBackwards As Boolean
            Private ReadOnly _useBias As Boolean
            Private ReadOnly _activation As ActivationFunction
            Private _kernel As Weight
            Private _recurrentKernel As Weight
            Private _bias As Weight

            ''' <summary>创建 SimpleRNN。</summary>
            ''' <param name="units">隐藏单元数</param>
            ''' <param name="activation">激活函数（默认 tanh）</param>
            ''' <param name="returnSequences">是否返回整段序列</param>
            ''' <param name="goBackwards">是否反向遍历时间步</param>
            ''' <param name="useBias">是否使用偏置</param>
            Public Sub New(units As Integer,
                           Optional activation As Object = Nothing,
                           Optional returnSequences As Boolean = False,
                           Optional goBackwards As Boolean = False,
                           Optional useBias As Boolean = True)
                If units <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(units), "units 必须为正数")
                End If

                _units = units
                _returnSequences = returnSequences
                _goBackwards = goBackwards
                _useBias = useBias
                _activation = LayerUtil.ResolveActivation(activation)

                If _activation Is Nothing Then
                    _activation = activations.create("tanh")
                End If
            End Sub

            ''' <summary>隐藏单元数。</summary>
            Public ReadOnly Property Units As Integer
                Get
                    Return _units
                End Get
            End Property

            ''' <summary>输入权重。</summary>
            Public ReadOnly Property Kernel As Weight
                Get
                    Return _kernel
                End Get
            End Property

            ''' <summary>循环权重。</summary>
            Public ReadOnly Property RecurrentKernel As Weight
                Get
                    Return _recurrentKernel
                End Get
            End Property

            ''' <summary>偏置。</summary>
            Public ReadOnly Property Bias As Weight
                Get
                    Return _bias
                End Get
            End Property

            Protected Overrides Sub Build(inputShape As Integer())
                Dim features As Integer = inputShape(inputShape.Length - 1)

                _kernel = AddWeight("kernel", {features, _units},
                                    New initializers.GlorotUniform(), features, _units)
                _recurrentKernel = AddWeight("recurrent_kernel", {_units, _units},
                                             New initializers.GlorotUniform(), _units, _units)

                If _useBias Then
                    _bias = AddWeight("bias", {_units}, New initializers.Zeros(), features, _units)
                End If
            End Sub

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                If _returnSequences AndAlso inputShape.Length = 3 Then
                    Return New Integer() {inputShape(0), inputShape(1), _units}
                End If

                Return New Integer() {inputShape(0), _units}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim source As Variable = RecurrentUtil.AsTimeMajor(x)
                Dim batch As Integer = source.Shape(0)
                Dim steps As Integer = source.Shape(1)
                Dim h As Variable = KerasBackend.Zeros({batch, _units}, x.DType)
                Dim outputs As New List(Of Variable)()

                For Each t As Integer In RecurrentUtil.StepOrder(steps, _goBackwards)
                    Dim xt As Variable = RecurrentUtil.TimeStep(source, t)
                    Dim z As Variable = ops.add(ops.matmul(xt, _kernel), ops.matmul(h, _recurrentKernel))

                    If _bias IsNot Nothing Then
                        z = ops.add(z, _bias)
                    End If

                    h = _activation.[Call](z)

                    If _returnSequences Then
                        Call outputs.Add(h)
                    End If
                Next

                If _returnSequences Then
                    Return ops.stack(outputs.ToArray(), 1)
                End If

                Return h
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("units") = JsonValue.Create(_units)
                config("return_sequences") = JsonValue.Create(_returnSequences)
                config("go_backwards") = JsonValue.Create(_goBackwards)
                config("use_bias") = JsonValue.Create(_useBias)
                config("activation") = LayerUtil.ActivationJson(_activation)
                Return config
            End Function

        End Class

        ''' <summary>LSTM 层（门顺序 i / f / c / o，与 Keras 权重布局一致）。</summary>
        Public Class LSTM
            Inherits Layer

            Private ReadOnly _units As Integer
            Private ReadOnly _returnSequences As Boolean
            Private ReadOnly _goBackwards As Boolean
            Private ReadOnly _useBias As Boolean
            Private _kernel As Weight
            Private _recurrentKernel As Weight
            Private _bias As Weight

            ''' <summary>创建 LSTM。</summary>
            ''' <param name="units">隐藏单元数</param>
            ''' <param name="returnSequences">是否返回整段序列</param>
            ''' <param name="goBackwards">是否反向遍历时间步</param>
            ''' <param name="useBias">是否使用偏置</param>
            Public Sub New(units As Integer,
                           Optional returnSequences As Boolean = False,
                           Optional goBackwards As Boolean = False,
                           Optional useBias As Boolean = True)
                If units <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(units), "units 必须为正数")
                End If

                _units = units
                _returnSequences = returnSequences
                _goBackwards = goBackwards
                _useBias = useBias
            End Sub

            ''' <summary>隐藏单元数。</summary>
            Public ReadOnly Property Units As Integer
                Get
                    Return _units
                End Get
            End Property

            Protected Overrides Sub Build(inputShape As Integer())
                Dim features As Integer = inputShape(inputShape.Length - 1)
                Dim gates As Integer = 4 * _units

                _kernel = AddWeight("kernel", {features, gates},
                                    New initializers.GlorotUniform(), features, gates)
                _recurrentKernel = AddWeight("recurrent_kernel", {_units, gates},
                                             New initializers.GlorotUniform(), _units, gates)

                If _useBias Then
                    _bias = AddWeight("bias", {gates}, New initializers.Zeros(), features, gates)
                End If
            End Sub

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                If _returnSequences AndAlso inputShape.Length = 3 Then
                    Return New Integer() {inputShape(0), inputShape(1), _units}
                End If

                Return New Integer() {inputShape(0), _units}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim source As Variable = RecurrentUtil.AsTimeMajor(x)
                Dim batch As Integer = source.Shape(0)
                Dim steps As Integer = source.Shape(1)
                Dim h As Variable = KerasBackend.Zeros({batch, _units}, x.DType)
                Dim c As Variable = KerasBackend.Zeros({batch, _units}, x.DType)
                Dim outputs As New List(Of Variable)()

                For Each t As Integer In RecurrentUtil.StepOrder(steps, _goBackwards)
                    Dim xt As Variable = RecurrentUtil.TimeStep(source, t)
                    Dim z As Variable = ops.add(ops.matmul(xt, _kernel), ops.matmul(h, _recurrentKernel))

                    If _bias IsNot Nothing Then
                        z = ops.add(z, _bias)
                    End If

                    Dim inputGate As Variable = ops.sigmoid(ops.slice(z, 1, 0, _units))
                    Dim forgetGate As Variable = ops.sigmoid(ops.slice(z, 1, _units, _units))
                    Dim candidate As Variable = ops.tanh(ops.slice(z, 1, 2 * _units, _units))
                    Dim outputGate As Variable = ops.sigmoid(ops.slice(z, 1, 3 * _units, _units))

                    c = ops.add(ops.multiply(forgetGate, c), ops.multiply(inputGate, candidate))
                    h = ops.multiply(outputGate, ops.tanh(c))

                    If _returnSequences Then
                        Call outputs.Add(h)
                    End If
                Next

                If _returnSequences Then
                    Return ops.stack(outputs.ToArray(), 1)
                End If

                Return h
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("units") = JsonValue.Create(_units)
                config("return_sequences") = JsonValue.Create(_returnSequences)
                config("go_backwards") = JsonValue.Create(_goBackwards)
                config("use_bias") = JsonValue.Create(_useBias)
                Return config
            End Function

        End Class

        ''' <summary>GRU 层（<c>reset_after=True</c>，门顺序 z / r / h）。</summary>
        Public Class GRU
            Inherits Layer

            Private ReadOnly _units As Integer
            Private ReadOnly _returnSequences As Boolean
            Private ReadOnly _goBackwards As Boolean
            Private ReadOnly _useBias As Boolean
            Private _kernel As Weight
            Private _recurrentKernel As Weight
            Private _bias As Weight
            Private _recurrentBias As Weight

            ''' <summary>创建 GRU。</summary>
            ''' <param name="units">隐藏单元数</param>
            ''' <param name="returnSequences">是否返回整段序列</param>
            ''' <param name="goBackwards">是否反向遍历时间步</param>
            ''' <param name="useBias">是否使用偏置</param>
            Public Sub New(units As Integer,
                           Optional returnSequences As Boolean = False,
                           Optional goBackwards As Boolean = False,
                           Optional useBias As Boolean = True)
                If units <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(units), "units 必须为正数")
                End If

                _units = units
                _returnSequences = returnSequences
                _goBackwards = goBackwards
                _useBias = useBias
            End Sub

            ''' <summary>隐藏单元数。</summary>
            Public ReadOnly Property Units As Integer
                Get
                    Return _units
                End Get
            End Property

            Protected Overrides Sub Build(inputShape As Integer())
                Dim features As Integer = inputShape(inputShape.Length - 1)
                Dim gates As Integer = 3 * _units

                _kernel = AddWeight("kernel", {features, gates},
                                    New initializers.GlorotUniform(), features, gates)
                _recurrentKernel = AddWeight("recurrent_kernel", {_units, gates},
                                             New initializers.GlorotUniform(), _units, gates)

                If _useBias Then
                    _bias = AddWeight("bias", {gates}, New initializers.Zeros(), features, gates)
                    _recurrentBias = AddWeight("recurrent_bias", {gates}, New initializers.Zeros(),
                                               features, gates)
                End If
            End Sub

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                If _returnSequences AndAlso inputShape.Length = 3 Then
                    Return New Integer() {inputShape(0), inputShape(1), _units}
                End If

                Return New Integer() {inputShape(0), _units}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim source As Variable = RecurrentUtil.AsTimeMajor(x)
                Dim batch As Integer = source.Shape(0)
                Dim steps As Integer = source.Shape(1)
                Dim h As Variable = KerasBackend.Zeros({batch, _units}, x.DType)
                Dim outputs As New List(Of Variable)()

                For Each t As Integer In RecurrentUtil.StepOrder(steps, _goBackwards)
                    Dim xt As Variable = RecurrentUtil.TimeStep(source, t)
                    Dim xz As Variable = ops.matmul(xt, _kernel)
                    Dim hz As Variable = ops.matmul(h, _recurrentKernel)

                    If _bias IsNot Nothing Then
                        xz = ops.add(xz, _bias)
                        hz = ops.add(hz, _recurrentBias)
                    End If

                    Dim updateGate As Variable = ops.sigmoid(ops.add(
                        ops.slice(xz, 1, 0, _units), ops.slice(hz, 1, 0, _units)))
                    Dim resetGate As Variable = ops.sigmoid(ops.add(
                        ops.slice(xz, 1, _units, _units), ops.slice(hz, 1, _units, _units)))

                    Dim resetHidden As Variable = ops.multiply(resetGate, h)
                    Dim candidate As Variable = ops.tanh(ops.add(
                        ops.slice(xz, 1, 2 * _units, _units),
                        ops.matmul(resetHidden, ops.slice(_recurrentKernel, 1, 2 * _units, _units))))

                    h = ops.add(ops.multiply(updateGate, h),
                                ops.multiply(ops.subtract(1.0, updateGate), candidate))

                    If _returnSequences Then
                        Call outputs.Add(h)
                    End If
                Next

                If _returnSequences Then
                    Return ops.stack(outputs.ToArray(), 1)
                End If

                Return h
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("units") = JsonValue.Create(_units)
                config("return_sequences") = JsonValue.Create(_returnSequences)
                config("go_backwards") = JsonValue.Create(_goBackwards)
                config("use_bias") = JsonValue.Create(_useBias)
                Return config
            End Function

        End Class

    End Namespace

End Namespace
