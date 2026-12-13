' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  backend/TensorComputeBackend.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops
Imports std = System.Math

Namespace Jax.Backend

    ''' <summary>
    ''' 把现有 ITensorCompute / ITensorComputeF 适配为 JAX 的窄后端接口。
    ''' </summary>
    Public Class TensorComputeBackend
        Implements IJaxBackend

        Private ReadOnly _name As String
        Private ReadOnly _float64 As ITensorCompute
        Private ReadOnly _float32 As ITensorComputeF
        Private ReadOnly _devices As IReadOnlyList(Of JaxDevice)

        Public Sub New(name As String, float64 As ITensorCompute, float32 As ITensorComputeF)
            If float64 Is Nothing Then Throw New ArgumentNullException(NameOf(float64))
            If float32 Is Nothing Then Throw New ArgumentNullException(NameOf(float32))

            _name = name
            _float64 = float64
            _float32 = float32
            _devices = New JaxDevice() {New JaxDevice(0, name, True)}
        End Sub

        Public ReadOnly Property Name As String Implements IJaxBackend.Name
            Get
                Return _name
            End Get
        End Property

        Public ReadOnly Property Devices As IReadOnlyList(Of JaxDevice) Implements IJaxBackend.Devices
            Get
                Return _devices
            End Get
        End Property

        Public ReadOnly Property Float64Kernel As ITensorCompute
            Get
                Return _float64
            End Get
        End Property

        Public ReadOnly Property Float32Kernel As ITensorComputeF
            Get
                Return _float32
            End Get
        End Property

        Public Function Supports(op As String, dtype As DType, deviceId As Integer) As Boolean Implements IJaxBackend.Supports
            If Not dtype.IsFloat() Then Return False
            If deviceId <> 0 Then Return False

            Select Case op.ToLowerInvariant()
                Case "add", "subtract", "multiply", "divide", "negate", "exp", "log",
                     "sqrt", "abs", "relu", "tanh", "sigmoid", "heaviside",
                     "matmul", "transpose", "reshape", "broadcast_in_dim", "sum_to_shape",
                     "reduce_sum", "reduce_mean", "softmax", "log_softmax",
                     "convert_element_type", "stop_gradient", "power", "zeros", "ones"
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        Public Function Execute(op As String, args As JaxArray(), attrs As OpAttrs,
                                deviceId As Integer) As JaxArray Implements IJaxBackend.Execute
            If args Is Nothing OrElse args.Length = 0 Then
                Throw New ArgumentException("算子至少需要一个输入", NameOf(args))
            End If

            Dim name As String = op.ToLowerInvariant()

            Select Case name
                Case "stop_gradient"
                    Return args(0)
                Case "convert_element_type"
                    Dim target As DType = CType(attrs.GetValue("dtype"), DType)
                    Return If(target = DType.Float32, args(0).ToFloat32(), args(0).ToFloat64())
                Case "zeros"
                    Return JaxArray.Zeros(attrs.GetShape("shape"), args(0).DType, deviceId)
                Case "ones"
                    Return JaxArray.Ones(attrs.GetShape("shape"), args(0).DType, deviceId)
                Case "reshape"
                    Return Reshape(args(0), attrs.GetShape("shape"))
                Case "broadcast_in_dim"
                    Return Broadcast.BroadcastTo(args(0), attrs.GetShape("shape"))
                Case "sum_to_shape"
                    Return Broadcast.SumToShape(args(0), attrs.GetShape("shape"))
                Case "transpose"
                    Return Transpose(args(0))
                Case "matmul"
                    Return MatMul(args(0), args(1))
                Case "add", "subtract", "multiply", "divide"
                    Return Binary(name, args(0), args(1))
                Case "negate", "exp", "log", "sqrt", "abs", "relu", "tanh", "sigmoid"
                    Return Unary(name, args(0))
                Case "heaviside"
                    Return Heaviside(args(0))
                Case "power"
                    Return Power(args(0), attrs.GetDouble("exponent"))
                Case "reduce_sum", "reduce_mean"
                    Return Reduce(name, args(0), attrs)
                Case "softmax", "log_softmax"
                    Return Softmax(name, args(0), attrs)
                Case Else
                    Throw New JaxBackendCapabilityException($"后端 {_name} 不支持算子 '{op}'")
            End Select
        End Function

        Public Function Allocate(shape As Integer(), dtype As DType,
                                 deviceId As Integer) As JaxArray Implements IJaxBackend.Allocate
            Return JaxArray.Zeros(shape, dtype, deviceId)
        End Function

        Public Function ToDevice(value As JaxArray, deviceId As Integer) As JaxArray Implements IJaxBackend.ToDevice
            Return value
        End Function

        Public Function ToHost(value As JaxArray, deviceId As Integer) As JaxArray Implements IJaxBackend.ToHost
            Return value
        End Function

        Public Sub Synchronize(deviceId As Integer) Implements IJaxBackend.Synchronize
        End Sub

        Private Shared Function Reshape(value As JaxArray, shape As Integer()) As JaxArray
            If shape Is Nothing Then
                Throw New ArgumentNullException(NameOf(shape))
            End If

            Call ShapeUtil.SizeOf(shape)

            If ShapeUtil.SizeOf(shape) <> value.Length Then
                Throw New ArgumentException(
                    $"无法把 {value.Length} 个元素 reshape 成 [{ShapeUtil.ShapeText(shape)}]")
            End If

            If value.DType = DType.Float32 Then
                Return New JaxArray(TensorF.Wrap(value.Float32Data.Data, shape), value.DeviceId)
            End If

            Return New JaxArray(Tensor.Wrap(value.Float64Data.Data, shape), value.DeviceId)
        End Function

        Private Function Binary(op As String, left As JaxArray, right As JaxArray) As JaxArray
            If left.DType <> right.DType Then
                Throw New ArgumentException(
                    $"二元算子 '{op}' 要求 dtype 相同，实际为 {left.DType.TypeName()} 与 {right.DType.TypeName()}")
            End If

            Dim shape As Integer() = ShapeUtil.BroadcastShape(left.Shape, right.Shape)
            Dim a As JaxArray = Broadcast.BroadcastTo(left, shape)
            Dim b As JaxArray = Broadcast.BroadcastTo(right, shape)

            If left.DType = DType.Float32 Then
                Dim x As TensorF = a.Float32Data
                Dim y As TensorF = b.Float32Data
                Dim result As TensorF

                Select Case op
                    Case "add" : result = _float32.Add(x, y)
                    Case "subtract" : result = _float32.Subtract(x, y)
                    Case "multiply" : result = _float32.Multiply(x, y)
                    Case "divide" : result = _float32.Divide(x, y)
                    Case Else : Throw New JaxUnsupportedException(op)
                End Select

                Return New JaxArray(result, left.DeviceId)
            Else
                Dim x As Tensor = a.Float64Data
                Dim y As Tensor = b.Float64Data
                Dim result As Tensor

                Select Case op
                    Case "add" : result = _float64.Add(x, y)
                    Case "subtract" : result = _float64.Subtract(x, y)
                    Case "multiply" : result = _float64.Multiply(x, y)
                    Case "divide" : result = _float64.Divide(x, y)
                    Case Else : Throw New JaxUnsupportedException(op)
                End Select

                Return New JaxArray(result, left.DeviceId)
            End If
        End Function

        Private Function Unary(op As String, value As JaxArray) As JaxArray
            If value.DType = DType.Float32 Then
                Dim x As TensorF = value.Float32Data
                Dim result As TensorF

                Select Case op
                    Case "negate" : result = _float32.Negate(x)
                    Case "exp" : result = _float32.Exp(x)
                    Case "log" : result = _float32.Log(x)
                    Case "sqrt" : result = _float32.Sqrt(x)
                    Case "abs" : result = _float32.Abs(x)
                    Case "relu" : result = _float32.Relu(x)
                    Case "tanh" : result = _float32.Tanh(x)
                    Case "sigmoid" : result = _float32.Sigmoid(x)
                    Case Else : Throw New JaxUnsupportedException(op)
                End Select

                Return New JaxArray(result, value.DeviceId)
            Else
                Dim x As Tensor = value.Float64Data
                Dim result As Tensor

                Select Case op
                    Case "negate" : result = _float64.Negate(x)
                    Case "exp" : result = _float64.Exp(x)
                    Case "log" : result = _float64.Log(x)
                    Case "sqrt" : result = _float64.Sqrt(x)
                    Case "abs" : result = _float64.Abs(x)
                    Case "relu" : result = _float64.Relu(x)
                    Case "tanh" : result = _float64.Tanh(x)
                    Case "sigmoid" : result = _float64.Sigmoid(x)
                    Case Else : Throw New JaxUnsupportedException(op)
                End Select

                Return New JaxArray(result, value.DeviceId)
            End If
        End Function

        Private Shared Function Heaviside(value As JaxArray) As JaxArray
            If value.DType = DType.Float32 Then
                Dim x As Single() = value.AsSingleArray()
                Dim y(x.Length - 1) As Single

                For i As Integer = 0 To x.Length - 1
                    y(i) = If(x(i) > 0.0F, 1.0F, 0.0F)
                Next

                Return JaxArray.Array(y, value.Shape, DType.Float32, value.DeviceId)
            Else
                Dim x As Double() = value.AsDoubleArray()
                Dim y(x.Length - 1) As Double

                For i As Integer = 0 To x.Length - 1
                    y(i) = If(x(i) > 0.0, 1.0, 0.0)
                Next

                Return JaxArray.Array(y, value.Shape, DType.Float64, value.DeviceId)
            End If
        End Function

        Private Shared Function Power(value As JaxArray, exponent As Double) As JaxArray
            If value.DType = DType.Float32 Then
                Dim x As Single() = value.AsSingleArray()
                Dim y(x.Length - 1) As Single

                For i As Integer = 0 To x.Length - 1
                    y(i) = CSng(std.Pow(x(i), exponent))
                Next

                Return JaxArray.Array(y, value.Shape, DType.Float32, value.DeviceId)
            Else
                Dim x As Double() = value.AsDoubleArray()
                Dim y(x.Length - 1) As Double

                For i As Integer = 0 To x.Length - 1
                    y(i) = std.Pow(x(i), exponent)
                Next

                Return JaxArray.Array(y, value.Shape, DType.Float64, value.DeviceId)
            End If
        End Function

        Private Function Reduce(op As String, value As JaxArray, attrs As OpAttrs) As JaxArray
            Dim axis As Integer? = attrs.GetNullableInt("axis")
            Dim keepdims As Boolean = attrs.GetBoolean("keepdims")

            If axis.HasValue Then
                axis = ShapeUtil.NormalizeAxis(axis.Value, value.Shape.Length)
            End If

            If value.DType = DType.Float32 Then
                Dim result As TensorF = If(op = "reduce_mean",
                                           _float32.Mean(value.Float32Data, axis, keepdims),
                                           _float32.Sum(value.Float32Data, axis, keepdims))

                Return New JaxArray(result, value.DeviceId)
            Else
                Dim result As Tensor = If(op = "reduce_mean",
                                          _float64.Mean(value.Float64Data, axis, keepdims),
                                          _float64.Sum(value.Float64Data, axis, keepdims))

                Return New JaxArray(result, value.DeviceId)
            End If
        End Function

        Private Function Softmax(op As String, value As JaxArray, attrs As OpAttrs) As JaxArray
            Dim axis As Integer = ShapeUtil.NormalizeAxis(attrs.GetInt("axis", -1), value.Shape.Length)

            If value.DType = DType.Float32 Then
                Dim result As TensorF = If(op = "softmax",
                                           _float32.Softmax(value.Float32Data, axis),
                                           _float32.LogSoftmax(value.Float32Data, axis))

                Return New JaxArray(result, value.DeviceId)
            Else
                Dim result As Tensor = If(op = "softmax",
                                          _float64.Softmax(value.Float64Data, axis),
                                          _float64.LogSoftmax(value.Float64Data, axis))

                Return New JaxArray(result, value.DeviceId)
            End If
        End Function

        Private Function MatMul(left As JaxArray, right As JaxArray) As JaxArray
            If left.DType <> right.DType Then
                Throw New ArgumentException("matmul 要求两个输入 dtype 相同")
            End If

            If left.Shape.Length <> 2 OrElse right.Shape.Length <> 2 Then
                Throw New ArgumentException("首期 matmul 只支持二维矩阵")
            End If

            If left.DType = DType.Float32 Then
                Return New JaxArray(_float32.MatMul(left.Float32Data, right.Float32Data), left.DeviceId)
            End If

            Return New JaxArray(_float64.MatMul(left.Float64Data, right.Float64Data), left.DeviceId)
        End Function

        Private Function Transpose(value As JaxArray) As JaxArray
            If value.Shape.Length <> 2 Then
                Throw New ArgumentException("首期 transpose 只支持二维矩阵")
            End If

            If value.DType = DType.Float32 Then
                Return New JaxArray(_float32.Transpose(value.Float32Data), value.DeviceId)
            End If

            Return New JaxArray(_float64.Transpose(value.Float64Data), value.DeviceId)
        End Function

    End Class

End Namespace
