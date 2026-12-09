Namespace Lua.Language

    Public Class ParseException
        Inherits Exception

        Public ReadOnly Property Position As SourcePosition

        Public Sub New(message As String, Optional position As SourcePosition = Nothing)
            MyBase.New(If(position Is Nothing, message, $"{position.SourceName}:{position.Line}:{position.Column}: {message}"))
            Me.Position = position
        End Sub

        Public Sub New(message As String, inner As Exception, Optional position As SourcePosition = Nothing)
            MyBase.New(If(position Is Nothing, message, $"{position.SourceName}:{position.Line}:{position.Column}: {message}"), inner)
            Me.Position = position
        End Sub
    End Class

End Namespace
