Namespace Lua.Runtime

    ''' <summary>
    ''' Base class for host objects exposed to Lua. CLR proxies derive from it and
    ''' provide member access through their own metadata caches.
    ''' </summary>
    Public MustInherit Class LuaUserData
        Public MustOverride Function GetMember(name As String) As LuaValue
        Public MustOverride Sub SetMember(name As String, value As LuaValue)

        Public Overridable Function TryInvoke(state As LuaState, arguments As LuaValue(), ByRef result As LuaValue()) As Boolean
            result = Nothing
            Return False
        End Function

        Public Overridable Function DisplayString() As String
            Return GetType().Name
        End Function

        Public Overridable Function RawLength() As Long
            Return 0
        End Function

        Public Overridable Function IdentityEquals(other As LuaUserData) As Boolean
            Return Object.ReferenceEquals(Me, other)
        End Function

        ''' <summary>Returns the underlying CLR target when the userdata is a proxy.</summary>
        Public Overridable Function Unwrap() As Object
            Return Me
        End Function

        Public Overridable Function GetUserValue() As LuaValue
            Return LuaValue.Nil
        End Function

        Public Overridable Sub SetUserValue(value As LuaValue)
        End Sub
    End Class

End Namespace
