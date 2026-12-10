Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports Lua.Language

Namespace Runtime.Libs

    Public NotInheritable Class DebugLib
        Private Const HookKey As String = "__lua_debug_hook"

        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim library As New LuaTable()

            LibHelpers.AddFunction(library, "getinfo",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim func = RuntimeHelpers.Argument(host, args, 1)
                    Dim level As Integer = 1
                    If func.IsInteger Then
                        level = CInt(func.AsInteger)
                        func = LuaValue.Nil
                    End If
                    If func.IsNil Then
                        If level <= 0 OrElse level > host.CallStack.Count Then Return LibHelpers.Values(LuaValue.Nil)
                        Dim frame = host.CallStack(host.CallStack.Count - level)
                        Dim info As New LuaTable()
                        info.RawSet(LuaValue.FromString("source"), LuaValue.FromString("@" & frame.SourceName))
                        info.RawSet(LuaValue.FromString("short_src"), LuaValue.FromString(frame.SourceName))
                        info.RawSet(LuaValue.FromString("what"), LuaValue.FromString("Lua"))
                        info.RawSet(LuaValue.FromString("currentline"), LuaValue.FromInteger(frame.CurrentLine))
                        info.RawSet(LuaValue.FromString("name"), LuaValue.FromString(frame.FunctionName))
                        info.RawSet(LuaValue.FromString("namewhat"), LuaValue.FromString("global"))
                        info.RawSet(LuaValue.FromString("linedefined"), LuaValue.FromInteger(0L))
                        info.RawSet(LuaValue.FromString("lastlinedefined"), LuaValue.FromInteger(0L))
                        info.RawSet(LuaValue.FromString("nups"), LuaValue.FromInteger(0L))
                        info.RawSet(LuaValue.FromString("nparams"), LuaValue.FromInteger(0L))
                        info.RawSet(LuaValue.FromString("isvararg"), LuaValue.FromBoolean(True))
                        Return LibHelpers.Values(LuaValue.FromTable(info))
                    End If
                    If func.Kind <> LuaValueKind.FunctionValue Then Return LibHelpers.Values(LuaValue.Nil)
                    Dim closure = TryCast(func.AsCallable, LuaClosure)
                    Dim infoTable As New LuaTable()
                    infoTable.RawSet(LuaValue.FromString("source"), LuaValue.FromString("=[C]"))
                    infoTable.RawSet(LuaValue.FromString("short_src"), LuaValue.FromString("[C]"))
                    infoTable.RawSet(LuaValue.FromString("what"), LuaValue.FromString(If(closure Is Nothing, "C", "Lua")))
                    infoTable.RawSet(LuaValue.FromString("func"), func)
                    infoTable.RawSet(LuaValue.FromString("isvararg"), LuaValue.FromBoolean(closure IsNot Nothing AndAlso closure.IsVararg))
                    infoTable.RawSet(LuaValue.FromString("nparams"), LuaValue.FromInteger(If(closure Is Nothing, 0, closure.Parameters.Count)))
                    infoTable.RawSet(LuaValue.FromString("nups"), LuaValue.FromInteger(If(closure Is Nothing, 0, closure.Captured.Count)))
                    If closure IsNot Nothing Then
                        infoTable.RawSet(LuaValue.FromString("linedefined"), LuaValue.FromInteger(If(closure.Position Is Nothing, 0, closure.Position.Line)))
                        infoTable.RawSet(LuaValue.FromString("lastlinedefined"), LuaValue.FromInteger(0L))
                    End If
                    Return LibHelpers.Values(LuaValue.FromTable(infoTable))
                End Function)

            LibHelpers.AddFunction(library, "traceback",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim message = RuntimeHelpers.OptionalString(args, 1)
                    Dim level = If(args.Length >= 2, CInt(RuntimeHelpers.IntegerAt(args, 2)), 1)
                    Dim trace = Evaluator.BuildTraceback(host)
                    Return LuaValue.FromString(If(message.Length > 0, message & Environment.NewLine, "") & trace)
                End Function)

            LibHelpers.AddFunction(library, "getlocal",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim level = CInt(RuntimeHelpers.IntegerAt(args, 1))
                    Dim index = CInt(RuntimeHelpers.IntegerAt(args, 2))
                    Dim cells = LocalCells(host, level)
                    If index < 1 OrElse index > cells.Count Then Return LibHelpers.Values(LuaValue.Nil)
                    Return LibHelpers.Values(LuaValue.FromString(cells(index - 1).Name), cells(index - 1).Cell.Value)
                End Function)

            LibHelpers.AddFunction(library, "setlocal",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim level = CInt(RuntimeHelpers.IntegerAt(args, 1))
                    Dim index = CInt(RuntimeHelpers.IntegerAt(args, 2))
                    Dim value = RuntimeHelpers.Argument(host, args, 3)
                    Dim cells = LocalCells(host, level)
                    If index < 1 OrElse index > cells.Count Then Return LibHelpers.Values(LuaValue.Nil)
                    cells(index - 1).Cell.Value = value
                    Return LuaValue.FromString(cells(index - 1).Name)
                End Function)

            LibHelpers.AddFunction(library, "getupvalue",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim closure = ClosureAt(args, 1)
                    Dim names = UpvalueNames(closure)
                    Dim index = CInt(RuntimeHelpers.IntegerAt(args, 2))
                    If index < 1 OrElse index > names.Count Then Return LibHelpers.Values(LuaValue.Nil)
                    Dim cell As LuaUpvalue = Nothing
                    If closure.Captured.TryGetValue(names(index - 1), cell) Then
                        Return LibHelpers.Values(LuaValue.FromString(names(index - 1)), cell.Value)
                    End If
                    Return LibHelpers.Values(LuaValue.Nil)
                End Function)

            LibHelpers.AddFunction(library, "setupvalue",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim closure = ClosureAt(args, 1)
                    Dim names = UpvalueNames(closure)
                    Dim index = CInt(RuntimeHelpers.IntegerAt(args, 2))
                    If index < 1 OrElse index > names.Count Then Return LibHelpers.Values(LuaValue.Nil)
                    Dim name = names(index - 1)
                    Dim cell As LuaUpvalue = Nothing
                    If Not closure.Captured.TryGetValue(name, cell) Then Return LibHelpers.Values(LuaValue.Nil)
                    cell.Value = RuntimeHelpers.Argument(host, args, 3)
                    Return LuaValue.FromString(name)
                End Function)

            LibHelpers.AddFunction(library, "getmetatable",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim metatable = Metamethods.GetMetatable(RuntimeHelpers.Argument(host, args, 1))
                    Return If(metatable Is Nothing, LuaValue.Nil, LuaValue.FromTable(metatable))
                End Function)

            LibHelpers.AddFunction(library, "setmetatable",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    Dim metatableValue = RuntimeHelpers.Argument(host, args, 2)
                    Dim metatable As LuaTable = Nothing
                    If metatableValue.Kind = LuaValueKind.TableValue Then metatable = metatableValue.AsTable
                    Metamethods.SetMetatable(value, metatable)
                    Return value
                End Function)

            LibHelpers.AddFunction(library, "getregistry",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromTable(host.Registry)
                End Function)

            LibHelpers.AddFunction(library, "getuservalue",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.Kind <> LuaValueKind.UserDataValue OrElse value.AsUserData Is Nothing Then Return LibHelpers.Values(LuaValue.Nil)
                    Return value.AsUserData.GetUserValue()
                End Function)

            LibHelpers.AddFunction(library, "setuservalue",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.Kind <> LuaValueKind.UserDataValue OrElse value.AsUserData Is Nothing Then Return LibHelpers.Values(LuaValue.Nil)
                    value.AsUserData.SetUserValue(RuntimeHelpers.Argument(host, args, 2))
                    Return value
                End Function)

            LibHelpers.AddFunction(library, "gethook",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim hook = host.Registry.RawGet(LuaValue.FromString(HookKey))
                    Return LibHelpers.Values(hook, LuaValue.FromString(""), LuaValue.FromInteger(0L))
                End Function)

            LibHelpers.AddFunction(library, "sethook",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    host.Registry.RawSet(LuaValue.FromString(HookKey), RuntimeHelpers.Argument(host, args, 1))
                    Return Array.Empty(Of LuaValue)()
                End Function)

            LibHelpers.AddFunction(library, "debug",
               handler:=Function(host As LuaState, args As LuaValue()) As LuaValue()
                            host.IO.Output.WriteLine("lua debug (enter Lua chunks, 'cont' to continue)")
                            While True
                                host.IO.Output.Write("> ")
                                Dim line = host.IO.Input.ReadLine()
                                If line Is Nothing OrElse line.Trim() = "cont" Then Exit While
                                Try
                                    Dim chunk = Parser.Parse(line, "=(debug)")
                                    Evaluator.RunChunk(chunk, host, host.Globals, Array.Empty(Of LuaValue)(), "=(debug)")
                                Catch ex As Exception
                                    host.IO.ErrorOutput.WriteLine(ex.Message)
                                End Try
                            End While
                            Return Array.Empty(Of LuaValue)()
                        End Function)

            LibHelpers.AddFunction(library, "upvalueid",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim left = UpvalueCell(args, 1)
                    Dim right = UpvalueCell(args, 2)
                    If left Is Nothing OrElse right Is Nothing Then Throw LuaError.FromMessage("bad argument to 'upvalueid'")
                    Return LibHelpers.Values(LuaValue.FromString(left.Id.ToString(CultureInfo.InvariantCulture)),
                                             LuaValue.FromString(right.Id.ToString(CultureInfo.InvariantCulture)))
                End Function)

            LibHelpers.AddFunction(library, "upvaluejoin",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim first = ClosureAt(args, 1)
                    Dim second = ClosureAt(args, 3)
                    Dim firstNames = UpvalueNames(first)
                    Dim secondNames = UpvalueNames(second)
                    Dim firstIndex = CInt(RuntimeHelpers.IntegerAt(args, 2))
                    Dim secondIndex = CInt(RuntimeHelpers.IntegerAt(args, 4))
                    If firstIndex < 1 OrElse firstIndex > firstNames.Count OrElse secondIndex < 1 OrElse secondIndex > secondNames.Count Then
                        Throw LuaError.FromMessage("invalid upvalue index")
                    End If
                    Dim cell As LuaUpvalue = Nothing
                    If Not second.Captured.TryGetValue(secondNames(secondIndex - 1), cell) Then Throw LuaError.FromMessage("missing upvalue")
                    first.Captured(firstNames(firstIndex - 1)) = cell
                    Return Array.Empty(Of LuaValue)()
                End Function)

            state.Globals.RawSet(LuaValue.FromString("debug"), LuaValue.FromTable(library))
        End Sub

        Private NotInheritable Class NamedCell
            Public Property Name As String
            Public Property Cell As LuaUpvalue
        End Class

        Private Shared Function LocalCells(state As LuaState, level As Integer) As List(Of NamedCell)
            Dim result As New List(Of NamedCell)()
            If level <= 0 OrElse level > state.CallStack.Count Then Return result
            Dim frame = state.CallStack(state.CallStack.Count - level)
            Dim scope As Evaluator.EvalScope = Nothing
            If Not Evaluator.TryGetFrameScope(frame, scope) Then Return result
            While scope IsNot Nothing
                For Each name In scope.Names
                    Dim cell As LuaUpvalue = Nothing
                    If scope.Cells.TryGetValue(name, cell) Then result.Add(New NamedCell With {.Name = name, .Cell = cell})
                Next
                scope = scope.Parent
            End While
            Return result
        End Function

        Private Shared Function ClosureAt(args As LuaValue(), index As Integer) As LuaClosure
            Dim value = RuntimeHelpers.Argument(Nothing, args, index)
            If value.Kind <> LuaValueKind.FunctionValue OrElse Not TypeOf value.AsCallable Is LuaClosure Then
                Throw RuntimeHelpers.ArgumentError(index, "Lua function expected")
            End If
            Return DirectCast(value.AsCallable, LuaClosure)
        End Function

        Private Shared Function UpvalueNames(closure As LuaClosure) As List(Of String)
            Dim result As New List(Of String)()
            For Each pair In closure.Captured
                result.Add(pair.Key)
            Next
            Return result
        End Function

        Private Shared Function UpvalueCell(args As LuaValue(), index As Integer) As LuaUpvalue
            Dim closure = ClosureAt(args, index)
            Dim names = UpvalueNames(closure)
            Dim upvalueIndex = CInt(RuntimeHelpers.IntegerAt(args, index + 1))
            If upvalueIndex < 1 OrElse upvalueIndex > names.Count Then Return Nothing
            Dim cell As LuaUpvalue = Nothing
            If closure.Captured.TryGetValue(names(upvalueIndex - 1), cell) Then Return cell
            Return Nothing
        End Function
    End Class

End Namespace
