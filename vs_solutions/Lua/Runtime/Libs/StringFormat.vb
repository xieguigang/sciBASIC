Option Strict On

Imports System
Imports System.Globalization
Imports System.Text

Namespace Runtime.Libs

    ''' <summary>Implementation of Lua string.format using invariant formatting.</summary>
    Public NotInheritable Class StringFormat
        Private Sub New()
        End Sub

        Public Shared Function Format(state As LuaState, formatText As String, arguments As LuaValue()) As String
            Dim output As New StringBuilder()
            Dim position = 0
            Dim argumentIndex = 1
            While position < formatText.Length
                If formatText(position) <> "%"c Then
                    output.Append(formatText(position))
                    position += 1
                    Continue While
                End If
                position += 1
                If position < formatText.Length AndAlso formatText(position) = "%"c Then
                    output.Append("%"c)
                    position += 1
                    Continue While
                End If

                Dim flags As New StringBuilder()
                While position < formatText.Length AndAlso "-+ #0".IndexOf(formatText(position)) >= 0
                    flags.Append(formatText(position))
                    position += 1
                End While
                Dim widthText As New StringBuilder()
                While position < formatText.Length AndAlso Char.IsDigit(formatText(position))
                    widthText.Append(formatText(position))
                    position += 1
                End While
                Dim precision As Integer = -1
                If position < formatText.Length AndAlso formatText(position) = "."c Then
                    position += 1
                    Dim precisionText As New StringBuilder()
                    While position < formatText.Length AndAlso Char.IsDigit(formatText(position))
                        precisionText.Append(formatText(position))
                        position += 1
                    End While
                    precision = If(precisionText.Length = 0, 0, Integer.Parse(precisionText.ToString(), CultureInfo.InvariantCulture))
                End If
                While position < formatText.Length AndAlso "hlLjzt".IndexOf(formatText(position)) >= 0
                    position += 1
                End While
                If position >= formatText.Length Then Throw LuaError.FromMessage("invalid conversion '%'")

                Dim conversion = formatText(position)
                position += 1
                Dim value = RuntimeHelpers.Argument(state, arguments, argumentIndex)
                argumentIndex += 1
                output.Append(FormatValue(state, conversion, flags.ToString(), widthText.ToString(), precision, value))
            End While
            Return output.ToString()
        End Function

        Private Shared Function FormatValue(state As LuaState, conversion As Char, flags As String,
                                            widthText As String, precision As Integer, value As LuaValue) As String
            Dim width = If(widthText.Length = 0, 0, Integer.Parse(widthText, CultureInfo.InvariantCulture))
            Dim leftAlign = flags.IndexOf("-"c) >= 0
            Dim forceSign = flags.IndexOf("+"c) >= 0
            Dim spaceSign = flags.IndexOf(" "c) >= 0
            Dim alternate = flags.IndexOf("#"c) >= 0
            Dim zeroPad = flags.IndexOf("0"c) >= 0 AndAlso Not leftAlign

            Dim text As String
            Select Case conversion
                Case "d"c, "i"c, "u"c
                    If Not value.IsNumber Then Throw RuntimeHelpers.ArgumentError(1, "number expected")
                    Dim number = value.AsInteger
                    If conversion = "u"c Then number = BitConverter.ToInt64(BitConverter.GetBytes(number), 0)
                    text = number.ToString(CultureInfo.InvariantCulture)
                    If forceSign AndAlso number >= 0 Then text = "+" & text
                    If spaceSign AndAlso number >= 0 Then text = " " & text
                Case "o"c, "x"c, "X"c
                    If Not value.IsNumber Then Throw RuntimeHelpers.ArgumentError(1, "number expected")
                    Dim unsigned = BitConverter.ToUInt64(BitConverter.GetBytes(value.AsInteger), 0)
                    Dim formatText = If(conversion = "o"c, "o", If(conversion = "x"c, "x", "X"))
                    text = unsigned.ToString(formatText, CultureInfo.InvariantCulture)
                    If alternate Then
                        If conversion = "o"c AndAlso Not text.StartsWith("0", StringComparison.Ordinal) Then text = "0" & text
                        If conversion = "x"c Then text = "0x" & text
                        If conversion = "X"c Then text = "0X" & text
                    End If
                Case "c"c
                    If Not value.IsNumber Then Throw RuntimeHelpers.ArgumentError(1, "number expected")
                    text = ChrW(CInt(value.AsInteger And 255L)).ToString()
                Case "e"c, "E"c, "f"c, "F"c, "g"c, "G"c
                    If Not value.IsNumber Then Throw RuntimeHelpers.ArgumentError(1, "number expected")
                    Dim number = value.AsDouble
                    Dim formatText As String = If(conversion = "f"c OrElse conversion = "F"c, "F",
                                                 If(conversion = "g"c OrElse conversion = "G"c, "G", "E"))
                    If precision >= 0 Then formatText &= precision.ToString(CultureInfo.InvariantCulture)
                    text = number.ToString(formatText, CultureInfo.InvariantCulture)
                    If forceSign AndAlso number >= 0 Then text = "+" & text
                    If spaceSign AndAlso number >= 0 AndAlso Not forceSign Then text = " " & text
                Case "s"c
                    text = RuntimeHelpers.ToDisplayString(state, value)
                    If precision >= 0 AndAlso text.Length > precision Then text = text.Substring(0, precision)
                Case "q"c
                    text = Quote(value)
                Case Else
                    Throw LuaError.FromMessage("invalid conversion '%" & conversion.ToString() & "'")
            End Select

            If text.Length >= width Then Return text
            Dim padding = width - text.Length
            If leftAlign Then Return text & New String(" "c, padding)
            If zeroPad AndAlso flags.IndexOf("."c) < 0 Then
                Dim sign As String = ""
                If text.StartsWith("-"c) OrElse text.StartsWith("+"c) OrElse text.StartsWith(" "c) Then
                    sign = text(0)
                    text = text.Substring(1)
                End If
                Return sign & New String("0"c, padding) & text
            End If
            Return New String(" "c, padding) & text
        End Function

        Private Shared Function Quote(value As LuaValue) As String
            If Not value.IsString Then Return RuntimeHelpers.ToDisplayString(Nothing, value)
            Dim output As New StringBuilder(""""c)
            For Each b In value.AsString.Data
                Select Case b
                    Case AscW(""""c), AscW("\"c)
                        output.Append("\"c).Append(ChrW(b))
                    Case 10
                        output.Append("\n")
                    Case 13
                        output.Append("\r")
                    Case 9
                        output.Append("\t")
                    Case Else
                        If b < 32 OrElse b >= 127 Then
                            output.Append("\\").Append(b.ToString("D3", CultureInfo.InvariantCulture))
                        Else
                            output.Append(ChrW(b))
                        End If
                End Select
            Next
            output.Append(""""c)
            Return output.ToString()
        End Function
    End Class

End Namespace
