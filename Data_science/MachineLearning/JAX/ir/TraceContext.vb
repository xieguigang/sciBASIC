' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ir/TraceContext.vb
' /********************************************************************************/

Namespace Jax.IR

    ''' <summary>
    ''' 一层 trace。嵌套变换各自持有独立 builder。
    ''' </summary>
    Public NotInheritable Class TraceContext

        Public Sub New(name As String, Optional parent As TraceContext = Nothing)
            Me.Name = name
            Me.Parent = parent
            Me.Builder = New JaxprBuilder()
        End Sub

        Public ReadOnly Property Name As String
        Public ReadOnly Property Parent As TraceContext
        Public ReadOnly Property Builder As JaxprBuilder

    End Class

End Namespace
