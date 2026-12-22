' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ir/Var.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core

Namespace Jax.IR

    ''' <summary>
    ''' 单个 jaxpr 内的 SSA 值。
    ''' </summary>
    Public Structure Var

        Public Sub New(id As Integer, aval As Aval)
            Me.Id = id
            Me.Aval = aval
        End Sub

        Public ReadOnly Property Id As Integer
        Public ReadOnly Property Aval As Aval

        Public Overrides Function ToString() As String
            Return $"%{Id}:{Aval}"
        End Function

    End Structure

End Namespace
