Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text

Namespace Language

    ''' <summary>
    ''' Lua 5.4 lexer. Literal payloads are carried on the token itself:
    ''' integers in <see cref="Token.IntegerValue"/>, floats in
    ''' <see cref="Token.NumberValue"/> and strings (as UTF-8 byte sequences)
    ''' in <see cref="Token.StringValue"/>.
    ''' </summary>
    Public NotInheritable Class Lexer

        Private Shared ReadOnly Keywords As New Dictionary(Of String, TokenType) From {
            {"and", TokenType.And},
            {"break", TokenType.Break},
            {"do", TokenType.Do},
            {"else", TokenType.Else},
            {"elseif", TokenType.Elseif},
            {"end", TokenType.End},
            {"false", TokenType.False},
            {"for", TokenType.For},
            {"function", TokenType.Function},
            {"goto", TokenType.Goto},
            {"if", TokenType.If},
            {"in", TokenType.In},
            {"local", TokenType.Local},
            {"nil", TokenType.Nil},
            {"not", TokenType.Not},
            {"or", TokenType.Or},
            {"repeat", TokenType.Repeat},
            {"return", TokenType.Return},
            {"then", TokenType.Then},
            {"true", TokenType.True},
            {"until", TokenType.Until},
            {"while", TokenType.While},
            {"import", TokenType.Import},
            {"as", TokenType.As},
            {"from", TokenType.From}
        }

        Private ReadOnly _source As String
        Private ReadOnly _sourceName As String
        Private _pos As Integer
        Private _line As Integer = 1
        Private _col As Integer = 1

        Public Sub New(source As String, Optional sourceName As String = "[string]")
            _source = If(source, String.Empty)
            _sourceName = If(sourceName, "[string]")
        End Sub

        ''' <summary>Tokenise the whole source, ending with an <see cref="TokenType.Eof"/> token.</summary>
        Public Function Tokenize() As List(Of Token)
            _pos = 0
            _line = 1
            _col = 1

            Dim tokens As New List(Of Token)()
            SkipShebang()

            While True
                Dim token As Token = NextToken()
                tokens.Add(token)
                If token.Type = TokenType.Eof Then Exit While
            End While

            Return tokens
        End Function

        ' ---------------- scanner helpers ----------------

        Private ReadOnly Property Cur As Char
            Get
                If _pos >= _source.Length Then Return ChrW(0)
                Return _source(_pos)
            End Get
        End Property

        Private ReadOnly Property Peek As Char
            Get
                If _pos + 1 >= _source.Length Then Return ChrW(0)
                Return _source(_pos + 1)
            End Get
        End Property

        Private ReadOnly Property Peek2 As Char
            Get
                If _pos + 2 >= _source.Length Then Return ChrW(0)
                Return _source(_pos + 2)
            End Get
        End Property

        Private ReadOnly Property Here As SourcePosition
            Get
                Return New SourcePosition(_line, _col, _sourceName)
            End Get
        End Property

        Private Sub Advance()
            If _pos >= _source.Length Then Return

            Dim c As Char = _source(_pos)
            _pos += 1

            If c = ChrW(13) Then
                ' treat CRLF as one newline
                If _pos < _source.Length AndAlso _source(_pos) = ChrW(10) Then _pos += 1
                _line += 1
                _col = 1
            ElseIf c = ChrW(10) Then
                _line += 1
                _col = 1
            Else
                _col += 1
            End If
        End Sub

        Private Shared Function IsDigit(c As Char) As Boolean
            Return c >= "0"c AndAlso c <= "9"c
        End Function

        Private Shared Function IsHexDigit(c As Char) As Boolean
            Return IsDigit(c) OrElse (c >= "a"c AndAlso c <= "f"c) OrElse (c >= "A"c AndAlso c <= "F"c)
        End Function

        Private Shared Function HexValue(c As Char) As Integer
            If IsDigit(c) Then Return AscW(c) - AscW("0"c)
            If c >= "a"c AndAlso c <= "f"c Then Return AscW(c) - AscW("a"c) + 10
            Return AscW(c) - AscW("A"c) + 10
        End Function

        Private Shared Function IsIdentStart(c As Char) As Boolean
            Return (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c) OrElse c = "_"c
        End Function

        Private Shared Function IsIdentPart(c As Char) As Boolean
            Return IsIdentStart(c) OrElse IsDigit(c)
        End Function

        Private Shared Function ToSigned(value As ULong) As Long
            Return BitConverter.ToInt64(BitConverter.GetBytes(value), 0)
        End Function

        Private Function MakeToken(type As TokenType, startPos As Integer, startLine As Integer, startCol As Integer) As Token
            Dim text As String = _source.Substring(startPos, _pos - startPos)
            Return New Token(type, text, New SourcePosition(startLine, startCol, _sourceName))
        End Function

        Private Function Take(type As TokenType, count As Integer, startPos As Integer, startLine As Integer, startCol As Integer) As Token
            For i As Integer = 1 To count
                Advance()
            Next
            Return MakeToken(type, startPos, startLine, startCol)
        End Function

        Private Sub SkipShebang()
            If _source.StartsWith("#!", StringComparison.Ordinal) Then
                While _pos < _source.Length AndAlso Cur <> ChrW(10) AndAlso Cur <> ChrW(13)
                    Advance()
                End While
            End If
        End Sub

        ''' <summary>Skips whitespace, line comments and long comments.</summary>
        Private Sub SkipTrivia()
            While _pos < _source.Length
                Dim c As Char = Cur

                If c = " "c OrElse c = vbTab OrElse c = ChrW(11) OrElse c = ChrW(12) OrElse
                   c = ChrW(10) OrElse c = ChrW(13) Then
                    Advance()
                ElseIf c = "-"c AndAlso Peek = "-"c Then
                    Dim start As SourcePosition = Here
                    Advance()
                    Advance()

                    Dim level As Integer = LongBracketLevel()
                    If level >= 0 Then
                        SkipLongComment(level, start)
                    Else
                        While _pos < _source.Length AndAlso Cur <> ChrW(10) AndAlso Cur <> ChrW(13)
                            Advance()
                        End While
                    End If
                Else
                    Exit While
                End If
            End While
        End Sub

        ''' <summary>
        ''' When <see cref="Cur"/> is '[', returns the number of '=' in a long-bracket
        ''' opener, or -1 when this is just an index bracket.
        ''' </summary>
        Private Function LongBracketLevel() As Integer
            If Cur <> "["c Then Return -1

            Dim i As Integer = _pos + 1
            While i < _source.Length AndAlso _source(i) = "="c
                i += 1
            End While

            If i < _source.Length AndAlso _source(i) = "["c Then Return i - _pos - 1
            Return -1
        End Function

        Private Function AtClosingBracket(level As Integer) As Boolean
            If Cur <> "]"c Then Return False

            Dim i As Integer = _pos + 1
            For n As Integer = 1 To level
                If i >= _source.Length OrElse _source(i) <> "="c Then Return False
                i += 1
            Next

            Return i < _source.Length AndAlso _source(i) = "]"c
        End Function

        Private Sub SkipLongComment(level As Integer, start As SourcePosition)
            For n As Integer = 1 To level + 2
                Advance()
            Next

            While _pos < _source.Length AndAlso Not AtClosingBracket(level)
                Advance()
            End While

            If _pos >= _source.Length Then
                Throw New ParseException("unfinished long comment", start)
            End If

            For n As Integer = 1 To level + 2
                Advance()
            Next
        End Sub

        ' ---------------- token dispatch ----------------

        Private Function NextToken() As Token
            SkipTrivia()

            Dim startPos As Integer = _pos
            Dim startLine As Integer = _line
            Dim startCol As Integer = _col
            Dim pos As SourcePosition = New SourcePosition(startLine, startCol, _sourceName)

            If _pos >= _source.Length Then
                Return New Token(TokenType.Eof, "", pos)
            End If

            Dim c As Char = Cur

            If IsIdentStart(c) Then
                Dim name As New StringBuilder()
                While IsIdentPart(Cur)
                    name.Append(Cur)
                    Advance()
                End While

                Dim text As String = name.ToString()
                Dim type As TokenType
                If Not Keywords.TryGetValue(text, type) Then type = TokenType.Identifier
                Return New Token(type, text, pos)
            End If

            If IsDigit(c) OrElse (c = "."c AndAlso IsDigit(Peek)) Then
                Return ScanNumber(startPos, startLine, startCol)
            End If

            If c = """"c OrElse c = "'"c Then
                Return ScanShortString(c, startPos, startLine, startCol)
            End If

            If c = "["c AndAlso LongBracketLevel() >= 0 Then
                Return ScanLongString(LongBracketLevel(), startPos, startLine, startCol)
            End If

            Select Case c
                Case "+"c : Return Take(TokenType.Plus, 1, startPos, startLine, startCol)
                Case "-"c : Return Take(TokenType.Minus, 1, startPos, startLine, startCol)
                Case "*"c : Return Take(TokenType.Star, 1, startPos, startLine, startCol)
                Case "%"c : Return Take(TokenType.Percent, 1, startPos, startLine, startCol)
                Case "^"c : Return Take(TokenType.Caret, 1, startPos, startLine, startCol)
                Case "#"c : Return Take(TokenType.Hash, 1, startPos, startLine, startCol)
                Case "&"c : Return Take(TokenType.Ampersand, 1, startPos, startLine, startCol)
                Case "|"c : Return Take(TokenType.Pipe, 1, startPos, startLine, startCol)
                Case "("c : Return Take(TokenType.LeftParen, 1, startPos, startLine, startCol)
                Case ")"c : Return Take(TokenType.RightParen, 1, startPos, startLine, startCol)
                Case "{"c : Return Take(TokenType.LeftBrace, 1, startPos, startLine, startCol)
                Case "}"c : Return Take(TokenType.RightBrace, 1, startPos, startLine, startCol)
                Case "["c : Return Take(TokenType.LeftBracket, 1, startPos, startLine, startCol)
                Case "]"c : Return Take(TokenType.RightBracket, 1, startPos, startLine, startCol)
                Case ";"c : Return Take(TokenType.Semicolon, 1, startPos, startLine, startCol)
                Case ","c : Return Take(TokenType.Comma, 1, startPos, startLine, startCol)

                Case "/"c
                    If Peek = "/"c Then Return Take(TokenType.DoubleSlash, 2, startPos, startLine, startCol)
                    Return Take(TokenType.Slash, 1, startPos, startLine, startCol)

                Case "~"c
                    If Peek = "="c Then Return Take(TokenType.TildeEqual, 2, startPos, startLine, startCol)
                    Return Take(TokenType.Tilde, 1, startPos, startLine, startCol)

                Case "="c
                    If Peek = "="c Then Return Take(TokenType.EqualEqual, 2, startPos, startLine, startCol)
                    Return Take(TokenType.Equal, 1, startPos, startLine, startCol)

                Case "<"c
                    If Peek = "="c Then Return Take(TokenType.LessEqual, 2, startPos, startLine, startCol)
                    If Peek = "<"c Then Return Take(TokenType.ShiftLeft, 2, startPos, startLine, startCol)
                    Return Take(TokenType.Less, 1, startPos, startLine, startCol)

                Case ">"c
                    If Peek = "="c Then Return Take(TokenType.GreaterEqual, 2, startPos, startLine, startCol)
                    If Peek = ">"c Then Return Take(TokenType.ShiftRight, 2, startPos, startLine, startCol)
                    Return Take(TokenType.Greater, 1, startPos, startLine, startCol)

                Case ":"c
                    If Peek = ":"c Then Return Take(TokenType.DoubleColon, 2, startPos, startLine, startCol)
                    Return Take(TokenType.Colon, 1, startPos, startLine, startCol)

                Case "."c
                    If Peek = "."c Then
                        If Peek2 = "."c Then Return Take(TokenType.Vararg, 3, startPos, startLine, startCol)
                        Return Take(TokenType.Concat, 2, startPos, startLine, startCol)
                    End If
                    Return Take(TokenType.Dot, 1, startPos, startLine, startCol)

                Case Else
                    Throw New ParseException("unexpected character '" & c & "'", pos)
            End Select
        End Function

        ' ---------------- numbers ----------------

        Private Function ScanNumber(startPos As Integer, startLine As Integer, startCol As Integer) As Token
            If Cur = "0"c AndAlso (Peek = "x"c OrElse Peek = "X"c) Then
                Return ScanHexNumber(startPos, startLine, startCol)
            End If
            Return ScanDecimalNumber(startPos, startLine, startCol)
        End Function

        Private Function ScanHexNumber(startPos As Integer, startLine As Integer, startCol As Integer) As Token
            Dim pos As SourcePosition = New SourcePosition(startLine, startCol, _sourceName)
            Advance() ' 0
            Advance() ' x / X

            Dim whole As New StringBuilder()
            While IsHexDigit(Cur)
                whole.Append(Cur)
                Advance()
            End While

            Dim fraction As New StringBuilder()
            Dim hasDot As Boolean = False
            If Cur = "."c AndAlso Peek <> "."c Then
                hasDot = True
                Advance()
                While IsHexDigit(Cur)
                    fraction.Append(Cur)
                    Advance()
                End While
            End If

            If whole.Length + fraction.Length = 0 Then
                Throw New ParseException("hexadecimal numeral has no digits", pos)
            End If

            Dim hasExp As Boolean = False
            Dim exponent As Integer = 0
            If Cur = "p"c OrElse Cur = "P"c Then
                hasExp = True
                Advance()

                Dim negative As Boolean = False
                If Cur = "+"c OrElse Cur = "-"c Then
                    negative = (Cur = "-"c)
                    Advance()
                End If

                Dim expStart As Integer = _pos
                While IsDigit(Cur)
                    Advance()
                End While
                If _pos = expStart Then
                    Throw New ParseException("hexadecimal numeral has no exponent digits", pos)
                End If

                Dim expText As String = _source.Substring(expStart, _pos - expStart)
                Dim magnitude As Integer = 0
                If Not Integer.TryParse(expText, NumberStyles.None, CultureInfo.InvariantCulture, magnitude) Then
                    magnitude = Integer.MaxValue
                End If
                exponent = If(negative, -magnitude, magnitude)
            End If

            Dim text As String = _source.Substring(startPos, _pos - startPos)

            If Not hasDot AndAlso Not hasExp Then
                Dim value As ULong = 0
                If Not ULong.TryParse(whole.ToString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, value) Then
                    Throw New ParseException("integer literal out of range: " & text, pos)
                End If
                Return New Token(TokenType.IntegerLiteral, text, pos, integerValue:=ToSigned(value))
            End If

            Dim mantissa As Double = 0.0
            For Each ch As Char In whole.ToString()
                mantissa = mantissa * 16.0 + CDbl(HexValue(ch))
            Next

            Dim scale As Double = 1.0
            For Each ch As Char In fraction.ToString()
                scale /= 16.0
                mantissa += CDbl(HexValue(ch)) * scale
            Next

            Dim number As Double = mantissa * Math.Pow(2.0, CDbl(exponent))
            Return New Token(TokenType.FloatLiteral, text, pos, numberValue:=number)
        End Function

        Private Function ScanDecimalNumber(startPos As Integer, startLine As Integer, startCol As Integer) As Token
            Dim pos As SourcePosition = New SourcePosition(startLine, startCol, _sourceName)

            Dim whole As New StringBuilder()
            While IsDigit(Cur)
                whole.Append(Cur)
                Advance()
            End While

            Dim fraction As New StringBuilder()
            Dim hasDot As Boolean = False
            If Cur = "."c AndAlso Peek <> "."c Then
                hasDot = True
                Advance()
                While IsDigit(Cur)
                    fraction.Append(Cur)
                    Advance()
                End While
            End If

            If whole.Length + fraction.Length = 0 Then
                Throw New ParseException("malformed numeral", pos)
            End If

            Dim hasExp As Boolean = False
            If Cur = "e"c OrElse Cur = "E"c Then
                hasExp = True
                Advance()
                If Cur = "+"c OrElse Cur = "-"c Then Advance()

                Dim expStart As Integer = _pos
                While IsDigit(Cur)
                    Advance()
                End While
                If _pos = expStart Then
                    Throw New ParseException("numeral has no exponent digits", pos)
                End If
            End If

            Dim text As String = _source.Substring(startPos, _pos - startPos)

            If Not hasDot AndAlso Not hasExp Then
                Dim value As ULong = 0
                If Not ULong.TryParse(whole.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, value) Then
                    Throw New ParseException("integer literal out of range: " & text, pos)
                End If
                Return New Token(TokenType.IntegerLiteral, text, pos, integerValue:=ToSigned(value))
            End If

            Dim parseText As String = If(whole.Length = 0, "0" & text, text)
            Dim number As Double = 0.0
            If Not Double.TryParse(parseText, NumberStyles.Float, CultureInfo.InvariantCulture, number) Then
                Throw New ParseException("malformed numeral: " & text, pos)
            End If
            Return New Token(TokenType.FloatLiteral, text, pos, numberValue:=number)
        End Function

        ' ---------------- strings ----------------

        Private Function ScanLongString(level As Integer, startPos As Integer, startLine As Integer, startCol As Integer) As Token
            Dim pos As SourcePosition = New SourcePosition(startLine, startCol, _sourceName)

            For n As Integer = 1 To level + 2
                Advance()
            Next

            ' a newline immediately after the opener is not part of the string
            If Cur = ChrW(10) OrElse Cur = ChrW(13) Then Advance()

            Dim bytes As New List(Of Byte)()
            While _pos < _source.Length AndAlso Not AtClosingBracket(level)
                AppendSourceChar(bytes)
            End While

            If _pos >= _source.Length Then
                Throw New ParseException("unfinished long string", pos)
            End If

            For n As Integer = 1 To level + 2
                Advance()
            Next

            Dim text As String = _source.Substring(startPos, _pos - startPos)
            Return New Token(TokenType.StringLiteral, text, pos, stringValue:=bytes.ToArray())
        End Function

        Private Function ScanShortString(quote As Char, startPos As Integer, startLine As Integer, startCol As Integer) As Token
            Dim pos As SourcePosition = New SourcePosition(startLine, startCol, _sourceName)
            Advance() ' opening quote

            Dim bytes As New List(Of Byte)()
            While _pos < _source.Length
                Dim c As Char = Cur

                If c = quote Then
                    Advance()
                    Dim text As String = _source.Substring(startPos, _pos - startPos)
                    Return New Token(TokenType.StringLiteral, text, pos, stringValue:=bytes.ToArray())
                End If

                If c = ChrW(10) OrElse c = ChrW(13) Then
                    Throw New ParseException("unfinished string near end of line", pos)
                End If

                If c = "\"c Then
                    Advance()
                    ReadEscape(bytes, pos)
                Else
                    AppendSourceChar(bytes)
                End If
            End While

            Throw New ParseException("unfinished string", pos)
        End Function

        ''' <summary>Appends the UTF-8 encoding of one source character (or surrogate pair).</summary>
        Private Sub AppendSourceChar(bytes As List(Of Byte))
            Dim c As Char = Cur
            If Char.IsHighSurrogate(c) AndAlso Char.IsLowSurrogate(Peek) Then
                bytes.AddRange(Encoding.UTF8.GetBytes(New String(New Char() {c, Peek})))
                Advance()
                Advance()
            Else
                bytes.AddRange(Encoding.UTF8.GetBytes(c.ToString()))
                Advance()
            End If
        End Sub

        Private Sub ReadEscape(bytes As List(Of Byte), stringStart As SourcePosition)
            If _pos >= _source.Length Then
                Throw New ParseException("unfinished escape sequence", stringStart)
            End If

            Dim e As Char = Cur
            Advance()

            Select Case e
                Case "a"c : bytes.Add(7)
                Case "b"c : bytes.Add(8)
                Case "f"c : bytes.Add(12)
                Case "n"c : bytes.Add(10)
                Case "r"c : bytes.Add(13)
                Case "t"c : bytes.Add(9)
                Case "v"c : bytes.Add(11)
                Case "\"c : bytes.Add(92)
                Case """"c : bytes.Add(34)
                Case "'"c : bytes.Add(39)
                Case ChrW(10), ChrW(13) : bytes.Add(10)

                Case "z"c
                    While Char.IsWhiteSpace(Cur)
                        Advance()
                    End While

                Case "x"c
                    If Not IsHexDigit(Cur) OrElse Not IsHexDigit(Peek) Then
                        Throw New ParseException("\x escape needs exactly two hexadecimal digits", stringStart)
                    End If
                    Dim value As Integer = HexValue(Cur) * 16 + HexValue(Peek)
                    bytes.Add(CByte(value))
                    Advance()
                    Advance()

                Case "u"c
                    If Cur <> "{"c Then
                        Throw New ParseException("\u escape must be followed by '{'", stringStart)
                    End If
                    Advance()

                    Dim digits As New StringBuilder()
                    While IsHexDigit(Cur) AndAlso digits.Length < 6
                        digits.Append(Cur)
                        Advance()
                    End While
                    If digits.Length = 0 OrElse Cur <> "}"c Then
                        Throw New ParseException("malformed \u{...} escape", stringStart)
                    End If
                    Advance()

                    Dim codePoint As Integer = 0
                    If Not Integer.TryParse(digits.ToString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, codePoint) OrElse
                       codePoint > &H10FFFF OrElse (codePoint >= &HD800 AndAlso codePoint <= &HDFFF) Then
                        Throw New ParseException("invalid unicode code point in \u{...} escape", stringStart)
                    End If
                    bytes.AddRange(Encoding.UTF8.GetBytes(Char.ConvertFromUtf32(codePoint)))

                Case "0"c To "9"c
                    Dim value As Integer = HexValue(e)
                    Dim count As Integer = 1
                    While count < 3 AndAlso IsDigit(Cur)
                        value = value * 10 + HexValue(Cur)
                        Advance()
                        count += 1
                    End While
                    If value > 255 Then
                        Throw New ParseException("decimal escape value out of range", stringStart)
                    End If
                    bytes.Add(CByte(value))

                Case Else
                    Throw New ParseException("invalid escape sequence '\" & e & "'", stringStart)
            End Select
        End Sub

    End Class

End Namespace
