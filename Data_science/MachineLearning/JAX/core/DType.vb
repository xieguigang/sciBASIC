' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  core/DType.vb
' /********************************************************************************/

Namespace Jax.Core

    ''' <summary>
    ''' 首期支持的浮点存储类型。
    ''' </summary>
    Public Enum DType
        Float64
        Float32
    End Enum

    Public Module DTypeExtensions

        <System.Runtime.CompilerServices.Extension>
        Public Function IsFloat(dtype As DType) As Boolean
            Return dtype = DType.Float64 OrElse dtype = DType.Float32
        End Function

        <System.Runtime.CompilerServices.Extension>
        Public Function TypeName(dtype As DType) As String
            Select Case dtype
                Case DType.Float32
                    Return "float32"
                Case Else
                    Return "float64"
            End Select
        End Function

    End Module

End Namespace
