' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  core/JaxArray.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Jax.Core

    ''' <summary>
    ''' 不可变语义的 JAX 数组：Float64 由 <see cref="Tensor"/> 承载，Float32 由 <see cref="TensorF"/> 承载。
    ''' </summary>
    Public NotInheritable Class JaxArray

        Private ReadOnly _double As Tensor
        Private ReadOnly _single As TensorF
        Private ReadOnly _shape As Integer()
        Private ReadOnly _dtype As DType
        Private ReadOnly _deviceId As Integer

        Public Sub New(data As Tensor, Optional deviceId As Integer = 0)
            If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))

            _double = data
            _shape = CType(data.Shape.Clone(), Integer())
            _dtype = DType.Float64
            _deviceId = deviceId
        End Sub

        Public Sub New(data As TensorF, Optional deviceId As Integer = 0)
            If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))

            _single = data
            _shape = CType(data.Shape.Clone(), Integer())
            _dtype = DType.Float32
            _deviceId = deviceId
        End Sub

        Public Sub New(data As Double(), shape As Integer(),
                       Optional dtype As DType = DType.Float64,
                       Optional deviceId As Integer = 0)
            Call ShapeUtil.SizeOf(shape)

            _shape = CType(shape.Clone(), Integer())
            _dtype = dtype
            _deviceId = deviceId

            If dtype = DType.Float32 Then
                _single = New TensorF(data.Select(Function(x) CSng(x)).ToArray(), shape)
            ElseIf dtype = DType.Float64 Then
                _double = New Tensor(data, shape)
            Else
                Throw New ArgumentException($"不支持的 dtype：{dtype}", NameOf(dtype))
            End If
        End Sub

        Public Sub New(data As Single(), shape As Integer(),
                       Optional dtype As DType = DType.Float32,
                       Optional deviceId As Integer = 0)
            Call ShapeUtil.SizeOf(shape)

            _shape = CType(shape.Clone(), Integer())
            _dtype = dtype
            _deviceId = deviceId

            If dtype = DType.Float32 Then
                _single = New TensorF(data, shape)
            ElseIf dtype = DType.Float64 Then
                _double = New Tensor(data.Select(Function(x) CDbl(x)).ToArray(), shape)
            Else
                Throw New ArgumentException($"不支持的 dtype：{dtype}", NameOf(dtype))
            End If
        End Sub

        Public ReadOnly Property Shape As Integer()
            Get
                Return _shape
            End Get
        End Property

        Public ReadOnly Property DType As DType
            Get
                Return _dtype
            End Get
        End Property

        Public ReadOnly Property DeviceId As Integer
            Get
                Return _deviceId
            End Get
        End Property

        Public ReadOnly Property Length As Integer
            Get
                Return ShapeUtil.SizeOf(_shape)
            End Get
        End Property

        Public ReadOnly Property Aval As Aval
            Get
                Return New Aval(_shape, _dtype, _deviceId)
            End Get
        End Property

        Public ReadOnly Property Float64Data As Tensor
            Get
                If _dtype <> DType.Float64 OrElse _double Is Nothing Then
                    Throw New InvalidOperationException($"该数组不是 Float64（实际 {_dtype.TypeName()}）")
                End If

                Return _double
            End Get
        End Property

        Public ReadOnly Property Float32Data As TensorF
            Get
                If _dtype <> DType.Float32 OrElse _single Is Nothing Then
                    Throw New InvalidOperationException($"该数组不是 Float32（实际 {_dtype.TypeName()}）")
                End If

                Return _single
            End Get
        End Property

        Public Function AsDoubleArray() As Double()
            If _dtype = DType.Float64 Then
                Return _double.Data
            End If

            Return _single.Data.Select(Function(x) CDbl(x)).ToArray()
        End Function

        Public Function AsSingleArray() As Single()
            If _dtype = DType.Float32 Then
                Return _single.Data
            End If

            Return _double.Data.Select(Function(x) CSng(x)).ToArray()
        End Function

        Public Function ToFloat64() As JaxArray
            If _dtype = DType.Float64 Then Return Me
            Return New JaxArray(_single.ToTensor(), _deviceId)
        End Function

        Public Function ToFloat32() As JaxArray
            If _dtype = DType.Float32 Then Return Me
            Return New JaxArray(TensorF.FromTensor(_double), _deviceId)
        End Function

        Public Function Clone() As JaxArray
            If _dtype = DType.Float64 Then
                Return New JaxArray(CType(_double.Clone(), Tensor), _deviceId)
            End If

            Return New JaxArray(CType(_single.Clone(), TensorF), _deviceId)
        End Function

        Public Shared Function Scalar(value As Double,
                                       Optional dtype As DType = DType.Float64,
                                       Optional deviceId As Integer = 0) As JaxArray
            If dtype = DType.Float32 Then
                Return New JaxArray(TensorF.Scalar(CSng(value)), deviceId)
            End If

            Return New JaxArray(Tensor.Scalar(value), deviceId)
        End Function

        Public Shared Function Zeros(shape As Integer(), dtype As DType,
                                     Optional deviceId As Integer = 0) As JaxArray
            Call ShapeUtil.SizeOf(shape)

            If dtype = DType.Float32 Then
                Return New JaxArray(TensorF.Zeros(shape), deviceId)
            End If

            Return New JaxArray(Tensor.Zeros(shape), deviceId)
        End Function

        Public Shared Function Ones(shape As Integer(), dtype As DType,
                                    Optional deviceId As Integer = 0) As JaxArray
            Call ShapeUtil.SizeOf(shape)

            If dtype = DType.Float32 Then
                Return New JaxArray(TensorF.Ones(shape), deviceId)
            End If

            Return New JaxArray(Tensor.Ones(shape), deviceId)
        End Function

        Public Shared Function [Array](data As Double(), shape As Integer(),
                                       Optional dtype As DType = DType.Float64,
                                       Optional deviceId As Integer = 0) As JaxArray
            Return New JaxArray(data, shape, dtype, deviceId)
        End Function

        Public Shared Function [Array](data As Single(), shape As Integer(),
                                       Optional dtype As DType = DType.Float32,
                                       Optional deviceId As Integer = 0) As JaxArray
            Return New JaxArray(data, shape, dtype, deviceId)
        End Function

        Public Overrides Function ToString() As String
            Return $"JaxArray<{_dtype.TypeName()}>[{ShapeUtil.ShapeText(_shape)}]"
        End Function

    End Class

End Namespace
