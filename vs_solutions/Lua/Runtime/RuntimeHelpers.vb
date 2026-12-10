Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Numerics
Imports System.Text
Imports Lua.Language

Namespace Runtime

    ''' <summary>
    ''' Shared value operations. All coercion rules here follow Lua 5.4: strings are never
    ''' coerced by arithmetic operators and integers remain distinct from floats.
    ''' </summary>
    Public NotInheritable Class RuntimeHelpers
        Private Sub New()
        End Sub

        Public Shared Function TypeName(value As LuaValue) As String
            Select Case value.Kind
                Case LuaValueKind.Nil : Return "nil"
                Case LuaValueKind.Bool : Return "boolean"
                Case LuaValueKind.Int, LuaValueKind.Float : Return "number"
                Case LuaValueKind.Str : Return "string"
                Case LuaValueKind.TableValue : Return "table"
                Case LuaValueKind.FunctionValue : Return "function"
                Case LuaValueKind.ThreadValue : Return "thread"
                Case LuaValueKind.UserDataValue : Return "userdata"
                Case Else : Return "nil"
            End Select
        End Function

        Public Shared Function ErrorAt(message As String, Optional position As SourcePosition = Nothing) As LuaError
            If position Is Nothing Then Return LuaError.FromMessage(message)
            Return LuaError.FromMessage(position.ToString() & ": " & message)
        End Function

        Public Shared Function ArgumentError(index As Integer, message As String) As LuaError
            Return LuaError.FromMessage("bad argument #" & index.ToString(CultureInfo.InvariantCulture) & " (" & message & ")")
        End Function

        Public Shared Function Argument(state As LuaState, arguments As LuaValue(), index As Integer) As LuaValue
            If arguments IsNot Nothing AndAlso index >= 1 AndAlso index <= arguments.Length Then Return arguments(index - 1)
            Return LuaValue.Nil
        End Function

        Public Shared Function SelectArguments(arguments As LuaValue(), startIndex As Integer) As LuaValue()
            If arguments Is Nothing Then Return Array.Empty(Of LuaValue)()
            If startIndex <= 1 Then Return CType(arguments.Clone(), LuaValue())
            If startIndex > arguments.Length Then Return Array.Empty(Of LuaValue)()
            Dim result(arguments.Length - startIndex) As LuaValue
            Array.Copy(arguments, startIndex - 1, result, 0, result.Length)
            Return result
        End Function

        Public Shared Function StringAt(arguments As LuaValue(), index As Integer, Optional name As String = Nothing) As LuaString
            Dim value = Argument(Nothing, arguments, index)
            If Not value.IsString Then Throw ArgumentError(index, If(name, "string expected, got " & TypeName(value)))
            Return value.AsString
        End Function

        Public Shared Function OptionalString(arguments As LuaValue(), index As Integer, Optional defaultValue As String = "") As String
            Dim value = Argument(Nothing, arguments, index)
            If value.IsNil Then Return defaultValue
            If Not value.IsString Then Throw ArgumentError(index, "string expected, got " & TypeName(value))
            Return value.AsString.Text
        End Function

        Public Shared Function IntegerAt(arguments As LuaValue(), index As Integer, Optional name As String = Nothing) As Long
            Dim value = Argument(Nothing, arguments, index)
            If Not value.IsInteger Then Throw ArgumentError(index, If(name, "number expected, got " & TypeName(value)))
            Return value.AsInteger
        End Function

        Public Shared Function NumberAt(arguments As LuaValue(), index As Integer, Optional name As String = Nothing) As Double
            Dim value = Argument(Nothing, arguments, index)
            If Not value.IsNumber Then Throw ArgumentError(index, If(name, "number expected, got " & TypeName(value)))
            Return value.AsDouble
        End Function

        Public Shared Function CallableAt(arguments As LuaValue(), index As Integer) As ILuaCallable
            Dim value = Argument(Nothing, arguments, index)
            If value.Kind <> LuaValueKind.FunctionValue Then Throw ArgumentError(index, "function expected, got " & TypeName(value))
            Return value.AsCallable
        End Function

        Public Shared Function CheckTable(arguments As LuaValue(), index As Integer) As LuaTable
            Dim value = Argument(Nothing, arguments, index)
            If value.Kind <> LuaValueKind.TableValue Then Throw ArgumentError(index, "table expected, got " & TypeName(value))
            Return value.AsTable
        End Function

        Public Shared Function ToDisplayString(state As LuaState, value As LuaValue) As String
            If value.Kind = LuaValueKind.Str Then Return value.AsString.Text
            Dim metaResult = Metamethods.CallTostring(state, value)
            If metaResult.Kind <> LuaValueKind.Nil Then
                If Not metaResult.IsString Then Throw LuaError.FromMessage("'__tostring' must return a string")
                Return metaResult.AsString.Text
            End If
            Return value.ToString()
        End Function

        Public Shared Function Concat(state As LuaState, left As LuaValue, right As LuaValue,
                                      Optional position As SourcePosition = Nothing) As LuaValue
            Dim result = Metamethods.TryBinary(state, "__concat", left, right, position)
            If result IsNot Nothing Then Return result(0)

            If IsConcatenable(left) AndAlso IsConcatenable(right) Then
                Return LuaValue.FromString(ToDisplayString(state, left) & ToDisplayString(state, right))
            End If
            Throw ErrorAt("attempt to concatenate a " & TypeName(If(IsConcatenable(left), right, left)) & " value", position)
        End Function

        Private Shared Function IsConcatenable(value As LuaValue) As Boolean
            Return value.IsString OrElse value.IsNumber
        End Function

        Public Shared Function UnaryMinus(state As LuaState, value As LuaValue,
                                          Optional position As SourcePosition = Nothing) As LuaValue
            If Not value.IsNumber Then
                Dim meta = Metamethods.TryUnary(state, "__unm", value, position)
                If meta IsNot Nothing Then Return meta(0)
                Throw ErrorAt("attempt to perform arithmetic on a " & TypeName(value) & " value", position)
            End If
            If value.Kind = LuaValueKind.Int Then Return LuaValue.FromInteger(WrapLong(-BigInteger.Parse(value.AsInteger.ToString(CultureInfo.InvariantCulture))))
            Return LuaValue.FromNumber(-value.AsDouble)
        End Function

        Public Shared Function BitNot(state As LuaState, value As LuaValue,
                                      Optional position As SourcePosition = Nothing) As LuaValue
            Dim integerValue As Long
            If value.Kind = LuaValueKind.Int Then
                integerValue = value.AsInteger
            Else
                Dim meta = Metamethods.TryUnary(state, "__bnot", value, position)
                If meta IsNot Nothing Then Return meta(0)
                Throw ErrorAt("attempt to perform bitwise operation on a " & TypeName(value) & " value", position)
            End If
            Return LuaValue.FromInteger(Not integerValue)
        End Function

        Public Shared Function Binary(state As LuaState, op As String, left As LuaValue, right As LuaValue,
                                      Optional position As SourcePosition = Nothing) As LuaValue
            Select Case op
                Case "+" : Return Add(state, left, right, position)
                Case "-" : Return Subtract(state, left, right, position)
                Case "*" : Return Multiply(state, left, right, position)
                Case "/" : Return Divide(state, left, right, position)
                Case "//" : Return FloorDivide(state, left, right, position)
                Case "%" : Return Modulo(state, left, right, position)
                Case "^" : Return Power(state, left, right, position)
                Case "&" : Return BitAnd(state, left, right, position)
                Case "|" : Return BitOr(state, left, right, position)
                Case "~" : Return BitXor(state, left, right, position)
                Case "<<" : Return ShiftLeft(state, left, right, position)
                Case ">>" : Return ShiftRight(state, left, right, position)
                Case ".." : Return Concat(state, left, right, position)
                Case Else : Throw ErrorAt("unsupported operator '" & op & "'", position)
            End Select
        End Function

        Private Shared Function MetaName(op As String) As String
            Select Case op
                Case "+" : Return "__add"
                Case "-" : Return "__sub"
                Case "*" : Return "__mul"
                Case "/" : Return "__div"
                Case "//" : Return "__idiv"
                Case "%" : Return "__mod"
                Case "^" : Return "__pow"
                Case "&" : Return "__band"
                Case "|" : Return "__bor"
                Case "~" : Return "__bxor"
                Case "<<" : Return "__shl"
                Case ">>" : Return "__shr"
                Case Else : Return Nothing
            End Select
        End Function

        Private Shared Function ArithmeticOperands(state As LuaState, op As String, left As LuaValue, right As LuaValue,
                                                   position As SourcePosition) As Boolean
            If left.IsNumber AndAlso right.IsNumber Then Return True
            Dim meta = Metamethods.TryBinary(state, MetaName(op), left, right, position)
            If meta IsNot Nothing Then
                Throw New ArithmeticMetaResult(meta(0))
            End If
            Dim badValue = If(left.IsNumber OrElse left.Kind = LuaValueKind.TableValue OrElse left.Kind = LuaValueKind.UserDataValue, right, left)
            Throw ErrorAt("attempt to perform arithmetic on a " & TypeName(badValue) & " value", position)
        End Function

        Private NotInheritable Class ArithmeticMetaResult
            Inherits Exception

            Public ReadOnly Property Result As LuaValue

            Public Sub New(value As LuaValue)
                Me.Result = value
            End Sub
        End Class

        Private Shared Function WithArithmetic(state As LuaState, op As String, left As LuaValue, right As LuaValue,
                                               position As SourcePosition, calculator As Func(Of LuaValue, LuaValue, LuaValue)) As LuaValue
            Try
                If Not ArithmeticOperands(state, op, left, right, position) Then Return LuaValue.Nil
            Catch ex As ArithmeticMetaResult
                Return ex.Result
            End Try
            Return calculator(left, right)
        End Function

        Public Shared Function Add(state As LuaState, left As LuaValue, right As LuaValue,
                                   Optional position As SourcePosition = Nothing) As LuaValue
            Return WithArithmetic(state, "+", left, right, position,
                Function(a As LuaValue, b As LuaValue)
                    If a.Kind = LuaValueKind.Int AndAlso b.Kind = LuaValueKind.Int Then
                        Return LuaValue.FromInteger(WrapLong(ToBig(a) + ToBig(b)))
                    End If
                    Return LuaValue.FromNumber(a.AsDouble + b.AsDouble)
                End Function)
        End Function

        Public Shared Function Subtract(state As LuaState, left As LuaValue, right As LuaValue,
                                        Optional position As SourcePosition = Nothing) As LuaValue
            Return WithArithmetic(state, "-", left, right, position,
                Function(a As LuaValue, b As LuaValue)
                    If a.Kind = LuaValueKind.Int AndAlso b.Kind = LuaValueKind.Int Then
                        Return LuaValue.FromInteger(WrapLong(ToBig(a) - ToBig(b)))
                    End If
                    Return LuaValue.FromNumber(a.AsDouble - b.AsDouble)
                End Function)
        End Function

        Public Shared Function Multiply(state As LuaState, left As LuaValue, right As LuaValue,
                                        Optional position As SourcePosition = Nothing) As LuaValue
            Return WithArithmetic(state, "*", left, right, position,
                Function(a As LuaValue, b As LuaValue)
                    If a.Kind = LuaValueKind.Int AndAlso b.Kind = LuaValueKind.Int Then
                        Return LuaValue.FromInteger(WrapLong(ToBig(a) * ToBig(b)))
                    End If
                    Return LuaValue.FromNumber(a.AsDouble * b.AsDouble)
                End Function)
        End Function

        Public Shared Function Divide(state As LuaState, left As LuaValue, right As LuaValue,
                                      Optional position As SourcePosition = Nothing) As LuaValue
            Return WithArithmetic(state, "/", left, right, position,
                Function(a As LuaValue, b As LuaValue) LuaValue.FromNumber(a.AsDouble / b.AsDouble))
        End Function

        Public Shared Function FloorDivide(state As LuaState, left As LuaValue, right As LuaValue,
                                           Optional position As SourcePosition = Nothing) As LuaValue
            Return WithArithmetic(state, "//", left, right, position,
                Function(a As LuaValue, b As LuaValue)
                    If b.AsDouble = 0.0 Then Throw ErrorAt("attempt to perform 'n//0'", position)
                    If a.Kind = LuaValueKind.Int AndAlso b.Kind = LuaValueKind.Int Then
                        Return LuaValue.FromInteger(FloorDivideLong(a.AsInteger, b.AsInteger))
                    End If
                    Return LuaValue.FromNumber(Math.Floor(a.AsDouble / b.AsDouble))
                End Function)
        End Function

        Public Shared Function Modulo(state As LuaState, left As LuaValue, right As LuaValue,
                                      Optional position As SourcePosition = Nothing) As LuaValue
            Return WithArithmetic(state, "%", left, right, position,
                Function(a As LuaValue, b As LuaValue)
                    If b.AsDouble = 0.0 Then Throw ErrorAt("attempt to perform 'n%0'", position)
                    If a.Kind = LuaValueKind.Int AndAlso b.Kind = LuaValueKind.Int Then
                        Dim divisor = b.AsInteger
                        Dim quotient = FloorDivideLong(a.AsInteger, divisor)
                        Return LuaValue.FromInteger(WrapLong(ToBig(a) - BigInteger.Parse(quotient.ToString(CultureInfo.InvariantCulture)) * ToBig(b)))
                    End If
                    Dim divisorDouble = b.AsDouble
                    Return LuaValue.FromNumber(a.AsDouble - Math.Floor(a.AsDouble / divisorDouble) * divisorDouble)
                End Function)
        End Function

        Public Shared Function Power(state As LuaState, left As LuaValue, right As LuaValue,
                                     Optional position As SourcePosition = Nothing) As LuaValue
            Return WithArithmetic(state, "^", left, right, position,
                Function(a As LuaValue, b As LuaValue) LuaValue.FromNumber(Math.Pow(a.AsDouble, b.AsDouble)))
        End Function

        Private Shared Function ToBig(value As LuaValue) As BigInteger
            Return BigInteger.Parse(value.AsInteger.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
        End Function

        Private Shared Function WrapLong(value As BigInteger) As Long
            Dim modulus As BigInteger = BigInteger.One << 64
            Dim wrapped = value Mod modulus
            If wrapped < 0 Then wrapped += modulus
            If wrapped > Long.MaxValue Then wrapped -= modulus
            Return CLng(wrapped)
        End Function

        Private Shared Function FloorDivideLong(dividend As Long, divisor As Long) As Long
            Dim quotient = dividend \ divisor
            Dim remainder = dividend Mod divisor
            If remainder <> 0L AndAlso ((remainder < 0L) <> (divisor < 0L)) Then quotient -= 1L
            Return quotient
        End Function

        Private Shared Function IntegerOperands(state As LuaState, op As String, left As LuaValue, right As LuaValue,
                                                position As SourcePosition) As Long()
            If left.Kind = LuaValueKind.Int AndAlso right.Kind = LuaValueKind.Int Then
                Return New Long() {left.AsInteger, right.AsInteger}
            End If
            Dim meta = Metamethods.TryBinary(state, MetaName(op), left, right, position)
            If meta IsNot Nothing Then
                If meta(0).Kind <> LuaValueKind.Int Then Throw ErrorAt("bitwise metamethod must return an integer", position)
                Return New Long() {meta(0).AsInteger}
            End If
            Dim badValue = If(left.Kind = LuaValueKind.Int, right, left)
            Throw ErrorAt("attempt to perform bitwise operation on a " & TypeName(badValue) & " value", position)
        End Function

        Public Shared Function BitAnd(state As LuaState, left As LuaValue, right As LuaValue,
                                      Optional position As SourcePosition = Nothing) As LuaValue
            Dim operands = IntegerOperands(state, "&", left, right, position)
            If operands.Length = 1 Then Return LuaValue.FromInteger(operands(0))
            Return LuaValue.FromInteger(operands(0) And operands(1))
        End Function

        Public Shared Function BitOr(state As LuaState, left As LuaValue, right As LuaValue,
                                     Optional position As SourcePosition = Nothing) As LuaValue
            Dim operands = IntegerOperands(state, "|", left, right, position)
            If operands.Length = 1 Then Return LuaValue.FromInteger(operands(0))
            Return LuaValue.FromInteger(operands(0) Or operands(1))
        End Function

        Public Shared Function BitXor(state As LuaState, left As LuaValue, right As LuaValue,
                                      Optional position As SourcePosition = Nothing) As LuaValue
            Dim operands = IntegerOperands(state, "~", left, right, position)
            If operands.Length = 1 Then Return LuaValue.FromInteger(operands(0))
            Return LuaValue.FromInteger(operands(0) Xor operands(1))
        End Function

        Public Shared Function ShiftLeft(state As LuaState, left As LuaValue, right As LuaValue,
                                         Optional position As SourcePosition = Nothing) As LuaValue
            Dim operands = IntegerOperands(state, "<<", left, right, position)
            Dim value = operands(0)
            Dim shift = operands(1)
            If shift < 0 Then Return ShiftRightValue(value, -shift)
            Return LuaValue.FromInteger(ShiftLeftValue(value, shift))
        End Function

        Public Shared Function ShiftRight(state As LuaState, left As LuaValue, right As LuaValue,
                                          Optional position As SourcePosition = Nothing) As LuaValue
            Dim operands = IntegerOperands(state, ">>", left, right, position)
            Dim value = operands(0)
            Dim shift = operands(1)
            If shift < 0 Then Return LuaValue.FromInteger(ShiftLeftValue(value, -shift))
            Return LuaValue.FromInteger(ShiftRightValue(value, shift))
        End Function

        Private Shared Function ShiftLeftValue(value As Long, shift As Long) As Long
            If shift <= 0 Then Return value
            If shift >= 64 Then Return 0L
            Dim unsigned = BitConverter.ToUInt64(BitConverter.GetBytes(value), 0)
            Dim shifted As ULong = unsigned << CInt(shift)
            Return BitConverter.ToInt64(BitConverter.GetBytes(shifted), 0)
        End Function

        Private Shared Function ShiftRightValue(value As Long, shift As Long) As Long
            If shift <= 0 Then Return value
            If shift >= 64 Then Return If(value < 0, -1L, 0L)
            Return value >> CInt(shift)
        End Function

        Public Shared Function Length(state As LuaState, value As LuaValue,
                                      Optional position As SourcePosition = Nothing) As LuaValue
            Dim meta = Metamethods.TryUnary(state, "__len", value, position)
            If meta IsNot Nothing Then Return meta(0)
            Select Case value.Kind
                Case LuaValueKind.Str
                    Return LuaValue.FromInteger(CLng(value.AsString.Length))
                Case LuaValueKind.TableValue
                    Return LuaValue.FromInteger(value.AsTable.Length())
                Case LuaValueKind.UserDataValue
                    Return LuaValue.FromInteger(value.AsUserData.RawLength())
                Case Else
                    Throw ErrorAt("attempt to get length of a " & TypeName(value) & " value", position)
            End Select
        End Function

        ''' <summary>Compares two values; returns Nothing when metamethod resolution is impossible.</summary>
        Public Shared Function Compare(state As LuaState, op As String, left As LuaValue, right As LuaValue,
                                       Optional position As SourcePosition = Nothing) As Boolean?
            If op = "==" Then
                Dim equality = Metamethods.TryCompare(state, "__eq", left, right, position)
                If equality IsNot Nothing Then Return equality.Value
                Return LuaValue.SameValue(left, right)
            End If
            If op = "~=" Then Return Not (Compare(state, "==", left, right, position).Value)

            Dim metaName As String = If(op = "<" OrElse op = ">", "__lt", "__le")
            Dim metaLeft = If(op = ">" OrElse op = ">=", right, left)
            Dim metaRight = If(op = ">" OrElse op = ">=", left, right)
            Dim result = Metamethods.TryCompare(state, metaName, metaLeft, metaRight, position)
            If result IsNot Nothing Then Return result.Value

            If left.IsNumber AndAlso right.IsNumber Then
                If op = "<" Then Return left.AsDouble < right.AsDouble
                If op = "<=" Then Return left.AsDouble <= right.AsDouble
                If op = ">" Then Return left.AsDouble > right.AsDouble
                Return left.AsDouble >= right.AsDouble
            End If
            If left.IsString AndAlso right.IsString Then
                Dim comparison = CompareBytes(left.AsString.Data, right.AsString.Data)
                If op = "<" Then Return comparison < 0
                If op = "<=" Then Return comparison <= 0
                If op = ">" Then Return comparison > 0
                Return comparison >= 0
            End If
            Throw ErrorAt("attempt to compare " & TypeName(left) & " with " & TypeName(right), position)
        End Function

        Private Shared Function CompareBytes(left As Byte(), right As Byte()) As Integer
            Dim count = Math.Min(left.Length, right.Length)
            For i = 0 To count - 1
                If left(i) <> right(i) Then Return If(left(i) < right(i), -1, 1)
            Next
            Return left.Length.CompareTo(right.Length)
        End Function

        Public Shared Function Truthy(value As LuaValue) As Boolean
            Return value.Truthy()
        End Function

        Public Shared Function ToNumber(value As LuaValue, Optional base As Integer = 10) As LuaValue
            If value.IsNumber Then Return value
            If Not value.IsString Then Return LuaValue.Nil
            Dim text = value.AsString.Text.Trim()
            If base = 10 Then
                Dim integerValue As Long
                If Long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, integerValue) Then
                    Return LuaValue.FromInteger(integerValue)
                End If
                Dim doubleValue As Double
                If Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, doubleValue) Then
                    Return LuaValue.FromNumber(doubleValue)
                End If
                If text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) Then
                    Dim signed As Long
                    If TryParseHex(text, signed) Then Return LuaValue.FromInteger(signed)
                End If
                Return LuaValue.Nil
            End If
            Dim parsed As Long
            If TryParseBase(text, base, parsed) Then Return LuaValue.FromInteger(parsed)
            Return LuaValue.Nil
        End Function

        Private Shared Function TryParseHex(text As String, ByRef result As Long) As Boolean
            Try
                Dim digits = text.Substring(2)
                Dim unsigned As ULong = 0
                For Each c In digits
                    Dim digit As Integer
                    If c >= "0"c AndAlso c <= "9"c Then
                        digit = AscW(c) - AscW("0"c)
                    ElseIf c >= "a"c AndAlso c <= "f"c Then
                        digit = AscW(c) - AscW("a"c) + 10
                    ElseIf c >= "A"c AndAlso c <= "F"c Then
                        digit = AscW(c) - AscW("A"c) + 10
                    Else
                        Return False
                    End If
                    unsigned = (unsigned << 4) Or CULng(digit)
                Next
                result = BitConverter.ToInt64(BitConverter.GetBytes(unsigned), 0)
                Return True
            Catch
                Return False
            End Try
        End Function

        Private Shared Function TryParseBase(text As String, base As Integer, ByRef result As Long) As Boolean
            If base < 2 OrElse base > 36 OrElse text.Length = 0 Then Return False
            Dim negative As Boolean = False
            Dim start = 0
            If text(0) = "-"c Then
                negative = True
                start = 1
            ElseIf text(0) = "+"c Then
                start = 1
            End If
            If start >= text.Length Then Return False
            Dim value As BigInteger = BigInteger.Zero
            For i = start To text.Length - 1
                Dim digit = DigitValue(text(i))
                If digit < 0 OrElse digit >= base Then Return False
                value = value * base + digit
            Next
            If negative Then value = -value
            If value > Long.MaxValue OrElse value < Long.MinValue Then Return False
            result = CLng(value)
            Return True
        End Function

        Private Shared Function DigitValue(c As Char) As Integer
            If c >= "0"c AndAlso c <= "9"c Then Return AscW(c) - AscW("0"c)
            If c >= "a"c AndAlso c <= "z"c Then Return AscW(c) - AscW("a"c) + 10
            If c >= "A"c AndAlso c <= "Z"c Then Return AscW(c) - AscW("A"c) + 10
            Return -1
        End Function

        Public Shared Function CheckKey(key As LuaValue, Optional position As SourcePosition = Nothing) As LuaValue
            If key.IsNil Then Throw ErrorAt("table index is nil", position)
            If key.Kind = LuaValueKind.Float AndAlso Double.IsNaN(key.AsDouble) Then Throw ErrorAt("table index is NaN", position)
            Return key
        End Function

        Public Shared Function NewTable(state As LuaState, ParamArray fields As LuaValue()) As LuaTable
            Dim table As New LuaTable()
            For i = 0 To fields.Length - 1
                table.RawSet(LuaValue.FromInteger(CLng(i + 1)), fields(i))
            Next
            Return table
        End Function
    End Class

End Namespace
