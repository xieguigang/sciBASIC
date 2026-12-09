Namespace Lua.Runtime

    ''' <summary>A reference cell shared by a closure and its activating frame.</summary>
    Public NotInheritable Class LuaUpvalue
        Private Shared NextIdValue As Long

        Public ReadOnly Property Id As Long
        Public Property Value As LuaValue

        Public Sub New(value As LuaValue)
            Me.Value = value
            Me.Id = System.Threading.Interlocked.Increment(NextIdValue)
        End Sub
    End Class

End Namespace
