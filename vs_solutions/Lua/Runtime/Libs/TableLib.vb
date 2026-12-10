Option Strict On

Imports System
Imports System.Collections.Generic

Namespace Runtime.Libs

    Public NotInheritable Class TableLib
        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim library As New LuaTable()

            LibHelpers.AddFunction(library, "insert",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.Argument(host, args, 1)
                    Dim length = CInt(RuntimeHelpers.Length(host, table).AsInteger)
                    Dim position = length + 1
                    Dim value As LuaValue
                    If args.Length >= 3 Then
                        position = CInt(RuntimeHelpers.IntegerAt(args, 2, "integer expected"))
                        value = RuntimeHelpers.Argument(host, args, 3)
                        If position < 1 OrElse position > length + 1 Then Throw LuaError.FromMessage("position out of bounds")
                    Else
                        value = RuntimeHelpers.Argument(host, args, 2)
                    End If
                    For i = length To position Step -1
                        SetItem(host, table, CLng(i + 1), GetItem(host, table, CLng(i)))
                    Next
                    SetItem(host, table, CLng(position), value)
                    Return Array.Empty(Of LuaValue)()
                End Function)

            LibHelpers.AddFunction(library, "remove",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.Argument(host, args, 1)
                    Dim length = CInt(RuntimeHelpers.Length(host, table).AsInteger)
                    Dim position = If(args.Length >= 2, CInt(RuntimeHelpers.IntegerAt(args, 2, "integer expected")), length)
                    If length = 0 Then Return LibHelpers.Values(LuaValue.Nil)
                    If position < 1 OrElse position > length Then Return LibHelpers.Values(LuaValue.Nil)
                    Dim removed = GetItem(host, table, CLng(position))
                    For i = position To length - 1
                        SetItem(host, table, CLng(i), GetItem(host, table, CLng(i + 1)))
                    Next
                    SetItem(host, table, CLng(length), LuaValue.Nil)
                    Return LibHelpers.Values(removed)
                End Function)

            LibHelpers.AddFunction(library, "move",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim source = RuntimeHelpers.Argument(host, args, 1)
                    Dim first = RuntimeHelpers.IntegerAt(args, 2, "integer expected")
                    Dim last = RuntimeHelpers.IntegerAt(args, 3, "integer expected")
                    Dim destinationIndex = RuntimeHelpers.IntegerAt(args, 4, "integer expected")
                    Dim target = If(args.Length >= 5, RuntimeHelpers.Argument(host, args, 5), source)
                    If last >= first Then
                        If destinationIndex > first OrElse destinationIndex < 0 Then
                            For i = 0 To last - first
                                SetItem(host, target, destinationIndex + i, GetItem(host, source, first + i))
                            Next
                        Else
                            For i = last - first To 0 Step -1
                                SetItem(host, target, destinationIndex + i, GetItem(host, source, first + i))
                            Next
                        End If
                    End If
                    Return LuaValue.FromTable(If(target.Kind = LuaValueKind.TableValue, target.AsTable, New LuaTable()))
                End Function)

            LibHelpers.AddFunction(library, "concat",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.Argument(host, args, 1)
                    Dim separator = RuntimeHelpers.OptionalString(args, 2, "")
                    Dim length = CInt(RuntimeHelpers.Length(host, table).AsInteger)
                    Dim first = If(args.Length >= 3, CInt(RuntimeHelpers.IntegerAt(args, 3, "integer expected")), 1)
                    Dim last = If(args.Length >= 4, CInt(RuntimeHelpers.IntegerAt(args, 4, "integer expected")), length)
                    Dim builder As New System.Text.StringBuilder()
                    For i = first To last
                        If i > first Then builder.Append(separator)
                        Dim value = GetItem(host, table, CLng(i))
                        If Not value.IsString AndAlso Not value.IsNumber Then Throw LuaError.FromMessage("invalid value at index " & i.ToString())
                        builder.Append(RuntimeHelpers.ToDisplayString(host, value))
                    Next
                    Return LuaValue.FromString(builder.ToString())
                End Function)

            LibHelpers.AddFunction(library, "pack",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table As New LuaTable()
                    For i = 0 To args.Length - 1
                        table.RawSet(LuaValue.FromInteger(CLng(i + 1)), args(i))
                    Next
                    table.RawSet(LuaValue.FromString("n"), LuaValue.FromInteger(CLng(args.Length)))
                    Return LuaValue.FromTable(table)
                End Function)

            LibHelpers.AddFunction(library, "unpack",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.Argument(host, args, 1)
                    Dim length = CInt(RuntimeHelpers.Length(host, table).AsInteger)
                    Dim first = If(args.Length >= 2, CInt(RuntimeHelpers.IntegerAt(args, 2, "integer expected")), 1)
                    Dim last = If(args.Length >= 3, CInt(RuntimeHelpers.IntegerAt(args, 3, "integer expected")), length)
                    If last < first Then Return Array.Empty(Of LuaValue)()
                    Dim result(last - first) As LuaValue
                    For i = first To last
                        result(i - first) = GetItem(host, table, CLng(i))
                    Next
                    Return result
                End Function)

            LibHelpers.AddFunction(library, "sort",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim table = RuntimeHelpers.Argument(host, args, 1)
                    Dim comparator = RuntimeHelpers.Argument(host, args, 2)
                    Dim length = CInt(RuntimeHelpers.Length(host, table).AsInteger)
                    Dim itemList As New List(Of LuaValue)()
                    For i = 1 To length
                        itemList.Add(GetItem(host, table, CLng(i)))
                    Next
                    Dim items = itemList.ToArray()
                    Array.Sort(items, Function(left As LuaValue, right As LuaValue) As Integer
                                          If Not comparator.IsNil Then
                                              Dim result = Metamethods.First(Evaluator.InvokeCallable(host, comparator, New LuaValue() {left, right}))
                                              If RuntimeHelpers.Truthy(result) Then Return -1
                                              Dim reverse = Metamethods.First(Evaluator.InvokeCallable(host, comparator, New LuaValue() {right, left}))
                                              If RuntimeHelpers.Truthy(reverse) Then Return 1
                                              Return 0
                                          End If
                                          Dim lessThan = RuntimeHelpers.Compare(host, "<", left, right)
                                          If lessThan.Value Then Return -1
                                          Dim greaterThan = RuntimeHelpers.Compare(host, "<", right, left)
                                          If greaterThan.Value Then Return 1
                                          Return 0
                                      End Function)
                    For i = 0 To length - 1
                        SetItem(host, table, CLng(i + 1), items(i))
                    Next
                    Return Array.Empty(Of LuaValue)()
                End Function)

            state.Globals.RawSet(LuaValue.FromString("table"), LuaValue.FromTable(library))
        End Sub

        Private Shared Function GetItem(state As LuaState, table As LuaValue, index As Long) As LuaValue
            Return Metamethods.GetField(state, table, LuaValue.FromInteger(index))
        End Function

        Private Shared Sub SetItem(state As LuaState, table As LuaValue, index As Long, value As LuaValue)
            Metamethods.SetField(state, table, LuaValue.FromInteger(index), value)
        End Sub
    End Class

End Namespace
