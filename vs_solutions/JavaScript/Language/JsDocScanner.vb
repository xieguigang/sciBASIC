Imports System.Text.RegularExpressions

''' <summary>
''' Documentation block extracted from a JavaScript source file. <see cref="Methods"/>
''' contains the recognized http method tags and <see cref="Access"/> the value of
''' the <c>@access</c> tag, when present.
''' </summary>
Public NotInheritable Class JsDocInfo
    Public Property FunctionName As String
    Public ReadOnly Methods As New List(Of String)
    Public Property Access As String
End Class

''' <summary>
''' Extracts leading <c>/** ... */</c> documentation blocks from JavaScript source
''' without being confused by comments or annotation-like text inside strings.
''' LiteJs discards comments while parsing, so this scan is the source of route
''' metadata; names are later checked against the real top-level AST declarations.
''' </summary>
Public Module JsDocScanner

    Private ReadOnly functionHead As New Regex(
        "^(?:async\s+)?function\s+([A-Za-z_$][A-Za-z0-9_$]*)\s*\(",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)
    Private ReadOnly tagPattern As New Regex(
        "@(get|post|put|delete|access)\b",
        RegexOptions.Compiled Or RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
    Private ReadOnly tagValue As New Regex(
        "^\s+(\S+)",
        RegexOptions.Compiled Or RegexOptions.CultureInvariant)

    Public Function Extract(source As String) As List(Of JsDocInfo)
        Dim result As New List(Of JsDocInfo)
        Dim i = 0
        Dim depth = 0
        Dim lastSignificant As Char = ControlChars.NullChar

        While i < source.Length
            Dim ch = source(i)

            If ch = "'"c OrElse ch = """"c Then
                i = skipQuoted(source, i, ch)
                lastSignificant = ch
                Continue While
            End If

            If ch = "`"c Then
                i = skipTemplate(source, i)
                lastSignificant = "`"c
                Continue While
            End If

            If ch = "/"c AndAlso i + 1 < source.Length Then
                Dim nextCh = source(i + 1)
                If nextCh = "/"c Then
                    i = skipLineComment(source, i + 2)
                    Continue While
                ElseIf nextCh = "*"c Then
                    Dim isDoc = i + 2 < source.Length AndAlso source(i + 2) = "*"c
                    Dim start = i
                    i = skipBlockComment(source, i + 2)
                    If isDoc AndAlso depth = 0 Then
                        Dim doc = parseBlock(source.Substring(start, i - start))
                        Dim headAt = skipTrivia(source, i)
                        Dim m = functionHead.Match(source.Substring(headAt))
                        If m.Success AndAlso hasAnnotatedMethod(doc) Then
                            doc.FunctionName = m.Groups(1).Value
                            result.Add(doc)
                        End If
                    End If
                    Continue While
                ElseIf isRegexStart(lastSignificant) Then
                    i = skipRegex(source, i)
                    lastSignificant = "/"c
                    Continue While
                End If
            End If

            If ch = "{"c Then
                depth += 1
            ElseIf ch = "}"c Then
                depth = System.Math.Max(0, depth - 1)
            End If

            If Not Char.IsWhiteSpace(ch) Then lastSignificant = ch
            i += 1
        End While

        Return result
    End Function

    Private Function parseBlock(comment As String) As JsDocInfo
        Dim info As New JsDocInfo()
        Dim body = comment
        If body.StartsWith("/**", StringComparison.Ordinal) Then body = body.Substring(3)
        If body.EndsWith("*/", StringComparison.Ordinal) Then body = body.Substring(0, body.Length - 2)

        For Each match As Match In tagPattern.Matches(body)
            Dim tag = match.Groups(1).Value.ToLowerInvariant()
            Select Case tag
                Case "get", "post", "put", "delete"
                    Dim method = tag.ToUpperInvariant()
                    If Not info.Methods.Contains(method) Then info.Methods.Add(method)
                Case "access"
                    If info.Access Is Nothing Then
                        Dim tail = body.Substring(match.Index + match.Length)
                        Dim valueMatch = tagValue.Match(tail)
                        If valueMatch.Success Then info.Access = valueMatch.Groups(1).Value
                    End If
            End Select
        Next

        Return info
    End Function

    Private Function hasAnnotatedMethod(info As JsDocInfo) As Boolean
        Return info.Methods.Count > 0
    End Function

    Private Function skipQuoted(source As String, start As Integer, quote As Char) As Integer
        Dim i = start + 1
        While i < source.Length
            Dim ch = source(i)
            If ch = "\"c Then
                i += 2
                Continue While
            End If
            i += 1
            If ch = quote Then Exit While
        End While
        Return i
    End Function

    Private Function skipTemplate(source As String, start As Integer) As Integer
        ' Braces inside ${ ... } belong to the template expression and must not alter
        ' the surrounding top-level brace depth, so the complete literal is skipped.
        Dim i = start + 1
        While i < source.Length
            Dim ch = source(i)
            If ch = "\"c Then
                i += 2
                Continue While
            End If
            i += 1
            If ch = "`"c Then Exit While
        End While
        Return i
    End Function

    Private Function skipLineComment(source As String, start As Integer) As Integer
        Dim i = start
        While i < source.Length AndAlso source(i) <> ControlChars.Lf
            i += 1
        End While
        Return i
    End Function

    Private Function skipBlockComment(source As String, start As Integer) As Integer
        Dim i = start
        While i + 1 < source.Length
            If source(i) = "*"c AndAlso source(i + 1) = "/"c Then Return i + 2
            i += 1
        End While
        Return source.Length
    End Function

    Private Function skipTrivia(source As String, start As Integer) As Integer
        Dim i = start
        While i < source.Length
            If Char.IsWhiteSpace(source(i)) Then
                i += 1
            ElseIf i + 1 < source.Length AndAlso source(i) = "/"c AndAlso source(i + 1) = "/"c Then
                i = skipLineComment(source, i + 2)
            ElseIf i + 1 < source.Length AndAlso source(i) = "/"c AndAlso source(i + 1) = "*"c Then
                i = skipBlockComment(source, i + 2)
            Else
                Exit While
            End If
        End While
        Return i
    End Function

    Private Function isRegexStart(previous As Char) As Boolean
        If previous = ControlChars.NullChar Then Return True
        Return "=(:,![&|?{};+-*%<>~^".IndexOf(previous) >= 0 OrElse previous = ControlChars.Lf
    End Function

    Private Function skipRegex(source As String, start As Integer) As Integer
        Dim i = start + 1
        Dim escaped = False
        Dim inClass = False
        While i < source.Length
            Dim ch = source(i)
            If escaped Then
                escaped = False
            ElseIf ch = "\"c Then
                escaped = True
            ElseIf ch = "["c Then
                inClass = True
            ElseIf ch = "]"c Then
                inClass = False
            ElseIf ch = "/"c AndAlso Not inClass Then
                i += 1
                While i < source.Length AndAlso Char.IsLetter(source(i))
                    i += 1
                End While
                Return i
            ElseIf ch = ControlChars.Lf OrElse ch = ControlChars.Cr Then
                Return i
            End If
            i += 1
        End While
        Return i
    End Function

End Module
