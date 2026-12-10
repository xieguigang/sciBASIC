Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.AST
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Language

Namespace Runtime

    ''' <summary>A Lua function created from the AST. Local variables are captured by reference.</summary>
    Public NotInheritable Class LuaClosure
        Implements ILuaCallable

        Public ReadOnly Property Name As String
        Public ReadOnly Property Parameters As List(Of String)
        Public ReadOnly Property IsVararg As Boolean
        Public ReadOnly Property Body As Block
        Public ReadOnly Property Position As SourcePosition
        Public ReadOnly Property Captured As Dictionary(Of String, LuaUpvalue)
        Public Property EnvironmentCell As LuaUpvalue

        Public Sub New(body As Block, parameters As List(Of String), isVararg As Boolean,
                       captured As Dictionary(Of String, LuaUpvalue), environmentCell As LuaUpvalue,
                       Optional name As String = "function", Optional position As SourcePosition = Nothing)
            Me.Body = body
            Me.Parameters = If(parameters, New List(Of String)())
            Me.IsVararg = isVararg
            Me.Captured = If(captured, New Dictionary(Of String, LuaUpvalue)())
            Me.EnvironmentCell = environmentCell
            Me.Name = name
            Me.Position = position
        End Sub

        Public Sub New(chunk As Chunk, environment As LuaTable, Optional name As String = "[string]")
            Me.New(New Block(chunk.Body, chunk.Position), New List(Of String)(), True,
                   New Dictionary(Of String, LuaUpvalue)(),
                   New LuaUpvalue(LuaValue.FromTable(environment)), name, chunk.Position)
        End Sub

        Public Function Invoke(state As LuaState, arguments As LuaValue()) As LuaValue() Implements ILuaCallable.Invoke
            Return Evaluator.InvokeClosure(Me, state, arguments)
        End Function

        Public Overrides Function ToString() As String
            Return "function: " & If(Name, "lua")
        End Function
    End Class

End Namespace
