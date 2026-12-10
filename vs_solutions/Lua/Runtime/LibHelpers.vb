Option Strict On

Imports System
Imports System.Collections.Generic

Namespace Runtime

    ''' <summary>Small helpers shared by the standard library modules.</summary>
    Public NotInheritable Class LibHelpers
        Private Sub New()
        End Sub

        Public Shared Function Native(name As String, handler As LuaNativeFunction.NativeHandler) As LuaValue
            Return LuaValue.FromNative(name, handler)
        End Function

        Public Shared Sub AddFunction(table As LuaTable, name As String, handler As LuaNativeFunction.NativeHandler)
            table.RawSet(LuaValue.FromString(name), LuaValue.FromNative(name, handler))
        End Sub

        Public Shared Sub AddFunction(table As LuaTable, name As String, handler As Func(Of LuaState, LuaValue(), LuaValue))
            AddFunction(table, name, Function(state As LuaState, arguments As LuaValue()) As LuaValue()
                                          Return New LuaValue() {handler(state, arguments)}
                                      End Function)
        End Sub

        Public Shared Sub AddFunction(table As LuaTable, name As String, value As LuaValue)
            table.RawSet(LuaValue.FromString(name), value)
        End Sub

        Public Shared Sub AddValue(table As LuaTable, name As String, value As LuaValue)
            table.RawSet(LuaValue.FromString(name), value)
        End Sub

        Public Shared Function Values(ParamArray items As LuaValue()) As LuaValue()
            Return items
        End Function

        Public Shared Function Table(ParamArray items As LuaValue()) As LuaTable
            Dim result As New LuaTable()
            For i = 0 To items.Length - 1
                result.RawSet(LuaValue.FromInteger(CLng(i + 1)), items(i))
            Next
            Return result
        End Function

        Public Shared Function BooleanValue(value As Boolean) As LuaValue
            Return LuaValue.FromBoolean(value)
        End Function

        Public Shared Function IntegerValue(value As Long) As LuaValue
            Return LuaValue.FromInteger(value)
        End Function
    End Class

End Namespace
