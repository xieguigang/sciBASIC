Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text

Namespace Runtime.Libs

    ''' <summary>Binary pack/unpack compatible with the common Lua 5.4 format codes.</summary>
    Public NotInheritable Class StringPack
        Private Sub New()
        End Sub

        Public Shared Function Pack(state As LuaState, formatText As String, arguments As LuaValue()) As LuaString
            Dim output As New List(Of Byte)()
            Dim little = True
            Dim argumentIndex = 1
            Dim repeatCount = 1
            Dim i = 0
            While i < formatText.Length
                Dim c = formatText(i)
                i += 1
                Select Case c
                    Case "<"c
                        little = True
                        repeatCount = 1
                    Case ">"c
                        little = False
                        repeatCount = 1
                    Case "="c, "!"c
                        little = True
                        If c = "!"c Then ConsumeDigits(formatText, i)
                        repeatCount = 1
                    Case " "c
                        repeatCount = 1
                    Case "0"c To "9"c
                        Dim digits = New String(c, 1) & ConsumeDigits(formatText, i)
                        repeatCount = Integer.Parse(digits, CultureInfo.InvariantCulture)
                        If repeatCount <= 0 Then Throw LuaError.FromMessage("invalid repeat count")
                    Case "x"c
                        output.Add(0)
                        repeatCount = 1
                    Case "X"c
                        repeatCount = 1
                    Case "b"c, "B"c, "h"c, "H"c, "l"c, "L"c, "j"c, "J"c, "T"c, "n"c, "i"c, "I"c
                        Dim size = IntegerSize(c, formatText, i)
                        For repeatIndex = 1 To repeatCount
                            Dim value = RuntimeHelpers.Argument(state, arguments, argumentIndex)
                            argumentIndex += 1
                            If Not value.IsNumber Then Throw LuaError.FromMessage("number expected in pack")
                            Dim unsigned As ULong
                            If IsSigned(c) Then
                                unsigned = BitConverter.ToUInt64(BitConverter.GetBytes(value.AsInteger), 0)
                            Else
                                unsigned = BitConverter.ToUInt64(BitConverter.GetBytes(value.AsInteger), 0)
                            End If
                            WriteInteger(output, unsigned, size, little)
                        Next
                        repeatCount = 1
                    Case "f"c
                        For repeatIndex = 1 To repeatCount
                            Dim value = RuntimeHelpers.Argument(state, arguments, argumentIndex)
                            argumentIndex += 1
                            If Not value.IsNumber Then Throw LuaError.FromMessage("number expected in pack")
                            WriteFloat(output, CSng(value.AsDouble), little)
                        Next
                        repeatCount = 1
                    Case "d"c
                        For repeatIndex = 1 To repeatCount
                            Dim value = RuntimeHelpers.Argument(state, arguments, argumentIndex)
                            argumentIndex += 1
                            If Not value.IsNumber Then Throw LuaError.FromMessage("number expected in pack")
                            WriteDouble(output, value.AsDouble, little)
                        Next
                        repeatCount = 1
                    Case "c"c
                        Dim size = Integer.Parse(ConsumeDigits(formatText, i), CultureInfo.InvariantCulture)
                        For repeatIndex = 1 To repeatCount
                            Dim value = RuntimeHelpers.Argument(state, arguments, argumentIndex)
                            argumentIndex += 1
                            Dim bytes = If(value.IsString, value.AsString.Data, Encoding.UTF8.GetBytes(RuntimeHelpers.ToDisplayString(state, value)))
                            For j = 0 To size - 1
                                output.Add(If(j < bytes.Length, bytes(j), CByte(0)))
                            Next
                        Next
                        repeatCount = 1
                    Case "s"c
                        Dim sizeText = ConsumeDigits(formatText, i)
                        Dim size = If(sizeText.Length = 0, 8, Integer.Parse(sizeText, CultureInfo.InvariantCulture))
                        For repeatIndex = 1 To repeatCount
                            Dim value = RuntimeHelpers.Argument(state, arguments, argumentIndex)
                            argumentIndex += 1
                            Dim bytes = If(value.IsString, value.AsString.Data, Encoding.UTF8.GetBytes(RuntimeHelpers.ToDisplayString(state, value)))
                            WriteInteger(output, CULng(bytes.Length), size, little)
                            output.AddRange(bytes)
                        Next
                        repeatCount = 1
                    Case "z"c
                        For repeatIndex = 1 To repeatCount
                            Dim value = RuntimeHelpers.Argument(state, arguments, argumentIndex)
                            argumentIndex += 1
                            Dim bytes = If(value.IsString, value.AsString.Data, Encoding.UTF8.GetBytes(RuntimeHelpers.ToDisplayString(state, value)))
                            output.AddRange(bytes)
                            output.Add(0)
                        Next
                        repeatCount = 1
                    Case Else
                        Throw LuaError.FromMessage("invalid format option '%" & c.ToString() & "'")
                End Select
            End While
            Return LuaString.FromBytes(output.ToArray())
        End Function

        Public Shared Function Unpack(state As LuaState, formatText As String, data As Byte(), startIndex As Integer) As LuaValue()
            Dim result As New List(Of LuaValue)()
            Dim little = True
            Dim position = Math.Max(0, startIndex - 1)
            Dim repeatCount = 1
            Dim i = 0
            While i < formatText.Length
                Dim c = formatText(i)
                i += 1
                Select Case c
                    Case "<"c
                        little = True
                        repeatCount = 1
                    Case ">"c
                        little = False
                        repeatCount = 1
                    Case "="c, "!"c
                        little = True
                        If c = "!"c Then ConsumeDigits(formatText, i)
                        repeatCount = 1
                    Case " "c
                        repeatCount = 1
                    Case "0"c To "9"c
                        Dim digits = New String(c, 1) & ConsumeDigits(formatText, i)
                        repeatCount = Integer.Parse(digits, CultureInfo.InvariantCulture)
                    Case "x"c
                        position += 1
                        repeatCount = 1
                    Case "X"c
                        repeatCount = 1
                    Case "b"c, "B"c, "h"c, "H"c, "l"c, "L"c, "j"c, "J"c, "T"c, "n"c, "i"c, "I"c
                        Dim size = IntegerSize(c, formatText, i)
                        For repeatIndex = 1 To repeatCount
                            Dim unsigned = ReadInteger(data, position, size, little)
                            position += size
                            result.Add(If(IsSigned(c), LuaValue.FromInteger(CLng(BitConverter.ToInt64(BitConverter.GetBytes(unsigned), 0))),
                                          LuaValue.FromInteger(BitConverter.ToInt64(BitConverter.GetBytes(SignExtend(unsigned, size)), 0))))
                        Next
                        repeatCount = 1
                    Case "f"c
                        For repeatIndex = 1 To repeatCount
                            result.Add(LuaValue.FromNumber(CDbl(ReadFloat(data, position, little))))
                            position += 4
                        Next
                        repeatCount = 1
                    Case "d"c
                        For repeatIndex = 1 To repeatCount
                            result.Add(LuaValue.FromNumber(ReadDouble(data, position, little)))
                            position += 8
                        Next
                        repeatCount = 1
                    Case "c"c
                        Dim size = Integer.Parse(ConsumeDigits(formatText, i), CultureInfo.InvariantCulture)
                        For repeatIndex = 1 To repeatCount
                            Dim length = Math.Min(size, Math.Max(0, data.Length - position))
                            result.Add(LuaValue.FromString(LuaString.FromBytes(data).SubBytes(position + 1, length)))
                            position += size
                        Next
                        repeatCount = 1
                    Case "s"c
                        Dim sizeText = ConsumeDigits(formatText, i)
                        Dim size = If(sizeText.Length = 0, 8, Integer.Parse(sizeText, CultureInfo.InvariantCulture))
                        For repeatIndex = 1 To repeatCount
                            Dim length = CInt(ReadInteger(data, position, size, little))
                            position += size
                            Dim safeLength = Math.Min(length, Math.Max(0, data.Length - position))
                            result.Add(LuaValue.FromString(LuaString.FromBytes(data).SubBytes(position + 1, safeLength)))
                            position += safeLength
                        Next
                        repeatCount = 1
                    Case "z"c
                        For repeatIndex = 1 To repeatCount
                            Dim length = 0
                            While position + length < data.Length AndAlso data(position + length) <> 0
                                length += 1
                            End While
                            result.Add(LuaValue.FromString(LuaString.FromBytes(data).SubBytes(position + 1, length)))
                            position += length + 1
                        Next
                        repeatCount = 1
                    Case Else
                        Throw LuaError.FromMessage("invalid format option '%" & c.ToString() & "'")
                End Select
            End While
            result.Add(LuaValue.FromInteger(CLng(position + 1)))
            Return result.ToArray()
        End Function

        Private Shared Function ConsumeDigits(text As String, ByRef position As Integer) As String
            Dim start = position
            While position < text.Length AndAlso Char.IsDigit(text(position))
                position += 1
            End While
            Return text.Substring(start, position - start)
        End Function

        Private Shared Function IntegerSize(c As Char, formatText As String, ByRef position As Integer) As Integer
            Select Case c
                Case "b"c, "B"c : Return 1
                Case "h"c, "H"c : Return 2
                Case "l"c, "L"c : Return 4
                Case "j"c, "J"c, "T"c, "n"c : Return 8
                Case "i"c, "I"c
                    Dim digits = ConsumeDigits(formatText, position)
                    Return If(digits.Length = 0, 4, Integer.Parse(digits, CultureInfo.InvariantCulture))
                Case Else : Return 4
            End Select
        End Function

        Private Shared Function IsSigned(c As Char) As Boolean
            Return c = "b"c OrElse c = "h"c OrElse c = "l"c OrElse c = "j"c OrElse c = "i"c OrElse c = "n"c
        End Function

        Private Shared Sub WriteInteger(output As List(Of Byte), value As ULong, size As Integer, little As Boolean)
            Dim bytes(size - 1) As Byte
            For i = 0 To size - 1
                bytes(i) = CByte((value >> (i * 8)) And 255UL)
            Next
            If Not little Then Array.Reverse(bytes)
            output.AddRange(bytes)
        End Sub

        Private Shared Function ReadInteger(data As Byte(), ByRef position As Integer, size As Integer, little As Boolean) As ULong
            If position + size > data.Length Then Throw LuaError.FromMessage("data string too short")
            Dim value As ULong = 0
            For i = 0 To size - 1
                Dim sourceIndex = If(little, position + i, position + size - 1 - i)
                value = value Or (CULng(data(sourceIndex)) << (i * 8))
            Next
            Return value
        End Function

        Private Shared Function SignExtend(value As ULong, size As Integer) As ULong
            If size >= 8 Then Return value
            Dim signBit As ULong = 1UL << (size * 8 - 1)
            If (value And signBit) <> 0 Then value = value Or (ULong.MaxValue << (size * 8))
            Return value
        End Function

        Private Shared Sub WriteFloat(output As List(Of Byte), value As Single, little As Boolean)
            Dim bytes = BitConverter.GetBytes(value)
            If Not little Then Array.Reverse(bytes)
            output.AddRange(bytes)
        End Sub

        Private Shared Sub WriteDouble(output As List(Of Byte), value As Double, little As Boolean)
            Dim bytes = BitConverter.GetBytes(value)
            If Not little Then Array.Reverse(bytes)
            output.AddRange(bytes)
        End Sub

        Private Shared Function ReadFloat(data As Byte(), position As Integer, little As Boolean) As Single
            Dim bytes(3) As Byte
            Array.Copy(data, position, bytes, 0, 4)
            If Not little Then Array.Reverse(bytes)
            Return BitConverter.ToSingle(bytes, 0)
        End Function

        Private Shared Function ReadDouble(data As Byte(), position As Integer, little As Boolean) As Double
            Dim bytes(7) As Byte
            Array.Copy(data, position, bytes, 0, 8)
            If Not little Then Array.Reverse(bytes)
            Return BitConverter.ToDouble(bytes, 0)
        End Function
    End Class

End Namespace
