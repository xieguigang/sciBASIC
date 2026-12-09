Namespace Lua.Runtime

    ''' <summary>Lua error carrying an arbitrary Lua value and a captured traceback.</summary>
    Public NotInheritable Class LuaError
        Inherits Exception

        Public ReadOnly Property Value As LuaValue
        Public Property Traceback As String

        Public Sub New(value As LuaValue, Optional message As String = Nothing, Optional inner As Exception = Nothing)
            MyBase.New(If(String.IsNullOrEmpty(message), value.ToString(), message), inner)
            Me.Value = value
            Me.Traceback = ""
        End Sub

        Public Shared Function FromMessage(message As String) As LuaError
            Return New LuaError(LuaValue.FromString(message), message)
        End Function
    End Class

End Namespace
