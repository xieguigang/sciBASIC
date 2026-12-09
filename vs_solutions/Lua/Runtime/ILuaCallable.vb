Namespace Lua.Runtime

    Public Interface ILuaCallable
        Function Invoke(state As LuaState, arguments As LuaValue()) As LuaValue()
    End Interface

    Public NotInheritable Class LuaNativeFunction
        Implements ILuaCallable

        Public Delegate Function NativeHandler(state As LuaState, arguments As LuaValue()) As LuaValue()

        Public ReadOnly Property Name As String
        Public ReadOnly Property Handler As NativeHandler

        Public Sub New(name As String, handler As NativeHandler)
            Me.Name = name
            Me.Handler = handler
        End Sub

        Public Function Invoke(state As LuaState, arguments As LuaValue()) As LuaValue() Implements ILuaCallable.Invoke
            Return Handler(state, arguments)
        End Function

        Public Overrides Function ToString() As String
            Return $"function: native ({Name})"
        End Function
    End Class

End Namespace
