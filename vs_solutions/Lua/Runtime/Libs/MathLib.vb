Option Strict On

Imports System
Imports System.Globalization

Namespace Runtime.Libs

    Public NotInheritable Class MathLib
        Private Shared RandomGenerator As New Random()

        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim library As New LuaTable()
            LibHelpers.AddValue(library, "pi", LuaValue.FromNumber(Math.PI))
            LibHelpers.AddValue(library, "huge", LuaValue.FromNumber(Double.PositiveInfinity))
            LibHelpers.AddValue(library, "maxinteger", LuaValue.FromInteger(Long.MaxValue))
            LibHelpers.AddValue(library, "mininteger", LuaValue.FromInteger(Long.MinValue))

            LibHelpers.AddFunction(library, "abs",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If Not value.IsNumber Then Throw LuaError.FromMessage("bad argument #1 to 'abs' (number expected)")
                    If value.Kind = LuaValueKind.Int AndAlso value.AsInteger <> Long.MinValue Then Return LuaValue.FromInteger(Math.Abs(value.AsInteger))
                    Return LuaValue.FromNumber(Math.Abs(value.AsDouble))
                End Function)

            LibHelpers.AddFunction(library, "ceil",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromInteger(CLng(Math.Ceiling(RuntimeHelpers.NumberAt(args, 1))))
                End Function)

            LibHelpers.AddFunction(library, "floor",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromInteger(CLng(Math.Floor(RuntimeHelpers.NumberAt(args, 1))))
                End Function)

            LibHelpers.AddFunction(library, "fmod",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim a = RuntimeHelpers.NumberAt(args, 1)
                    Dim b = RuntimeHelpers.NumberAt(args, 2)
                    Return LuaValue.FromNumber(a - Math.Truncate(a / b) * b)
                End Function)

            LibHelpers.AddFunction(library, "modf",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.NumberAt(args, 1)
                    Dim integral = Math.Truncate(value)
                    Return LibHelpers.Values(LuaValue.FromInteger(CLng(integral)), LuaValue.FromNumber(value - integral))
                End Function)

            LibHelpers.AddFunction(library, "max", CreateMinMax(True))
            LibHelpers.AddFunction(library, "min", CreateMinMax(False))

            LibHelpers.AddFunction(library, "sqrt",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromNumber(Math.Sqrt(RuntimeHelpers.NumberAt(args, 1)))
                End Function)

            LibHelpers.AddFunction(library, "exp",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromNumber(Math.Exp(RuntimeHelpers.NumberAt(args, 1)))
                End Function)

            LibHelpers.AddFunction(library, "log",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.NumberAt(args, 1)
                    If args.Length < 2 Then Return LuaValue.FromNumber(Math.Log(value))
                    Return LuaValue.FromNumber(Math.Log(value, RuntimeHelpers.NumberAt(args, 2)))
                End Function)

            LibHelpers.AddFunction(library, "pow",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromNumber(Math.Pow(RuntimeHelpers.NumberAt(args, 1), RuntimeHelpers.NumberAt(args, 2)))
                End Function)

            AddUnary(library, "sin", AddressOf Math.Sin)
            AddUnary(library, "cos", AddressOf Math.Cos)
            AddUnary(library, "tan", AddressOf Math.Tan)
            AddUnary(library, "asin", AddressOf Math.Asin)
            AddUnary(library, "acos", AddressOf Math.Acos)
            AddUnary(library, "atan",
                Function(value As Double) As Double
                    Return Math.Atan(value)
                End Function)

            LibHelpers.AddFunction(library, "ult",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim a = BitConverter.ToUInt64(BitConverter.GetBytes(RuntimeHelpers.IntegerAt(args, 1)), 0)
                    Dim b = BitConverter.ToUInt64(BitConverter.GetBytes(RuntimeHelpers.IntegerAt(args, 2)), 0)
                    Return LibHelpers.BooleanValue(a < b)
                End Function)

            LibHelpers.AddFunction(library, "tointeger",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.Kind = LuaValueKind.Int Then Return value
                    If value.Kind = LuaValueKind.Float AndAlso value.AsDouble >= Long.MinValue AndAlso value.AsDouble <= Long.MaxValue AndAlso
                       value.AsDouble = Math.Truncate(value.AsDouble) Then Return LuaValue.FromInteger(CLng(value.AsDouble))
                    If value.IsString Then
                        Dim converted = RuntimeHelpers.ToNumber(value)
                        If converted.Kind = LuaValueKind.Int Then Return converted
                    End If
                    Return LibHelpers.Values(LuaValue.Nil)
                End Function)

            LibHelpers.AddFunction(library, "type",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim value = RuntimeHelpers.Argument(host, args, 1)
                    If value.Kind = LuaValueKind.Int Then Return LuaValue.FromString("integer")
                    If value.Kind = LuaValueKind.Float Then Return LuaValue.FromString("float")
                    Return LibHelpers.Values(LuaValue.Nil)
                End Function)

            LibHelpers.AddFunction(library, "randomseed",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim seed = RuntimeHelpers.IntegerAt(args, 1)
                    RandomGenerator = New Random(CInt(seed And Integer.MaxValue))
                    Return Array.Empty(Of LuaValue)()
                End Function)

            LibHelpers.AddFunction(library, "random",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    SyncLock RandomGenerator
                        If args.Length = 0 Then Return LuaValue.FromNumber(RandomGenerator.NextDouble())
                        Dim lower As Long
                        Dim upper As Long
                        If args.Length >= 2 Then
                            lower = RuntimeHelpers.IntegerAt(args, 1)
                            upper = RuntimeHelpers.IntegerAt(args, 2)
                        Else
                            lower = 1
                            upper = RuntimeHelpers.IntegerAt(args, 1)
                        End If
                        If upper < lower Then Throw LuaError.FromMessage("bad argument #2 to 'random' (interval is empty)")
                        Dim span = upper - lower + 1
                        If span <= Integer.MaxValue Then Return LuaValue.FromInteger(lower + RandomGenerator.Next(CInt(span)))
                        Return LuaValue.FromNumber(lower + RandomGenerator.NextDouble() * span)
                    End SyncLock
                End Function)

            state.Globals.RawSet(LuaValue.FromString("math"), LuaValue.FromTable(library))
        End Sub

        Private Shared Sub AddUnary(library As LuaTable, name As String, handler As Func(Of Double, Double))
            LibHelpers.AddFunction(library, name,
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LuaValue.FromNumber(handler(RuntimeHelpers.NumberAt(args, 1)))
                End Function)
        End Sub

        Private Shared Function CreateMinMax(useMaximum As Boolean) As LuaValue
            Return LibHelpers.Native(If(useMaximum, "max", "min"),
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    If args.Length = 0 Then Throw LuaError.FromMessage("bad arguments to 'min'/'max'")
                    Dim best = RuntimeHelpers.Argument(host, args, 1)
                    If Not best.IsNumber Then Throw LuaError.FromMessage("number expected")
                    For i = 1 To args.Length - 1
                        Dim candidate = args(i)
                        If Not candidate.IsNumber Then Throw LuaError.FromMessage("number expected")
                        Dim less = RuntimeHelpers.Compare(host, "<", candidate, best).Value
                        If useMaximum AndAlso less Then best = candidate
                        If Not useMaximum AndAlso Not less AndAlso Not LuaValue.SameValue(candidate, best) Then best = candidate
                    Next
                    Return best
                End Function)
        End Function
    End Class

End Namespace
