Imports System.IO

Namespace Lua.Runtime

    ''' <summary>Input/output channels used by print, io and the debug library.</summary>
    Public NotInheritable Class LuaIO
        Public Property Input As TextReader
        Public Property Output As TextWriter
        Public Property ErrorOutput As TextWriter

        Public Sub New(Optional input As TextReader = Nothing,
                       Optional output As TextWriter = Nothing,
                       Optional errorOutput As TextWriter = Nothing)
            Me.Input = If(input, Console.In)
            Me.Output = If(output, Console.Out)
            Me.ErrorOutput = If(errorOutput, Console.Error)
        End Sub

        Public Shared Function [Default]() As LuaIO
            Return New LuaIO()
        End Function
    End Class

End Namespace
