Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Text

Namespace Runtime.Libs

    Public NotInheritable Class Utf8Lib
        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim library As New LuaTable()
            LibHelpers.AddValue(library, "charpattern",
                LuaValue.FromString(LuaString.FromBytes(New Byte() {
                    &H5B, &H0, &H2D, &H7F, &HC2, &H2D, &HFD, &H5D,
                    &H5B, &H80, &H2D, &HBF, &H5D, &H2A
                })))

            LibHelpers.AddFunction(library, "char",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim builder As New StringBuilder()
                    For Each value In args
                        If Not value.IsNumber Then Throw LuaError.FromMessage("bad argument to 'utf8.char' (integer expected)")
                        Dim code = value.AsInteger
                        If code < 0 OrElse code > &H10FFFF OrElse (code >= &HD800 AndAlso code <= &HDFFF) Then
                            Throw LuaError.FromMessage("value out of range")
                        End If
                        builder.Append(Char.ConvertFromUtf32(CInt(code)))
                    Next
                    Return LuaValue.FromString(builder.ToString())
                End Function)

            LibHelpers.AddFunction(library, "codes",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim start = IndexOf(text, OptionalIntegerAt(host, args, 2), 1, text.Length + 1)
                    Dim finish = IndexOf(text, OptionalIntegerAt(host, args, 3), text.Length, text.Length)
                    Dim position = start
                    Return LibHelpers.Native("utf8.codes_iter",
                        Function(inner As LuaState, innerArgs As LuaValue()) As LuaValue()
                            If position > finish Then Return LibHelpers.Values(LuaValue.Nil)
                            Dim code As Integer
                            Dim nextPosition = Decode(text.Data, position - 1, code)
                            If nextPosition <= position - 1 Then Throw LuaError.FromMessage("invalid UTF-8 code")
                            Dim resultPosition = position
                            position = nextPosition + 1
                            Return LibHelpers.Values(LuaValue.FromInteger(CLng(resultPosition)), LuaValue.FromInteger(CLng(code)))
                        End Function)
                End Function)

            LibHelpers.AddFunction(library, "codepoint",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim start = IndexOf(text, OptionalIntegerAt(host, args, 2), 1, text.Length + 1)
                    Dim finish = IndexOf(text, OptionalIntegerAt(host, args, 3), text.Length, text.Length)
                    Dim result As New List(Of LuaValue)()
                    Dim position = start - 1
                    While position < finish
                        Dim code As Integer
                        Dim nextPosition = Decode(text.Data, position, code)
                        If nextPosition <= position Then Throw LuaError.FromMessage("invalid UTF-8 code")
                        result.Add(LuaValue.FromInteger(CLng(code)))
                        position = nextPosition
                    End While
                    Return result.ToArray()
                End Function)

            LibHelpers.AddFunction(library, "len",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim start = IndexOf(text, OptionalIntegerAt(host, args, 2), 1, text.Length + 1)
                    Dim finish = IndexOf(text, OptionalIntegerAt(host, args, 3), text.Length, text.Length)
                    Dim count As Long = 0
                    Dim position = start - 1
                    While position < finish
                        Dim code As Integer
                        Dim nextPosition = Decode(text.Data, position, code)
                        If nextPosition <= position Then Throw LuaError.FromMessage("invalid UTF-8 code")
                        count += 1
                        position = nextPosition
                    End While
                    Return LuaValue.FromInteger(count)
                End Function)

            LibHelpers.AddFunction(library, "offset",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    If RuntimeHelpers.Argument(host, args, 2).IsNil Then Throw RuntimeHelpers.ArgumentError(2, "integer expected")
                    Dim characterIndex = OptionalIntegerAt(host, args, 2)
                    Dim start = IndexOf(text, OptionalIntegerAt(host, args, 3), 1, text.Length + 1)
                    If characterIndex = 0 Then Return LuaValue.FromInteger(CLng(start - 1))
                    Dim position = start - 1
                    If characterIndex > 0 Then
                        For i = 1 To characterIndex
                            Dim code As Integer
                            Dim nextPosition = Decode(text.Data, position, code)
                            If nextPosition <= position Then Throw LuaError.FromMessage("invalid UTF-8 code")
                            position = nextPosition
                        Next
                        Return LuaValue.FromInteger(CLng(position + 1))
                    End If
                    If start = 1 Then Return LuaValue.FromInteger(0L)
                    Dim previous = start - 1
                    While previous > 0
                        Dim stepStart = PreviousCharacterStart(text.Data, previous)
                        If characterIndex = -1 Then Return LuaValue.FromInteger(CLng(stepStart + 1))
                        characterIndex += 1
                        previous = stepStart
                    End While
                    Return LuaValue.FromInteger(1L)
                End Function)

            state.Globals.RawSet(LuaValue.FromString("utf8"), LuaValue.FromTable(library))
        End Sub

        Private Shared Function OptionalIntegerAt(state As LuaState, args As LuaValue(), index As Integer,
                                                  Optional defaultValue As Long = 0) As Long
            Dim value = RuntimeHelpers.Argument(state, args, index)
            If value.IsNil Then Return defaultValue
            If Not value.IsNumber Then Throw RuntimeHelpers.ArgumentError(index, "integer expected")
            Return value.AsInteger
        End Function

        Private Shared Function IndexOf(text As LuaString, value As Long, defaultValue As Integer, lengthLimit As Integer) As Integer
            If value = 0 Then Return defaultValue
            If value < 0 Then Return Math.Max(1, text.Length + CInt(value) + 2)
            Return Math.Min(lengthLimit, CInt(value))
        End Function

        Private Shared Function Decode(data As Byte(), position As Integer, ByRef code As Integer) As Integer
            If position >= data.Length Then Return position
            Dim first = data(position)
            Dim length As Integer
            If first < &H80 Then
                code = first
                Return position + 1
            ElseIf first >= &HC2 AndAlso first <= &HDF Then
                length = 2
                code = first And &H1F
            ElseIf first >= &HE0 AndAlso first <= &HEF Then
                length = 3
                code = first And &HF
            ElseIf first >= &HF0 AndAlso first <= &HF4 Then
                length = 4
                code = first And &H7
            Else
                Return position
            End If
            If position + length > data.Length Then Return position
            For i = 1 To length - 1
                Dim continuation = data(position + i)
                If continuation < &H80 OrElse continuation > &HBF Then Return position
                code = (code << 6) Or (continuation And &H3F)
            Next
            If code > &H10FFFF OrElse (code >= &HD800 AndAlso code <= &HDFFF) Then Return position
            Return position + length
        End Function

        Private Shared Function PreviousCharacterStart(data As Byte(), position As Integer) As Integer
            Dim i = position - 1
            While i > 0 AndAlso data(i) >= &H80 AndAlso data(i) <= &HBF
                i -= 1
            End While
            Return Math.Max(0, i)
        End Function
    End Class

End Namespace
