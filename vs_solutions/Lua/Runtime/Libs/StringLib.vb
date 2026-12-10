Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text

Namespace Runtime.Libs

    ''' <summary>Lua 5.4 string library.</summary>
    Public NotInheritable Class StringLib
        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim library As New LuaTable()
            Dim metatable As New LuaTable()
            metatable.RawSet(LuaValue.FromString("__index"), LuaValue.FromTable(library))
            library.Metatable = metatable

            ' every string value shares this metatable, so `s:upper()` resolves to string.upper
            state.StringMetatable = metatable

            LibHelpers.AddFunction(library, "len",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LibHelpers.IntegerValue(RuntimeHelpers.StringAt(args, 1).Length)
                End Function)

            LibHelpers.AddFunction(library, "byte",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim start = NormalizeIndex(OptionalInteger(host, args, 2, 1), text.Length, 1)
                    Dim finish = NormalizeIndex(OptionalInteger(host, args, 3, text.Length), text.Length, text.Length)
                    If start > finish Then Return Array.Empty(Of LuaValue)()
                    Dim result(finish - start) As LuaValue
                    For i = start To finish
                        result(i - start) = LuaValue.FromInteger(CLng(text.ByteAt(i)))
                    Next
                    Return result
                End Function)

            LibHelpers.AddFunction(library, "char",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim bytes As New List(Of Byte)()
                    For i = 0 To args.Length - 1
                        If Not args(i).IsNumber Then Throw RuntimeHelpers.ArgumentError(i + 1, "integer expected")
                        Dim code = args(i).AsInteger
                        If code < 0 OrElse code > 255 Then Throw RuntimeHelpers.ArgumentError(i + 1, "value out of range")
                        bytes.Add(CByte(code))
                    Next
                    Return LuaValue.FromString(LuaString.FromBytes(bytes.ToArray()))
                End Function)

            LibHelpers.AddFunction(library, "sub",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim start = NormalizeIndex(OptionalInteger(host, args, 2, 1), text.Length, 1)
                    Dim finish = NormalizeIndex(OptionalInteger(host, args, 3, text.Length), text.Length, text.Length)
                    If start < 1 Then start = 1
                    If finish > text.Length Then finish = text.Length
                    If start > finish Then Return LuaValue.FromString("")
                    Return LuaValue.FromString(LuaString.FromBytes(text.SubBytes(start, finish - start + 1)))
                End Function)

            LibHelpers.AddFunction(library, "lower",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromString(RuntimeHelpers.StringAt(args, 1).Text.ToLowerInvariant())
                End Function)

            LibHelpers.AddFunction(library, "upper",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromString(RuntimeHelpers.StringAt(args, 1).Text.ToUpperInvariant())
                End Function)

            LibHelpers.AddFunction(library, "rep",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim count = RuntimeHelpers.IntegerAt(args, 2, "integer expected")
                    If count <= 0 Then Return LuaValue.FromString("")
                    If count > 1000000 Then Throw LuaError.FromMessage("resulting string too large")
                    Dim separator = RuntimeHelpers.OptionalString(args, 3, "")
                    Dim builder As New StringBuilder()
                    For i = 1 To count
                        If i > 1 Then builder.Append(separator)
                        builder.Append(text.Text)
                    Next
                    Return LuaValue.FromString(builder.ToString())
                End Function)

            LibHelpers.AddFunction(library, "reverse",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim bytes = CType(text.Data.Clone(), Byte())
                    Array.Reverse(bytes)
                    Return LuaValue.FromString(LuaString.FromBytes(bytes))
                End Function)

            LibHelpers.AddFunction(library, "format",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromString(StringFormat.Format(host, RuntimeHelpers.StringAt(args, 1).Text,
                                                                   RuntimeHelpers.SelectArguments(args, 2)))
                End Function)

            LibHelpers.AddFunction(library, "find",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim pattern = RuntimeHelpers.StringAt(args, 2)
                    Dim init = NormalizeIndex(OptionalInteger(host, args, 3, 1), text.Length + 1, 1)
                    If init < 1 Then init = 1
                    Dim plain = RuntimeHelpers.Truthy(RuntimeHelpers.Argument(host, args, 4))
                    Dim found = StringPattern.Find(text.Data, pattern.Data, init, plain)
                    If found Is Nothing Then Return LibHelpers.Values(LuaValue.Nil)
                    Dim result As New List(Of LuaValue) From {
                        LuaValue.FromInteger(CLng(found.StartIndex + 1)),
                        LuaValue.FromInteger(CLng(found.EndIndex))
                    }
                    For Each capture In found.Captures
                        result.Add(LuaValue.FromString(capture))
                    Next
                    Return result.ToArray()
                End Function)

            LibHelpers.AddFunction(library, "match",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim pattern = RuntimeHelpers.StringAt(args, 2)
                    Dim init = NormalizeIndex(OptionalInteger(host, args, 3, 1), text.Length + 1, 1)
                    If init < 1 Then init = 1
                    Dim found = StringPattern.Find(text.Data, pattern.Data, init)
                    If found Is Nothing Then Return LibHelpers.Values(LuaValue.Nil)
                    If found.Captures.Count > 0 Then
                        Dim captures(found.Captures.Count - 1) As LuaValue
                        For i = 0 To found.Captures.Count - 1
                            captures(i) = LuaValue.FromString(found.Captures(i))
                        Next
                        Return captures
                    End If
                    Return LibHelpers.Values(LuaValue.FromString(LuaString.FromBytes(text.SubBytes(found.StartIndex + 1, found.EndIndex - found.StartIndex))))
                End Function)

            LibHelpers.AddFunction(library, "gmatch",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim pattern = RuntimeHelpers.StringAt(args, 2)
                    Dim matches = StringPattern.GMatch(text.Data, pattern.Data)
                    Dim index = 0
                    Return LibHelpers.Native("gmatch_iter",
                        Function(inner As LuaState, innerArgs As LuaValue()) As LuaValue()
                            If index >= matches.Count Then Return LibHelpers.Values(LuaValue.Nil)
                            Dim found = matches(index)
                            index += 1
                            If found.Captures.Count > 0 Then
                                Dim captures(found.Captures.Count - 1) As LuaValue
                                For i = 0 To found.Captures.Count - 1
                                    captures(i) = LuaValue.FromString(found.Captures(i))
                                Next
                                Return captures
                            End If
                            Return LibHelpers.Values(LuaValue.FromString(LuaString.FromBytes(text.SubBytes(found.StartIndex + 1, found.EndIndex - found.StartIndex))))
                        End Function)
                End Function)

            LibHelpers.AddFunction(library, "gsub",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim text = RuntimeHelpers.StringAt(args, 1)
                    Dim pattern = RuntimeHelpers.StringAt(args, 2)
                    Dim replacement = RuntimeHelpers.Argument(host, args, 3)
                    Dim limitValue = RuntimeHelpers.Argument(host, args, 4)
                    Dim limit = If(limitValue.IsNil, -1, CInt(RuntimeHelpers.IntegerAt(args, 4, "integer expected")))
                    Dim replaced = StringPattern.Replace(text.Data, pattern.Data, limit,
                        Function(found As StringPattern.Match) As String
                            Return ApplyReplacement(host, replacement, text, found)
                        End Function)
                    Return LibHelpers.Values(LuaValue.FromString(replaced))
                End Function)

            LibHelpers.AddFunction(library, "pack",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromString(StringPack.Pack(host, RuntimeHelpers.StringAt(args, 1).Text,
                                                               RuntimeHelpers.SelectArguments(args, 2)))
                End Function)

            LibHelpers.AddFunction(library, "packsize",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim bytes = StringPack.Pack(host, RuntimeHelpers.StringAt(args, 1).Text,
                                                RuntimeHelpers.SelectArguments(args, 2))
                    Return LibHelpers.IntegerValue(bytes.Length)
                End Function)

            LibHelpers.AddFunction(library, "unpack",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim formatText = RuntimeHelpers.StringAt(args, 1).Text
                    Dim data = RuntimeHelpers.StringAt(args, 2).Data
                    Dim start = CInt(OptionalInteger(host, args, 3, 1))
                    Return StringPack.Unpack(host, formatText, data, start)
                End Function)

            LibHelpers.AddFunction(library, "dump",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromString("")
                End Function)

            state.Globals.RawSet(LuaValue.FromString("string"), LuaValue.FromTable(library))
        End Sub

        Private Shared Function OptionalInteger(state As LuaState, args As LuaValue(), index As Integer,
                                                defaultValue As Long) As Long
            Dim value = RuntimeHelpers.Argument(state, args, index)
            If value.IsNil Then Return defaultValue
            If Not value.IsNumber Then Throw RuntimeHelpers.ArgumentError(index, "integer expected")
            Return value.AsInteger
        End Function

        Private Shared Function NormalizeIndex(index As Long, length As Integer, defaultValue As Integer) As Integer
            If index = 0 Then Return defaultValue
            If index < 0 Then Return length + CInt(index) + 1
            Return CInt(index)
        End Function

        Private Shared Function ApplyReplacement(state As LuaState, replacement As LuaValue,
                                                 source As LuaString, found As StringPattern.Match) As String
            Dim full = LuaValue.FromString(LuaString.FromBytes(source.SubBytes(found.StartIndex + 1, found.EndIndex - found.StartIndex)))
            If replacement.Kind = LuaValueKind.FunctionValue Then
                Dim callArgs As LuaValue()
                If found.Captures.Count > 0 Then
                    callArgs = New LuaValue(found.Captures.Count - 1) {}
                    For i = 0 To found.Captures.Count - 1
                        callArgs(i) = LuaValue.FromString(found.Captures(i))
                    Next
                Else
                    callArgs = New LuaValue() {full}
                End If
                Dim result = Metamethods.First(Evaluator.InvokeCallable(state, replacement, callArgs))
                If result.IsNil OrElse (result.Kind = LuaValueKind.Bool AndAlso Not result.AsBoolean) Then Return full.AsString.Text
                Return RuntimeHelpers.ToDisplayString(state, result)
            End If

            If replacement.Kind = LuaValueKind.TableValue Then
                Dim key = full
                If found.Captures.Count > 0 Then key = LuaValue.FromString(found.Captures(0))
                Dim result = Metamethods.GetField(state, replacement, key)
                If result.IsNil OrElse (result.Kind = LuaValueKind.Bool AndAlso Not result.AsBoolean) Then Return full.AsString.Text
                Return RuntimeHelpers.ToDisplayString(state, result)
            End If

            Dim template = RuntimeHelpers.ToDisplayString(state, replacement)
            Dim output As New StringBuilder()
            Dim cursor = 0
            While cursor < template.Length
                If template(cursor) <> "%"c OrElse cursor + 1 >= template.Length Then
                    output.Append(template(cursor))
                    cursor += 1
                    Continue While
                End If
                Dim nextChar = template(cursor + 1)
                If nextChar = "%"c Then
                    output.Append("%"c)
                ElseIf nextChar >= "0"c AndAlso nextChar <= "9"c Then
                    Dim index = AscW(nextChar) - AscW("0"c)
                    If index = 0 Then
                        output.Append(full.AsString.Text)
                    ElseIf index <= found.Captures.Count Then
                        output.Append(found.Captures(index - 1).Text)
                    Else
                        Throw LuaError.FromMessage("invalid capture index %" & index.ToString(CultureInfo.InvariantCulture))
                    End If
                Else
                    output.Append("%"c).Append(nextChar)
                End If
                cursor += 2
            End While
            Return output.ToString()
        End Function
    End Class

End Namespace
