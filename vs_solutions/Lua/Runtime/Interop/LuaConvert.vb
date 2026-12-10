Option Strict On
Imports System.Globalization
Imports System.Reflection

Namespace Runtime.Interop

    ''' <summary>
    ''' Value conversion at the Lua/CLR boundary. Lua values carry their own type tag,
    ''' so every conversion is driven by the CLR target type (especially for overloads).
    ''' </summary>
    Friend Module LuaConvert

        ' ======================================================== CLR -> Lua

        Friend Function ToLua(state As LuaState, value As Object) As LuaValue
            If value Is Nothing OrElse value Is DBNull.Value Then Return LuaValue.Nil

            If TypeOf value Is LuaValue Then Return DirectCast(value, LuaValue)
            If TypeOf value Is LuaString Then Return LuaValue.FromString(DirectCast(value, LuaString))
            If TypeOf value Is LuaTable Then Return LuaValue.FromTable(DirectCast(value, LuaTable))
            If TypeOf value Is ILuaCallable Then Return LuaValue.FromCallable(DirectCast(value, ILuaCallable))
            If TypeOf value Is LuaUserData Then Return LuaValue.FromUserData(DirectCast(value, LuaUserData))
            If TypeOf value Is LuaThread Then Return LuaValue.FromThread(DirectCast(value, LuaThread))

            Dim t As Type = value.GetType()

            If t Is GetType(String) Then Return LuaValue.FromString(DirectCast(value, String))
            If t Is GetType(Char) Then Return LuaValue.FromString(DirectCast(value, Char).ToString())
            If t Is GetType(Boolean) Then Return LuaValue.FromBoolean(DirectCast(value, Boolean))

            Select Case Type.GetTypeCode(t)
                Case TypeCode.SByte, TypeCode.Byte, TypeCode.Int16, TypeCode.UInt16,
                     TypeCode.Int32, TypeCode.UInt32, TypeCode.Int64
                    Return LuaValue.FromInteger(Convert.ToInt64(value, CultureInfo.InvariantCulture))
                Case TypeCode.UInt64
                    Dim number As ULong = DirectCast(value, ULong)
                    If number <= ULong.Parse(Long.MaxValue.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) Then
                        Return LuaValue.FromInteger(CLng(number))
                    End If
                    Return LuaValue.FromNumber(CDbl(number))
                Case TypeCode.Single, TypeCode.Double, TypeCode.Decimal
                    Return LuaValue.FromNumber(Convert.ToDouble(value, CultureInfo.InvariantCulture))
            End Select

            If t.IsEnum Then
                Dim name As String = [Enum].GetName(t, value)
                If Not String.IsNullOrEmpty(name) Then Return LuaValue.FromString(name)
                Return LuaValue.FromString(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture))
            End If

            If t Is GetType(Guid) OrElse t Is GetType(DateTime) OrElse t Is GetType(DateTimeOffset) Then
                Return LuaValue.FromString(Convert.ToString(value, CultureInfo.InvariantCulture))
            End If

            If TypeOf value Is Task Then Return TaskToLua(state, DirectCast(value, Task))
            If t Is GetType(Type) Then Return LuaInterop.WrapType(DirectCast(value, Type))
            If IsDelegate(t) Then Return LuaInterop.WrapDelegate(state, DirectCast(value, [Delegate]))

            If TypeOf value Is IDictionary Then
                Dim table As New LuaTable()
                For Each entry As DictionaryEntry In DirectCast(value, IDictionary)
                    table.RawSet(ToLua(state, entry.Key), ToLua(state, entry.Value))
                Next
                Return LuaValue.FromTable(table)
            End If

            Dim sequence = TryCast(value, IEnumerable)
            If sequence IsNot Nothing AndAlso ShouldConvertToTable(t) Then
                Dim table As New LuaTable()
                Dim index As Long = 1L
                For Each item As Object In sequence
                    table.RawSet(LuaValue.FromInteger(index), ToLua(state, item))
                    index += 1L
                Next
                Return LuaValue.FromTable(table)
            End If

            Return LuaInterop.WrapObject(state, value)
        End Function

        ''' <summary>
        ''' Whether a CLR value that implements <see cref="IEnumerable"/> should be materialised into a
        ''' Lua table instead of being exposed as an object proxy.
        ''' </summary>
        ''' <remarks>
        ''' <para>
        ''' Only BCL collections (arrays and <c>System.*</c> sequences, e.g. <c>List(Of T)</c>,
        ''' LINQ iterators) are converted. Application domain objects that merely happen to implement
        ''' <see cref="IEnumerable"/> — the standard library's <c>NumericTable</c>, graph objects,
        ''' model classes — stay an opaque proxy, because a script that receives a plain copy of such
        ''' an object can never pass it back to the library api (the api expects the real instance).
        ''' </para>
        ''' </remarks>
        Private Function ShouldConvertToTable(t As Type) As Boolean
            If t Is GetType(String) Then Return False
            If t.IsArray Then Return True

            Dim scope As String = If(t.Namespace, "")

            Return scope.StartsWith("System.", StringComparison.Ordinal)
        End Function

        Private Function TaskToLua(state As LuaState, task As Task) As LuaValue
            Dim completed As Boolean
            Try
                completed = task.Wait(LuaInterop.TaskWaitTimeoutMs)
            Catch ex As AggregateException
                completed = True
            Catch ex As Exception
                completed = True
            End Try

            If Not completed Then
                Throw [Error](New TimeoutException(
                    "Task did not complete within " & LuaInterop.TaskWaitTimeoutMs.ToString(CultureInfo.InvariantCulture) & "ms"))
            End If
            If task.IsCanceled Then Throw [Error](New OperationCanceledException("Task was canceled"))
            If task.IsFaulted Then Throw [Error](UnwrapAggregate(task.Exception))

            Dim current As Type = task.GetType()
            While current IsNot Nothing
                If current.IsGenericType AndAlso
                   String.Equals(current.GetGenericTypeDefinition().FullName,
                                 "System.Threading.Tasks.Task`1", StringComparison.Ordinal) Then
                    Dim resultProperty As PropertyInfo = current.GetProperty("Result")
                    If resultProperty IsNot Nothing Then Return ToLua(state, resultProperty.GetValue(task, Nothing))
                    Exit While
                End If
                current = current.BaseType
            End While
            Return LuaValue.Nil
        End Function

        ' ======================================================== Lua -> CLR

        Friend Function ToClr(state As LuaState, value As LuaValue, target As Type) As Object
            If target Is Nothing Then Throw [Error](New ArgumentNullException(NameOf(target)))
            If target Is GetType(LuaValue) Then Return value

            ' Lua-native values are unwrapped before the general target-type switch.
            If target Is GetType(LuaString) Then
                If value.IsString Then Return value.AsString
                Throw CannotConvert(value, target)
            End If
            If target Is GetType(LuaTable) Then
                If value.Kind = LuaValueKind.TableValue Then Return value.AsTable
                Throw CannotConvert(value, target)
            End If
            If target Is GetType(ILuaCallable) Then
                If value.Kind = LuaValueKind.FunctionValue Then Return value.AsCallable
                Throw CannotConvert(value, target)
            End If

            Dim userData As LuaUserData = Nothing
            If value.Kind = LuaValueKind.UserDataValue Then userData = value.AsUserData

            If TypeOf userData Is LuaRawValue Then
                Dim raw As Object = DirectCast(userData, LuaRawValue).Unwrap()
                If raw Is Nothing OrElse target.IsInstanceOfType(raw) Then Return raw
                Return ToClr(state, ToLua(state, raw), target)
            End If

            If TypeOf userData Is LuaType Then
                Dim represented As Type = DirectCast(userData, LuaType).UnderlyingType
                If target.IsInstanceOfType(represented) Then Return represented
                Throw CannotConvert(value, target)
            End If

            If TypeOf userData Is LuaDelegate Then
                Dim managed As [Delegate] = DirectCast(userData, LuaDelegate).ManagedDelegate
                If managed IsNot Nothing AndAlso target.IsInstanceOfType(managed) Then Return managed
                Throw CannotConvert(value, target)
            End If

            If TypeOf userData Is LuaObject Then
                Dim proxy As LuaObject = DirectCast(userData, LuaObject)
                If proxy.Target Is Nothing OrElse target.IsInstanceOfType(proxy.Target) Then Return proxy.Target
                Return ToClr(state, ToLua(state, proxy.Target), target)
            End If

            If userData IsNot Nothing AndAlso target.IsInstanceOfType(userData) Then Return userData

            Dim underlying As Type = Nullable.GetUnderlyingType(target)
            If underlying IsNot Nothing Then
                If value.IsNil Then Return Nothing
                Return ToClr(state, value, underlying)
            End If

            If IsDelegate(target) Then
                If value.Kind = LuaValueKind.FunctionValue Then
                    Dim proxy As LuaDelegate = LuaDelegate.FromCallable(state, value.AsCallable, target)
                    Return proxy.ManagedDelegate
                End If
                Throw CannotConvert(value, target)
            End If

            If target Is GetType(Object) Then Return Unwrap(state, value)
            If value.IsNil Then
                If Not target.IsValueType Then Return Nothing
                Throw CannotConvert(value, target)
            End If

            If target Is GetType(String) Then Return LuaText(value)
            If target Is GetType(Boolean) Then Return value.Truthy()
            If target Is GetType(Char) Then
                Dim text As String = LuaText(value)
                If text.Length = 0 Then Return ChrW(0)
                Return text(0)
            End If
            If target.IsEnum Then Return ToEnum(value, target)
            If target Is GetType(Guid) Then
                Try
                    Return Guid.Parse(LuaText(value))
                Catch ex As Exception
                    Throw CannotConvert(value, target)
                End Try
            End If
            If target Is GetType(DateTime) Then Return ToDate(value)
            If target Is GetType(DateTimeOffset) Then Return New DateTimeOffset(ToDate(value), TimeSpan.Zero)
            If IsNumericType(target) Then Return ToNumber(value, target)

            If target.IsArray Then Return ToArray(state, value, target)
            If target.IsGenericType AndAlso
               String.Equals(target.GetGenericTypeDefinition().FullName,
                             "System.Collections.Generic.List`1", StringComparison.Ordinal) Then
                Return ToList(state, value, target, target.GetGenericArguments()(0))
            End If

            Dim sequenceElement As Type = SequenceElementType(target)
            If sequenceElement IsNot Nothing Then
                Dim listType As Type = GetType(List(Of )).MakeGenericType(sequenceElement)
                Return ToList(state, value, listType, sequenceElement)
            End If

            Dim dictTypes As Type() = DictionaryTypes(target)
            If dictTypes IsNot Nothing Then
                Return ToDictionary(state, value, target, dictTypes(0), dictTypes(1))
            End If
            If target Is GetType(IDictionary) OrElse target Is GetType(Hashtable) Then
                Dim table As Hashtable = New Hashtable()
                If value.Kind <> LuaValueKind.TableValue Then Throw CannotConvert(value, target)
                For Each pair As KeyValuePair(Of LuaValue, LuaValue) In value.AsTable.Pairs()
                    table(Unwrap(state, pair.Key)) = Unwrap(state, pair.Value)
                Next
                Return table
            End If
            If target Is GetType(IEnumerable) Then Return ToList(state, value, GetType(List(Of Object)), GetType(Object))

            Dim native As Object = Unwrap(state, value)
            If native IsNot Nothing AndAlso target.IsInstanceOfType(native) Then Return native
            Throw CannotConvert(value, target)
        End Function

        Private Function ToEnum(value As LuaValue, target As Type) As Object
            Try
                If value.IsString Then Return [Enum].Parse(target, value.AsString.Text, True)
                Dim nativeType As Type = [Enum].GetUnderlyingType(target)
                Dim number As Object = ToNumber(value, nativeType)
                Return [Enum].ToObject(target, number)
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw CannotConvert(value, target)
            End Try
        End Function

        Private Function ToDate(value As LuaValue) As Date
            If value.IsNumber Then Return Date.FromOADate(value.AsDouble)
            Dim parsed As Date
            If Date.TryParse(LuaText(value), CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then Return parsed
            Throw New FormatException("cannot convert '" & LuaText(value) & "' to a Date")
        End Function

        Private Function ToNumber(value As LuaValue, target As Type) As Object
            Try
                If value.Kind = LuaValueKind.Int AndAlso IsIntegralType(target) Then
                    Return Convert.ChangeType(value.AsInteger, target, CultureInfo.InvariantCulture)
                End If
                Return Convert.ChangeType(value.AsDouble, target, CultureInfo.InvariantCulture)
            Catch ex As Exception
                Throw CannotConvert(value, target)
            End Try
        End Function

        Private Function ToArray(state As LuaState, value As LuaValue, target As Type) As Object
            If target.GetArrayRank() <> 1 Then Throw CannotConvert(value, target)
            Dim elementType As Type = target.GetElementType()
            Dim items As List(Of LuaValue) = LuaElements(state, value)
            Dim array As Array = Array.CreateInstance(elementType, items.Count)
            For i As Integer = 0 To items.Count - 1
                array.SetValue(ToClr(state, items(i), elementType), i)
            Next
            Return array
        End Function

        Private Function ToList(state As LuaState, value As LuaValue, listType As Type, elementType As Type) As Object
            Dim list As Object = Activator.CreateInstance(listType)
            Dim add As MethodInfo = listType.GetMethod("Add")
            If add Is Nothing Then Throw CannotConvert(value, listType)
            For Each item As LuaValue In LuaElements(state, value)
                add.Invoke(list, New Object() {ToClr(state, item, elementType)})
            Next
            Return list
        End Function

        Private Function ToDictionary(state As LuaState, value As LuaValue, dictionaryType As Type,
                                      keyType As Type, valueType As Type) As Object
            If value.Kind <> LuaValueKind.TableValue Then Throw CannotConvert(value, dictionaryType)
            Dim dictionary As Object = Activator.CreateInstance(dictionaryType)
            Dim add As MethodInfo = dictionaryType.GetMethod("Add")
            If add Is Nothing Then Throw CannotConvert(value, dictionaryType)
            For Each pair As KeyValuePair(Of LuaValue, LuaValue) In value.AsTable.Pairs()
                Dim key As Object = ToClr(state, pair.Key, keyType)
                Dim item As Object = ToClr(state, pair.Value, valueType)
                add.Invoke(dictionary, New Object() {key, item})
            Next
            Return dictionary
        End Function

        ''' <summary>Elements of a Lua table or a wrapped CLR sequence, in Lua order.</summary>
        Friend Function LuaElements(state As LuaState, value As LuaValue) As List(Of LuaValue)
            Dim result As New List(Of LuaValue)()
            If value.Kind = LuaValueKind.TableValue Then
                Dim length As Long = value.AsTable.Length()
                For i As Long = 1 To length
                    result.Add(value.AsTable.RawGet(LuaValue.FromInteger(i)))
                Next
                Return result
            End If
            If value.Kind = LuaValueKind.UserDataValue AndAlso TypeOf value.AsUserData Is LuaObject Then
                Dim target As Object = DirectCast(value.AsUserData, LuaObject).Target
                Dim sequence = TryCast(target, IEnumerable)
                If sequence IsNot Nothing Then
                    For Each item As Object In sequence
                        result.Add(ToLua(state, item))
                    Next
                End If
            End If
            Return result
        End Function

        ' ======================================================== overload scoring

        ''' <summary>
        ''' Cost of converting a Lua value to a target type: 0 exact, 1 widening/parsed,
        ''' 2 stringified, 3 nil-family, -1 impossible.
        ''' </summary>
        Friend Function ConvertScore(state As LuaState, value As LuaValue, target As Type) As Integer
            If target Is Nothing Then Return -1
            If target Is GetType(LuaValue) Then Return 0

            Dim userData As LuaUserData = Nothing
            If value.Kind = LuaValueKind.UserDataValue Then userData = value.AsUserData

            If TypeOf userData Is LuaType Then
                Return If(target.IsInstanceOfType(DirectCast(userData, LuaType).UnderlyingType), 0, -1)
            End If
            If TypeOf userData Is LuaDelegate Then
                Dim managed As [Delegate] = DirectCast(userData, LuaDelegate).ManagedDelegate
                Return If(managed IsNot Nothing AndAlso target.IsInstanceOfType(managed), 0, -1)
            End If
            If TypeOf userData Is LuaObject Then
                Dim raw As Object = DirectCast(userData, LuaObject).Target
                If raw IsNot Nothing AndAlso target.IsInstanceOfType(raw) Then Return 0
            End If
            If TypeOf userData Is LuaRawValue Then
                Dim raw As Object = DirectCast(userData, LuaRawValue).Unwrap()
                If raw Is Nothing Then Return If(target.IsValueType, -1, 3)
                If target.IsInstanceOfType(raw) Then Return 0
            End If

            If target Is GetType(Object) Then Return 0

            Dim underlying As Type = Nullable.GetUnderlyingType(target)
            If underlying IsNot Nothing Then
                If value.IsNil Then Return 3
                Return ConvertScore(state, value, underlying)
            End If

            If IsDelegate(target) Then
                If value.Kind = LuaValueKind.FunctionValue Then Return 1
                Return -1
            End If

            If value.IsNil Then Return If(target.IsValueType, -1, 3)
            If target Is GetType(LuaString) Then Return If(value.IsString, 0, 2)
            If target Is GetType(LuaTable) Then Return If(value.Kind = LuaValueKind.TableValue, 0, -1)
            If target Is GetType(ILuaCallable) Then Return If(value.Kind = LuaValueKind.FunctionValue, 0, -1)

            If target Is GetType(String) Then Return If(value.IsString, 0, If(value.IsNil, 3, 2))
            If target Is GetType(Boolean) Then
                If value.Kind = LuaValueKind.Bool Then Return 0
                Return If(value.IsNumber, 1, 2)
            End If
            If target Is GetType(Char) Then Return If(value.IsString, 1, -1)
            If target.IsEnum Then Return If(value.IsString OrElse value.IsNumber, 1, -1)
            If target Is GetType(Guid) Then Return If(value.IsString, 1, -1)
            If target Is GetType(DateTime) OrElse target Is GetType(DateTimeOffset) Then
                Return If(value.IsString OrElse value.IsNumber, 1, -1)
            End If
            If IsNumericType(target) Then
                If value.IsInteger Then Return If(IsIntegralType(target), 0, 1)
                If value.Kind = LuaValueKind.Float Then Return If(IsIntegralType(target), 1, 0)
                If value.Kind = LuaValueKind.Bool Then Return 1
                Return If(value.IsString, 2, -1)
            End If
            If target.IsArray OrElse SequenceElementType(target) IsNot Nothing OrElse
               DictionaryTypes(target) IsNot Nothing OrElse target Is GetType(IDictionary) Then
                If value.Kind = LuaValueKind.TableValue Then Return 1
                If value.Kind = LuaValueKind.UserDataValue Then Return 1
                Return -1
            End If

            Dim native As Object = Nothing
            Try
                native = Unwrap(state, value)
            Catch ex As Exception
                Return -1
            End Try
            If native IsNot Nothing AndAlso target.IsInstanceOfType(native) Then Return 0
            Return -1
        End Function

        Friend Function DefaultValue(target As Type) As Object
            If target Is Nothing Then Return Nothing
            If target.IsValueType Then Return Activator.CreateInstance(target)
            Return Nothing
        End Function

        Friend Function IsDelegate(t As Type) As Boolean
            Return t IsNot Nothing AndAlso GetType(System.[Delegate]).IsAssignableFrom(t)
        End Function

        Friend Function IsNumericType(t As Type) As Boolean
            If t Is Nothing Then Return False
            Select Case Type.GetTypeCode(t)
                Case TypeCode.SByte, TypeCode.Byte, TypeCode.Int16, TypeCode.UInt16,
                     TypeCode.Int32, TypeCode.UInt32, TypeCode.Int64, TypeCode.UInt64,
                     TypeCode.Single, TypeCode.Double, TypeCode.Decimal
                    Return True
            End Select
            Return False
        End Function

        Private Function IsIntegralType(t As Type) As Boolean
            Select Case Type.GetTypeCode(t)
                Case TypeCode.SByte, TypeCode.Byte, TypeCode.Int16, TypeCode.UInt16,
                     TypeCode.Int32, TypeCode.UInt32, TypeCode.Int64, TypeCode.UInt64
                    Return True
            End Select
            Return False
        End Function

        ''' <summary>Element type of the generic sequence interfaces a List(Of T) satisfies.</summary>
        Friend Function SequenceElementType(t As Type) As Type
            If t Is Nothing OrElse Not t.IsGenericType Then Return Nothing
            Select Case t.GetGenericTypeDefinition().FullName
                Case "System.Collections.Generic.IEnumerable`1",
                     "System.Collections.Generic.ICollection`1",
                     "System.Collections.Generic.IList`1",
                     "System.Collections.Generic.IReadOnlyCollection`1",
                     "System.Collections.Generic.IReadOnlyList`1"
                    Return t.GetGenericArguments()(0)
                Case Else
                    Return Nothing
            End Select
        End Function

        Private Function DictionaryTypes(t As Type) As Type()
            If t Is Nothing OrElse Not t.IsGenericType Then Return Nothing
            Select Case t.GetGenericTypeDefinition().FullName
                Case "System.Collections.Generic.IDictionary`2",
                     "System.Collections.Generic.Dictionary`2"
                    Dim args As Type() = t.GetGenericArguments()
                    Return New Type() {args(0), args(1)}
                Case Else
                    Return Nothing
            End Select
        End Function

        Friend Function HasParamArray(parameter As ParameterInfo) As Boolean
            Return parameter IsNot Nothing AndAlso parameter.GetCustomAttributes(GetType(ParamArrayAttribute), False).Length > 0
        End Function

        Friend Function Signature(member As MethodBase) As String
            Dim parameters As ParameterInfo() = member.GetParameters()
            Dim parts(parameters.Length - 1) As String
            For i As Integer = 0 To parameters.Length - 1
                parts(i) = parameters(i).ParameterType.Name
            Next
            Dim name As String = member.Name
            If TypeOf member Is ConstructorInfo Then name = "new " & member.DeclaringType.Name
            Return name & "(" & String.Join(", ", parts) & ")"
        End Function

        ' ======================================================== errors

        ''' <summary>Build the Lua error table shared by every CLR boundary.</summary>
        Friend Function ErrorValue(ex As Exception) As LuaValue
            Dim original As Exception = UnwrapInvocation(ex)
            If original Is Nothing Then original = New Exception("unknown CLR error")

            Dim table As New LuaTable()
            table.RawSet(LuaValue.FromString("message"), LuaValue.FromString(original.Message))
            table.RawSet(LuaValue.FromString("name"), LuaValue.FromString(original.GetType().Name))
            table.RawSet(LuaValue.FromString("type"), LuaValue.FromString(original.GetType().FullName))
            table.RawSet(LuaValue.FromString("stackTrace"), LuaValue.FromString(If(original.StackTrace, "")))
            Dim wrapped As LuaValue = LuaValue.FromUserData(New LuaRawValue(original))
            table.RawSet(LuaValue.FromString("original"), wrapped)
            table.RawSet(LuaValue.FromString("clrException"), wrapped)
            table.RawSet(LuaValue.FromString("__tostring"),
                         LuaValue.FromNative("__tostring",
                            Function(state As LuaState, args As LuaValue()) As LuaValue()
                                Return LuaValue.FromString(original.GetType().Name & ": " & original.Message)
                            End Function))
            Return LuaValue.FromTable(table)
        End Function

        ''' <summary>Normalise a reflection failure into a LuaError that keeps the CLR exception.</summary>
        Friend Function [Error](ex As Exception) As LuaError
            Dim original As Exception = UnwrapInvocation(ex)
            If TypeOf original Is LuaError Then Return DirectCast(original, LuaError)
            If original Is Nothing Then original = New Exception("unknown CLR error")
            Dim result As New LuaError(ErrorValue(original), original.Message, original)
            result.Traceback = If(original.StackTrace, "")
            Return result
        End Function

        Friend Function NoOverload(name As String, candidates As List(Of MethodBase),
                                   arguments As LuaValue()) As LuaError
            Dim message As New System.Text.StringBuilder()
            message.Append("no overload of '").Append(name).Append("' matches ").
                    Append(arguments.Length.ToString(CultureInfo.InvariantCulture)).Append(" argument(s)")
            For Each candidate In candidates
                message.Append(vbLf).Append("  ").Append(Signature(candidate))
            Next
            Return LuaError.FromMessage(message.ToString())
        End Function

        Friend Function UnwrapInvocation(ex As Exception) As Exception
            Dim current As Exception = ex
            While TypeOf current Is TargetInvocationException AndAlso current.InnerException IsNot Nothing
                current = current.InnerException
            End While
            Return current
        End Function

        Friend Function UnwrapAggregate(ex As AggregateException) As Exception
            If ex Is Nothing Then Return New Exception("task failed")
            Dim flat As AggregateException = ex.Flatten()
            If flat.InnerExceptions.Count > 0 Then Return flat.InnerExceptions(0)
            Return ex
        End Function

        ''' <summary>Recover the CLR exception stored in a Lua error table.</summary>
        Friend Function OriginalException(value As LuaValue) As Exception
            If value.Kind = LuaValueKind.UserDataValue AndAlso TypeOf value.AsUserData Is LuaRawValue Then
                Return TryCast(DirectCast(value.AsUserData, LuaRawValue).Unwrap(), Exception)
            End If
            If value.Kind <> LuaValueKind.TableValue OrElse value.AsTable Is Nothing Then Return Nothing

            Dim field As LuaValue = value.AsTable.RawGet(LuaValue.FromString("original"))
            If field.IsNil Then field = value.AsTable.RawGet(LuaValue.FromString("clrException"))
            If field.Kind = LuaValueKind.UserDataValue AndAlso TypeOf field.AsUserData Is LuaRawValue Then
                Return TryCast(DirectCast(field.AsUserData, LuaRawValue).Unwrap(), Exception)
            End If
            Return Nothing
        End Function

        Friend Function ToHostException(ex As Exception) As Exception
            If TypeOf ex Is LuaError Then
                Dim errorValue As LuaError = DirectCast(ex, LuaError)
                Dim original As Exception = OriginalException(errorValue.Value)
                If original IsNot Nothing Then Return original
                Return errorValue.InnerException
            End If
            Return UnwrapInvocation(ex)
        End Function

        ''' <summary>Host-side view of a Lua value (CLR proxies yield their target).</summary>
        Friend Function Unwrap(state As LuaState, value As LuaValue) As Object
            Select Case value.Kind
                Case LuaValueKind.Nil
                    Return Nothing
                Case LuaValueKind.Bool
                    Return value.AsBoolean
                Case LuaValueKind.Int
                    Return value.AsInteger
                Case LuaValueKind.Float
                    Return value.AsDouble
                Case LuaValueKind.Str
                    Return If(value.AsString, LuaString.FromText("")).Text
                Case LuaValueKind.TableValue
                    Return value.AsTable
                Case LuaValueKind.FunctionValue
                    Return value.AsCallable
                Case LuaValueKind.ThreadValue
                    Return value.AsThread
                Case LuaValueKind.UserDataValue
                    If value.AsUserData IsNot Nothing Then Return value.AsUserData.Unwrap()
                    Return Nothing
                Case Else
                    Return Nothing
            End Select
        End Function

        Private Function LuaText(value As LuaValue) As String
            If value.IsString Then Return value.AsString.Text
            If value.IsNumber Then
                If value.Kind = LuaValueKind.Int Then Return value.AsInteger.ToString(CultureInfo.InvariantCulture)
                Return value.AsDouble.ToString("R", CultureInfo.InvariantCulture)
            End If
            If value.Kind = LuaValueKind.Bool Then Return If(value.AsBoolean, "true", "false")
            Return value.ToString()
        End Function

        Private Function CannotConvert(value As LuaValue, target As Type) As LuaError
            Return LuaError.FromMessage("cannot convert " & RuntimeHelpers.TypeName(value) & " to " & target.Name)
        End Function

    End Module

End Namespace
