Namespace Lua.Language

    Public NotInheritable Class Token
        Public ReadOnly Property Type As TokenType
        Public ReadOnly Property Text As String
        Public ReadOnly Property Position As SourcePosition

        ' Literal payloads. IntegerLiteral uses IntegerValue, FloatLiteral uses NumberValue,
        ' StringLiteral uses StringBytes (Lua strings are byte sequences).
        Public ReadOnly Property IntegerValue As Long
        Public ReadOnly Property NumberValue As Double
        Public ReadOnly Property StringValue As Byte()

        Public Sub New(type As TokenType, text As String, position As SourcePosition,
                       Optional integerValue As Long = 0,
                       Optional numberValue As Double = 0,
                       Optional stringValue As Byte() = Nothing)
            Me.Type = type
            Me.Text = text
            Me.Position = position
            Me.IntegerValue = integerValue
            Me.NumberValue = numberValue
            Me.StringValue = stringValue
        End Sub

        Public Overrides Function ToString() As String
            Return Text
        End Function
    End Class

End Namespace
