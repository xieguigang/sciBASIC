Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports Lua.Language

Namespace Runtime.Libs

    ''' <summary>Lua 5.4 base library.</summary>
    Public NotInheritable Class BaseLib
        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim globals = state.Globals

            LibHelpers.AddFunction(globals, "print",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim parts As New List(Of String)()
                    For Each value In args
                        parts.Add(RuntimeHelpers.ToDisplayString(host, value))
                    Next
                    host.IO.Output.WriteLine(String.Join(vbTab, parts.ToArray()))
                    Return Array.Empty(Of LuaValue)()
                End Function)

            LibHelpers.AddFunction(globals, "type",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromString(RuntimeHelpers.TypeName(RuntimeHelpers.Argument(host, args, 1)))
                End Function)

            LibHelpers.AddFunction(globals, "tostring",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromString(RuntimeHelpers.ToDisplayString(host, RuntimeHelpers.Argument(host, args, 1)))
                End Function)

            LibHelpers.AddFunction(globals, "tonumber",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    Dim baseValue = RuntimeHelpers.Argument(host, args, 2)
                    If baseValue.IsNil Then Return RuntimeHelpers.ToNumber(value)
                    If Not baseValue.IsInteger Then Throw LuaError.FromMessage("base must be an integer")
                    Return RuntimeHelpers.ToNumber(value, CInt(baseValue.AsInteger))
                End Function)

            LibHelpers.AddFunction(globals, "assert",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim condition = RuntimeHelpers.Argument(host, args, 1)
                    If Not RuntimeHelpers.Truthy(condition) Then
                        Dim message = RuntimeHelpers.Argument(host, args, 2)
                        If message.IsNil Then message = LuaValue.FromString("assertion failed!")
                        Throw New LuaError(message, message.ToString())
                    End If
                    Return RuntimeHelpers.SelectArguments(args, 1)
                End Function)

            LibHelpers.AddFunction(globals, "error",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    Dim level = RuntimeHelpers.Argument(host, args, 2)
                    If value.IsString AndAlso level.IsInteger AndAlso level.AsInteger > 1 Then
                        value = LuaValue.FromString(BuildLevelMessage(host, level.AsInteger, value.AsString.Text))
                    End If
                    Throw New LuaError(value, value.ToString())
                End Function)

            LibHelpers.AddFunction(globals, "pcall",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return ProtectedCall(host, args, Nothing)
                End Function)

            LibHelpers.AddFunction(globals, "xpcall",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim handler = RuntimeHelpers.Argument(host, args, 2)
                    Return ProtectedCall(host, args, handler)
                End Function)

            LibHelpers.AddFunction(globals, "select",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim first = RuntimeHelpers.Argument(host, args, 1)
                    If first.IsString AndAlso first.AsString.Text = "#" Then Return LibHelpers.Values(LuaValue.FromInteger(CLng(args.Length - 1)))
                    If Not first.IsNumber Then Throw LuaError.FromMessage("bad argument #1 to 'select' (number expected)")
                    Dim index = first.AsInteger
                    If index < 0 Then Throw LuaError.FromMessage("bad argument #1 to 'select' (index out of range)")
                    If index = 0 Then index = 1
                    Return RuntimeHelpers.SelectArguments(args, CInt(index + 1))
                End Function)

            LibHelpers.AddFunction(globals, "rawequal",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LibHelpers.BooleanValue(LuaValue.SameValue(RuntimeHelpers.Argument(host, args, 1),
                                                                      RuntimeHelpers.Argument(host, args, 2)))
                End Function)

            LibHelpers.AddFunction(globals, "rawget",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.CheckTable(args, 1)
                    Return table.RawGet(RuntimeHelpers.CheckKey(RuntimeHelpers.Argument(host, args, 2)))
                End Function)

            LibHelpers.AddFunction(globals, "rawset",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.CheckTable(args, 1)
                    Dim key = RuntimeHelpers.CheckKey(RuntimeHelpers.Argument(host, args, 2))
                    table.RawSet(key, RuntimeHelpers.Argument(host, args, 3))
                    Return LuaValue.FromTable(table)
                End Function)

            LibHelpers.AddFunction(globals, "rawlen",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.Kind = LuaValueKind.TableValue Then Return LuaValue.FromInteger(value.AsTable.Length())
                    If value.IsString Then Return LuaValue.FromInteger(CLng(value.AsString.Length))
                    Throw LuaError.FromMessage("bad argument #1 to 'rawlen' (table or string expected)")
                End Function)

            LibHelpers.AddFunction(globals, "next", CreateNext())
            LibHelpers.AddFunction(globals, "pairs",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.Argument(host, args, 1)
                    Dim custom = Metamethods.CallPairs(host, table)
                    If custom IsNot Nothing Then Return custom
                    If table.Kind <> LuaValueKind.TableValue Then Throw LuaError.FromMessage("bad argument #1 to 'pairs' (table expected)")
                    Return LibHelpers.Values(globals.RawGet(LuaValue.FromString("next")), table, LuaValue.Nil)
                End Function)

            LibHelpers.AddFunction(globals, "ipairs",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.Argument(host, args, 1)
                    If table.Kind <> LuaValueKind.TableValue Then Throw LuaError.FromMessage("bad argument #1 to 'ipairs' (table expected)")
                    Dim index As Long = 0
                    Dim iterator = LibHelpers.Native("ipairs_iter",
                        Function(inner As LuaState, innerArgs As LuaValue()) As LuaValue()
                            index += 1
                            Dim item = Metamethods.GetField(inner, table, LuaValue.FromInteger(index))
                            If item.IsNil Then Return Array.Empty(Of LuaValue)()
                            Return LibHelpers.Values(LuaValue.FromInteger(index), item)
                        End Function)
                    Return LibHelpers.Values(iterator, table, LuaValue.FromInteger(0L))
                End Function)

            LibHelpers.AddFunction(globals, "getmetatable",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    Dim metatable = Metamethods.GetMetatable(value)
                    If metatable Is Nothing Then Return LuaValue.Nil
                    Dim protection = metatable.RawGet(LuaValue.FromString("__metatable"))
                    If Not protection.IsNil Then Return protection
                    Return LuaValue.FromTable(metatable)
                End Function)

            LibHelpers.AddFunction(globals, "setmetatable",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.CheckTable(args, 1)
                    Dim metatableValue = RuntimeHelpers.Argument(host, args, 2)
                    If table.Metatable IsNot Nothing AndAlso Not table.Metatable.RawGet(LuaValue.FromString("__metatable")).IsNil Then
                        Throw LuaError.FromMessage("cannot change a protected metatable")
                    End If
                    If metatableValue.IsNil Then
                        table.Metatable = Nothing
                    ElseIf metatableValue.Kind = LuaValueKind.TableValue Then
                        table.Metatable = metatableValue.AsTable
                    Else
                        Throw LuaError.FromMessage("bad argument #2 to 'setmetatable' (nil or table expected)")
                    End If
                    Return LuaValue.FromTable(table)
                End Function)

            LibHelpers.AddFunction(globals, "load", CreateLoad(hostState:=state))
            LibHelpers.AddFunction(globals, "loadfile", CreateLoadFile(state))
            LibHelpers.AddFunction(globals, "dofile",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim path = RuntimeHelpers.OptionalString(args, 1)
                    Dim fullPath = ResolvePath(host, path)
                    Dim chunk = Parser.Parse(File.ReadAllText(fullPath), "@" & path)
                    Return Multi(Evaluator.RunChunk(chunk, host, host.Globals, Array.Empty(Of LuaValue)(), "@" & path))
                End Function)

            LibHelpers.AddFunction(globals, "collectgarbage",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim optionName = RuntimeHelpers.OptionalString(args, 1, "collect")
                    Select Case optionName
                        Case "count"
                            Return LuaValue.FromNumber(GC.GetTotalMemory(False) / 1024.0)
                        Case "collect", "full"
                            GC.Collect()
                            GC.WaitForPendingFinalizers()
                            GC.Collect()
                            Return LuaValue.FromInteger(0L)
                        Case "stop", "restart", "step", "setpause", "setstepmul", "isrunning"
                            Return LuaValue.FromBoolean(optionName = "isrunning")
                        Case Else
                            Throw LuaError.FromMessage("invalid option to 'collectgarbage'")
                    End Select
                End Function)

            LibHelpers.AddFunction(globals, "warn",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    For Each value In args
                        host.IO.ErrorOutput.Write(RuntimeHelpers.ToDisplayString(host, value))
                    Next
                    host.IO.ErrorOutput.WriteLine()
                    Return Array.Empty(Of LuaValue)()
                End Function)
        End Sub

        Private Shared Function Multi(values As LuaValue()) As LuaValue()
            Return If(values, Array.Empty(Of LuaValue)())
        End Function

        Private Shared Function BuildLevelMessage(state As LuaState, level As Long, message As String) As String
            Dim index = state.CallStack.Count - CInt(level)
            If index >= 0 AndAlso index < state.CallStack.Count Then
                Return state.CallStack(index).SourceName & ":" & state.CallStack(index).CurrentLine.ToString(CultureInfo.InvariantCulture) & ": " & message
            End If
            Return message
        End Function

        Private Shared Function ProtectedCall(state As LuaState, args As LuaValue(), handler As LuaValue) As LuaValue()
            Dim func = RuntimeHelpers.Argument(state, args, 1)
            Dim callArgs = RuntimeHelpers.SelectArguments(args, 2)
            Try
                Dim result = Evaluator.InvokeCallable(state, func, callArgs)
                Dim values(callArgs.Length) As LuaValue
                values(0) = LuaValue.FromBoolean(True)
                Array.Copy(result, 0, values, 1, Math.Min(result.Length, callArgs.Length))
                Return values
            Catch ex As Exception
                Dim errorValue As LuaValue = LuaValue.FromString(ex.Message)
                If TypeOf ex Is LuaError Then errorValue = DirectCast(ex, LuaError).Value
                If Not handler.IsNil Then
                    Try
                        Dim handled = Evaluator.InvokeCallable(state, handler, New LuaValue() {errorValue})
                        errorValue = Metamethods.First(handled)
                    Catch handlerError As Exception
                        errorValue = LuaValue.FromString(handlerError.Message)
                    End Try
                End If
                Return LibHelpers.Values(LuaValue.FromBoolean(False), errorValue)
            End Try
        End Function

        Private Shared Function CreateNext() As LuaValue
            Return LibHelpers.Native("next",
                Function(state As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.CheckTable(args, 1)
                    Dim key = RuntimeHelpers.Argument(state, args, 2)
                    Dim pairs = table.Pairs()
                    Dim index As Integer = 0
                    If Not key.IsNil Then
                        Dim found As Boolean = False
                        For i = 0 To pairs.Count - 1
                            If LuaValue.SameValue(pairs(i).Key, key) Then
                                index = i + 1
                                found = True
                                Exit For
                            End If
                        Next
                        If Not found Then Throw LuaError.FromMessage("invalid key to 'next'")
                    End If
                    While index < pairs.Count
                        Dim pair = pairs(index)
                        index += 1
                        If Not table.RawGet(pair.Key).IsNil Then Return LibHelpers.Values(pair.Key, pair.Value)
                    End While
                    Return LibHelpers.Values(LuaValue.Nil)
                End Function)
        End Function

        Private Shared Function CreateLoad(Optional hostState As LuaState = Nothing) As LuaValue
            Return LibHelpers.Native("load",
                Function(state As LuaState, args As LuaValue()) As LuaValue()
                    Dim source As String = Nothing
                    Dim first = RuntimeHelpers.Argument(state, args, 1)
                    If first.IsString Then
                        source = first.AsString.Text
                    ElseIf first.Kind = LuaValueKind.FunctionValue Then
                        Dim builder As New System.Text.StringBuilder()
                        While True
                            Dim part = Metamethods.First(Evaluator.InvokeCallable(state, first, Array.Empty(Of LuaValue)()))
                            If part.IsNil OrElse (part.IsString AndAlso part.AsString.Text.Length = 0) Then Exit While
                            If Not part.IsString Then Throw LuaError.FromMessage("reader function must return a string")
                            builder.Append(part.AsString.Text)
                        End While
                        source = builder.ToString()
                    Else
                        Throw LuaError.FromMessage("bad argument #1 to 'load' (string or function expected)")
                    End If

                    Dim chunkName = RuntimeHelpers.OptionalString(args, 2, If(first.IsString, first.AsString.Text, "=(load)"))
                    Dim environment = state.Globals
                    Dim envValue = RuntimeHelpers.Argument(state, args, 4)
                    If envValue.Kind = LuaValueKind.TableValue Then environment = envValue.AsTable
                    Try
                        Dim chunk = Parser.Parse(source, chunkName)
                        Return LuaValue.FromCallable(New LuaClosure(chunk, environment, chunkName))
                    Catch ex As Exception
                        Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString(ex.Message))
                    End Try
                End Function)
        End Function

        Private Shared Function CreateLoadFile(state As LuaState) As LuaValue
            Return LibHelpers.Native("loadfile",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim path = RuntimeHelpers.OptionalString(args, 1)
                    If String.IsNullOrEmpty(path) Then Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString("no file name"))
                    Dim chunkName = RuntimeHelpers.OptionalString(args, 2, "@" & path)
                    Try
                        Dim chunk = Parser.Parse(File.ReadAllText(ResolvePath(host, path)), chunkName)
                        Return LuaValue.FromCallable(New LuaClosure(chunk, host.Globals, chunkName))
                    Catch ex As Exception
                        Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString(ex.Message))
                    End Try
                End Function)
        End Function

        Private Shared Function ResolvePath(state As LuaState, path As String) As String
            If System.IO.Path.IsPathRooted(path) Then Return path
            Return System.IO.Path.Combine(state.BaseDirectory, path)
        End Function
    End Class

End Namespace
