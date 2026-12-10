Option Strict On

Imports System

Namespace Runtime.Libs

    Public NotInheritable Class CoroutineLib
        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim library As New LuaTable()

            LibHelpers.AddFunction(library, "create",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim func = RuntimeHelpers.Argument(host, args, 1)
                    If func.Kind <> LuaValueKind.FunctionValue Then Throw LuaError.FromMessage("bad argument #1 to 'create' (function expected)")
                    Dim thread As New LuaThread(host, func,
                        Function(threadState As LuaState, threadArgs As LuaValue()) As LuaValue()
                            Return Evaluator.InvokeCallable(threadState, func, threadArgs)
                        End Function)
                    Return LuaValue.FromThread(thread)
                End Function)

            LibHelpers.AddFunction(library, "resume",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim thread = ThreadAt(args, 1)
                    Dim callArgs = RuntimeHelpers.SelectArguments(args, 2)
                    If thread.ResumeCoroutine(callArgs) Then
                        Return Prepend(LuaValue.FromBoolean(True), thread.Result())
                    End If
                    Return LibHelpers.Values(LuaValue.FromBoolean(False), Metamethods.First(thread.Result()))
                End Function)

            LibHelpers.AddFunction(library, "yield",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim thread = LuaThread.Current
                    If thread Is Nothing Then Throw LuaError.FromMessage("attempt to yield from outside a coroutine")
                    Return thread.YieldValues(args)
                End Function)

            LibHelpers.AddFunction(library, "status",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim thread = ThreadAt(args, 1)
                    Dim statusName = thread.StatusValue
                    If statusName = "running" AndAlso Not Object.ReferenceEquals(LuaThread.Current, thread) Then statusName = "normal"
                    Return LuaValue.FromString(statusName)
                End Function)

            LibHelpers.AddFunction(library, "running",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim thread = LuaThread.Current
                    If thread Is Nothing Then Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromBoolean(True))
                    Return LibHelpers.Values(LuaValue.FromThread(thread), LuaValue.FromBoolean(False))
                End Function)

            LibHelpers.AddFunction(library, "wrap",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim func = RuntimeHelpers.Argument(host, args, 1)
                    If func.Kind <> LuaValueKind.FunctionValue Then Throw LuaError.FromMessage("bad argument #1 to 'wrap' (function expected)")
                    Dim thread As New LuaThread(host, func,
                        Function(threadState As LuaState, threadArgs As LuaValue()) As LuaValue()
                            Return Evaluator.InvokeCallable(threadState, func, threadArgs)
                        End Function)
                    Return LuaValue.FromNative("coroutine.wrap",
                        Function(inner As LuaState, innerArgs As LuaValue()) As LuaValue()
                            If Not thread.ResumeCoroutine(innerArgs) Then
                                Dim errorValue = Metamethods.First(thread.Result())
                                Throw New LuaError(errorValue, errorValue.ToString())
                            End If
                            Return thread.Result()
                        End Function)
                End Function)

            LibHelpers.AddFunction(library, "close",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim thread = ThreadAt(args, 1)
                    thread.[Close]()
                    Return LibHelpers.Values(LuaValue.FromBoolean(True))
                End Function)

            LibHelpers.AddFunction(library, "isyieldable",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LibHelpers.BooleanValue(host.IsYieldable)
                End Function)

            state.Globals.RawSet(LuaValue.FromString("coroutine"), LuaValue.FromTable(library))
        End Sub

        Private Shared Function ThreadAt(args As LuaValue(), index As Integer) As LuaThread
            Dim value = RuntimeHelpers.Argument(Nothing, args, index)
            If value.Kind <> LuaValueKind.ThreadValue OrElse value.AsThread Is Nothing Then
                Throw RuntimeHelpers.ArgumentError(index, "thread expected")
            End If
            Return value.AsThread
        End Function

        Private Shared Function Prepend(first As LuaValue, values As LuaValue()) As LuaValue()
            Dim rest = If(values, Array.Empty(Of LuaValue)())
            Dim result(rest.Length) As LuaValue
            result(0) = first
            Array.Copy(rest, 0, result, 1, rest.Length)
            Return result
        End Function
    End Class

End Namespace
