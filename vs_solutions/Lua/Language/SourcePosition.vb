Namespace Lua.Language

    ''' <summary>Source location used by parser and runtime diagnostics.</summary>
    Public NotInheritable Class SourcePosition
        Public ReadOnly Property Line As Integer
        Public ReadOnly Property Column As Integer
        Public ReadOnly Property SourceName As String

        Public Sub New(line As Integer, column As Integer, Optional sourceName As String = Nothing)
            Me.Line = line
            Me.Column = column
            Me.SourceName = If(sourceName, "[string]")
        End Sub

        Public Overrides Function ToString() As String
            Return SourceName & ":" & Line.ToString(Globalization.CultureInfo.InvariantCulture) & ":" &
                   Column.ToString(Globalization.CultureInfo.InvariantCulture)
        End Function
    End Class

End Namespace
