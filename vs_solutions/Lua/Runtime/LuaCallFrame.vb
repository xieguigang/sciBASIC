Namespace Lua.Runtime

    Public NotInheritable Class LuaCallFrame
        Public Property FunctionName As String
        Public Property SourceName As String
        Public Property CurrentLine As Integer

        Public Sub New(functionName As String, sourceName As String, Optional currentLine As Integer = 0)
            Me.FunctionName = functionName
            Me.SourceName = sourceName
            Me.CurrentLine = currentLine
        End Sub

        Public Overrides Function ToString() As String
            Return $"{FunctionName} ({SourceName}:{CurrentLine})"
        End Function
    End Class

End Namespace
