' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/Precision.vb
'
'  全局精度策略：floatx() / set_floatx()。
'  默认双精度（与既有 Tensor 引擎一致），可切换到单精度。
' /********************************************************************************/

Namespace Keras

    ''' <summary>Keras 层的元素类型。</summary>
    Public Enum DType As Byte

        ''' <summary>双精度（对应 <see cref="Tensor"/>）。</summary>
        Float64 = 0

        ''' <summary>单精度（对应 <see cref="TensorF"/>）。</summary>
        Float32 = 1

    End Enum

    ''' <summary>全局精度策略（对应 <c>keras.backend</c> 的 floatx）。</summary>
    Public Module backend

        Private _floatx As DType = DType.Float64

        ''' <summary>当前默认精度。</summary>
        Public Function floatx() As DType
            Return _floatx
        End Function

        ''' <summary>设置默认精度。</summary>
        ''' <param name="value">目标精度</param>
        Public Sub set_floatx(value As DType)
            _floatx = value
        End Sub

        ''' <summary>按名字设置默认精度（<c>float32</c> / <c>float64</c>）。</summary>
        ''' <param name="name">精度名</param>
        Public Sub set_floatx(name As String)
            _floatx = parse(name)
        End Sub

        ''' <summary>解析精度名。</summary>
        ''' <param name="name">精度名</param>
        Public Function parse(name As String) As DType
            Select Case If(name, "").Trim().ToLowerInvariant()
                Case "float32", "f32", "single"
                    Return DType.Float32
                Case "float64", "f64", "double", ""
                    Return DType.Float64
                Case Else
                    Throw New ArgumentException($"未知的精度类型：{name}")
            End Select
        End Function

        ''' <summary>精度名（存档用）。</summary>
        ''' <param name="dtype">精度</param>
        Public Function name(dtype As DType) As String
            Return If(dtype = DType.Float32, "float32", "float64")
        End Function

    End Module

End Namespace
