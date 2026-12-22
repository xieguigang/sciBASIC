' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  core/Aval.vb
' /********************************************************************************/

Namespace Jax.Core

    ''' <summary>
    ''' 抽象值：tracing、shape/dtype 推断与 JIT 缓存键的基础。
    ''' </summary>
    Public NotInheritable Class Aval

        Private ReadOnly _shape As Integer()
        Private ReadOnly _dtype As DType
        Private ReadOnly _deviceId As Integer

        Public Sub New(shape As Integer(), dtype As DType, Optional deviceId As Integer = 0)
            If shape Is Nothing Then
                Throw New ArgumentNullException(NameOf(shape))
            End If

            If Not dtype.IsFloat() Then
                Throw New ArgumentException($"首期只支持浮点 dtype，收到 {dtype}", NameOf(dtype))
            End If

            Call ShapeUtil.SizeOf(shape)

            _shape = CType(shape.Clone(), Integer())
            _dtype = dtype
            _deviceId = deviceId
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

        Public ReadOnly Property IsScalar As Boolean
            Get
                Return _shape.Length = 0 OrElse Length = 1
            End Get
        End Property

        Public Function WithDevice(deviceId As Integer) As Aval
            Return New Aval(_shape, _dtype, deviceId)
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            Dim other = TryCast(obj, Aval)

            If other Is Nothing Then Return False

            Return _dtype = other._dtype AndAlso
                _deviceId = other._deviceId AndAlso
                _shape.SequenceEqual(other._shape)
        End Function

        Public Overrides Function GetHashCode() As Integer
            Dim h As New HashCode()

            h.Add(_dtype)
            h.Add(_deviceId)

            For Each size As Integer In _shape
                h.Add(size)
            Next

            Return h.ToHashCode()
        End Function

        Public Overrides Function ToString() As String
            Return $"{_dtype.TypeName()}[{ShapeUtil.ShapeText(_shape)}]@{_deviceId}"
        End Function

    End Class

End Namespace
