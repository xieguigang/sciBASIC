Option Strict On

Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq.Expressions
Imports System.Reflection
Imports Lua.Runtime

Namespace Runtime.Interop

    ''' <summary>Base class for every CLR proxy: installs the shared proxy metatable.</summary>
    Public MustInherit Class LuaClrUserData
        Inherits LuaUserData

        Friend ReadOnly State As LuaState
        Private m_userValue As LuaValue = LuaValue.Nil

        Friend Sub New(state As LuaState)
            Me.State = state
            Call LuaInterop.AttachMetatable(Me)
        End Sub

        Friend Overridable Function GetValue(key As LuaValue) As LuaValue
            If key.IsString Then Return GetMember(key.AsString.Text)
            Return LuaValue.Nil
        End Function

        Friend Overridable Sub SetValue(key As LuaValue, value As LuaValue)
            If key.IsString Then SetMember(key.AsString.Text, value)
        End Sub

        Public Overrides Function GetUserValue() As LuaValue
            Return m_userValue
        End Function

        Public Overrides Sub SetUserValue(value As LuaValue)
            m_userValue = value
        End Sub

    End Class

    ''' <summary>A .NET instance exposed to Lua through reflection.</summary>
    Public NotInheritable Class LuaObject
        Inherits LuaClrUserData

        ''' <summary>The wrapped instance (never Nothing).</summary>
        Public ReadOnly Property Target As Object
        ''' <summary>Runtime type of <see cref="Target"/>.</summary>
        Public ReadOnly Property TargetType As Type

        Private ReadOnly m_boundMethods As New Dictionary(Of String, LuaBoundMethod)(StringComparer.Ordinal)

        Friend Sub New(state As LuaState, target As Object)
            MyBase.New(state)
            Me.Target = target
            Me.TargetType = target.GetType()
        End Sub

        ''' <summary>Cached bound method for one member name.</summary>
        Friend Function BoundMethod(name As String) As LuaBoundMethod
            SyncLock m_boundMethods
                Dim method As LuaBoundMethod = Nothing
                If m_boundMethods.TryGetValue(name, method) Then Return method
                method = New LuaBoundMethod(State, Me, name)
                m_boundMethods(name) = method
                Return method
            End SyncLock
        End Function

        Public Overrides Function GetMember(name As String) As LuaValue
            If String.IsNullOrEmpty(name) Then Return LuaValue.Nil
            Dim members As LuaMemberSet = LuaMembers.InstanceSet(TargetType)

            Dim [property] As PropertyInfo = Nothing
            If members.Properties.TryGetValue(name, [property]) Then
                If Not [property].CanRead Then Throw LuaError.FromMessage("property '" & name & "' is write-only")
                Return LuaReflect.ReadProperty(State, [property], Target)
            End If

            Dim field As FieldInfo = Nothing
            If members.Fields.TryGetValue(name, field) Then Return LuaReflect.ReadField(State, field, Target)

            If members.Methods.ContainsKey(name) Then Return LuaValue.FromUserData(BoundMethod(name))

            Select Case name
                Case "type"
                    Return LuaValue.FromString(TargetType.FullName)
                Case "toString"
                    Return LuaValue.FromNative("toString",
                        Function(host As LuaState, args As LuaValue()) As LuaValue()
                            Return LuaHelpers.One(LuaValue.FromString(If(Target.ToString(), "")))
                        End Function)
                Case "length", "count"
                    Dim length As Integer = 0
                    If TryGetLength(length) Then Return LuaValue.FromInteger(CLng(length))
            End Select
            Return LuaValue.Nil
        End Function

        Public Overrides Sub SetMember(name As String, value As LuaValue)
            If String.IsNullOrEmpty(name) Then Return
            Dim members As LuaMemberSet = LuaMembers.InstanceSet(TargetType)

            Dim [property] As PropertyInfo = Nothing
            If members.Properties.TryGetValue(name, [property]) Then
                If Not [property].CanWrite Then Throw LuaError.FromMessage("property '" & name & "' is read-only")
                LuaReflect.WriteProperty(State, [property], Target, value)
                Return
            End If

            Dim field As FieldInfo = Nothing
            If members.Fields.TryGetValue(name, field) Then
                If field.IsInitOnly OrElse field.IsLiteral Then Throw LuaError.FromMessage("field '" & name & "' is read-only")
                LuaReflect.WriteField(State, field, Target, value)
                Return
            End If

            If members.Methods.ContainsKey(name) Then Throw LuaError.FromMessage("cannot assign to method '" & name & "'")
            Throw LuaError.FromMessage("type " & TargetType.Name & " has no member '" & name & "'")
        End Sub

        Friend Overrides Function GetValue(key As LuaValue) As LuaValue
            If key.IsString Then
                Dim text As String = key.AsString.Text
                Dim numeric As Integer
                If Integer.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, numeric) Then
                    Return ReadIndex(LuaValue.FromInteger(CLng(numeric)))
                End If
                Return GetMember(text)
            End If
            Return ReadIndex(key)
        End Function

        Friend Overrides Sub SetValue(key As LuaValue, value As LuaValue)
            If key.IsString Then
                Dim text As String = key.AsString.Text
                Dim numeric As Integer
                If Integer.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, numeric) Then
                    WriteIndex(LuaValue.FromInteger(CLng(numeric)), value)
                Else
                    SetMember(text, value)
                End If
                Return
            End If
            WriteIndex(key, value)
        End Sub

        Private Function ReadIndex(key As LuaValue) As LuaValue
            Dim index As Integer
            If TryArrayIndex(key, index) Then
                If TypeOf Target Is Array OrElse TypeOf Target Is IList Then Return ReadIndex(index)
            End If

            Dim array As Array = TryCast(Target, Array)
            If array IsNot Nothing Then
                If index < 0 OrElse index >= array.Length Then Return LuaValue.Nil
                Return LuaReflect.ToLua(State, array.GetValue(index))
            End If

            Dim list As IList = TryCast(Target, IList)
            If list IsNot Nothing Then
                If index < 0 OrElse index >= list.Count Then Return LuaValue.Nil
                Return LuaReflect.ToLua(State, list(index))
            End If

            Dim convertedKey As Object = Nothing
            Dim indexer As PropertyInfo = LuaMembers.ResolveIndexer(LuaMembers.InstanceSet(TargetType).Indexers, State, key, convertedKey)
            If indexer IsNot Nothing AndAlso indexer.CanRead Then
                Return LuaReflect.ReadIndexer(State, indexer, Target, convertedKey)
            End If

            Dim dictionary As IDictionary = TryCast(Target, IDictionary)
            If dictionary IsNot Nothing Then
                Dim nativeKey As Object = LuaConvert.Unwrap(State, key)
                If nativeKey IsNot Nothing AndAlso dictionary.Contains(nativeKey) Then
                    Return LuaReflect.ToLua(State, dictionary(nativeKey))
                End If
            End If
            Return LuaValue.Nil
        End Function

        Private Function ReadIndex(index As Integer) As LuaValue
            Dim array As Array = TryCast(Target, Array)
            If array IsNot Nothing Then
                If index < 0 OrElse index >= array.Length Then Return LuaValue.Nil
                Return LuaReflect.ToLua(State, array.GetValue(index))
            End If
            Dim list As IList = TryCast(Target, IList)
            If list IsNot Nothing Then
                If index < 0 OrElse index >= list.Count Then Return LuaValue.Nil
                Return LuaReflect.ToLua(State, list(index))
            End If
            Return LuaValue.Nil
        End Function

        Private Sub WriteIndex(index As Integer, value As LuaValue)
            Dim array As Array = TryCast(Target, Array)
            If array IsNot Nothing Then
                If index < 0 OrElse index >= array.Length Then Throw LuaError.FromMessage("array index out of range")
                Dim elementType As Type = array.GetType().GetElementType()
                array.SetValue(LuaConvert.ToClr(State, value, elementType), index)
                Return
            End If
            Dim list As IList = TryCast(Target, IList)
            If list IsNot Nothing Then
                If index < 0 OrElse index >= list.Count Then Throw LuaError.FromMessage("list index out of range")
                Dim itemType As Type = If(list(index) Is Nothing, GetType(Object), list(index).GetType())
                list(index) = LuaConvert.ToClr(State, value, itemType)
                Return
            End If
            Throw LuaError.FromMessage(TargetType.Name & " does not support indexed assignment")
        End Sub

        Private Sub WriteIndex(key As LuaValue, value As LuaValue)
            Dim positional As Integer
            If TryArrayIndex(key, positional) AndAlso (TypeOf Target Is Array OrElse TypeOf Target Is IList) Then
                WriteIndex(positional, value)
                Return
            End If

            Dim convertedKey As Object = Nothing
            Dim indexer As PropertyInfo = LuaMembers.ResolveIndexer(LuaMembers.InstanceSet(TargetType).Indexers, State, key, convertedKey)
            If indexer IsNot Nothing AndAlso indexer.CanWrite Then
                LuaReflect.WriteIndexer(State, indexer, Target, convertedKey, value)
                Return
            End If
            Dim dictionary As IDictionary = TryCast(Target, IDictionary)
            If dictionary IsNot Nothing Then
                dictionary(LuaConvert.Unwrap(State, key)) = LuaConvert.Unwrap(State, value)
                Return
            End If
            Throw LuaError.FromMessage(TargetType.Name & " does not support indexed assignment")
        End Sub

        Private Function TryArrayIndex(key As LuaValue, ByRef index As Integer) As Boolean
            If key.Kind <> LuaValueKind.Int AndAlso key.Kind <> LuaValueKind.Float Then Return False
            Dim number As Double = key.AsDouble
            If Double.IsNaN(number) OrElse Double.IsInfinity(number) Then Return False
            If number < Integer.MinValue OrElse number > Integer.MaxValue Then Return False
            index = CInt(Math.Floor(number))
            Return True
        End Function

        Private Function TryGetLength(ByRef length As Integer) As Boolean
            Dim array As Array = TryCast(Target, Array)
            If array IsNot Nothing Then
                length = array.Length
                Return True
            End If
            Dim collection As ICollection = TryCast(Target, ICollection)
            If collection IsNot Nothing Then
                length = collection.Count
                Return True
            End If
            Return False
        End Function

        Public Overrides Function TryInvoke(state As LuaState, arguments As LuaValue(), ByRef result As LuaValue()) As Boolean
            Dim managed As [Delegate] = TryCast(Target, [Delegate])
            If managed Is Nothing Then Return False
            result = LuaHelpers.One(LuaDelegate.InvokeManaged(state, managed, arguments))
            Return True
        End Function

        Public Overrides Function RawLength() As Long
            Dim length As Integer = 0
            If TryGetLength(length) Then Return CLng(length)
            Return 0L
        End Function

        Public Overrides Function DisplayString() As String
            Return If(Target.ToString(), TargetType.Name)
        End Function

        Public Overrides Function IdentityEquals(other As LuaUserData) As Boolean
            Dim proxy As LuaObject = TryCast(other, LuaObject)
            If proxy Is Nothing Then Return False
            If TargetType.IsValueType Then Return Object.Equals(Target, proxy.Target)
            Return Object.ReferenceEquals(Target, proxy.Target)
        End Function

        Public Overrides Function Unwrap() As Object
            Return Target
        End Function

    End Class

    ''' <summary>A .NET <see cref="Type"/> exposed to Lua: static members and constructors.</summary>
    Public NotInheritable Class LuaType
        Inherits LuaClrUserData

        ''' <summary>The exposed type.</summary>
        Public ReadOnly Property UnderlyingType As Type

        Friend Sub New(state As LuaState, underlyingType As Type)
            MyBase.New(state)
            Me.UnderlyingType = underlyingType
        End Sub

        Public Overrides Function GetMember(name As String) As LuaValue
            If String.IsNullOrEmpty(name) Then Return LuaValue.Nil
            Dim members As LuaMemberSet = LuaMembers.StaticSet(UnderlyingType)

            Dim [property] As PropertyInfo = Nothing
            If members.Properties.TryGetValue(name, [property]) Then
                If Not [property].CanRead Then Throw LuaError.FromMessage("static property '" & name & "' is write-only")
                Return LuaReflect.ReadProperty(State, [property], Nothing)
            End If

            Dim field As FieldInfo = Nothing
            If members.Fields.TryGetValue(name, field) Then Return LuaReflect.ReadField(State, field, Nothing)

            If members.Methods.ContainsKey(name) Then Return LuaValue.FromUserData(New LuaBoundMethod(State, Me, name))

            Select Case name
                Case "name"
                    Return LuaValue.FromString(UnderlyingType.Name)
                Case "fullName"
                    Return LuaValue.FromString(UnderlyingType.FullName)
                Case "assemblyQualifiedName"
                    Return LuaValue.FromString(UnderlyingType.AssemblyQualifiedName)
                Case "new"
                    Return LuaValue.FromNative("new",
                        Function(host As LuaState, args As LuaValue()) As LuaValue()
                            Return LuaHelpers.One(LuaInterop.ConstructType(host, UnderlyingType, args))
                        End Function)
                Case "constructors"
                    Dim result As New LuaTable()
                    For Each constructor As ConstructorInfo In LuaMembers.Constructors(UnderlyingType)
                        result.RawSet(LuaValue.FromInteger(CLng(result.Count + 1)),
                                      LuaValue.FromString(LuaConvert.Signature(constructor)))
                    Next
                    Return LuaValue.FromTable(result)
            End Select
            Return LuaValue.Nil
        End Function

        Public Overrides Sub SetMember(name As String, value As LuaValue)
            Dim members As LuaMemberSet = LuaMembers.StaticSet(UnderlyingType)

            Dim [property] As PropertyInfo = Nothing
            If members.Properties.TryGetValue(name, [property]) Then
                If Not [property].CanWrite Then Throw LuaError.FromMessage("static property '" & name & "' is read-only")
                LuaReflect.WriteProperty(State, [property], Nothing, value)
                Return
            End If

            Dim field As FieldInfo = Nothing
            If members.Fields.TryGetValue(name, field) Then
                If field.IsInitOnly OrElse field.IsLiteral Then Throw LuaError.FromMessage("static field '" & name & "' is read-only")
                LuaReflect.WriteField(State, field, Nothing, value)
                Return
            End If
            Throw LuaError.FromMessage("type " & UnderlyingType.Name & " has no static member '" & name & "'")
        End Sub

        Public Overrides Function TryInvoke(state As LuaState, arguments As LuaValue(), ByRef result As LuaValue()) As Boolean
            If UnderlyingType.IsAbstract AndAlso UnderlyingType.IsSealed Then Return False
            result = LuaHelpers.One(LuaInterop.ConstructType(state, UnderlyingType, arguments))
            Return True
        End Function

        Public Overrides Function DisplayString() As String
            Return "type: " & If(UnderlyingType.FullName, UnderlyingType.Name)
        End Function

        Public Overrides Function IdentityEquals(other As LuaUserData) As Boolean
            Dim proxy As LuaType = TryCast(other, LuaType)
            Return proxy IsNot Nothing AndAlso proxy.UnderlyingType Is UnderlyingType
        End Function

        Public Overrides Function Unwrap() As Object
            Return UnderlyingType
        End Function

    End Class

    ''' <summary>A CLR method bound to a LuaObject or LuaType receiver.</summary>
    Public NotInheritable Class LuaBoundMethod
        Inherits LuaClrUserData

        ''' <summary>Receiver of the call.</summary>
        Public ReadOnly Property Receiver As LuaUserData
        ''' <summary>CLR member name.</summary>
        Public ReadOnly Property Name As String

        Friend Sub New(state As LuaState, receiver As LuaUserData, name As String)
            MyBase.New(state)
            Me.Receiver = receiver
            Me.Name = name
        End Sub

        Public Overrides Function GetMember(name As String) As LuaValue
            Return LuaValue.Nil
        End Function

        Public Overrides Sub SetMember(name As String, value As LuaValue)
            Throw LuaError.FromMessage("cannot assign to bound method '" & Me.Name & "'")
        End Sub

        Public Overrides Function TryInvoke(state As LuaState, arguments As LuaValue(), ByRef result As LuaValue()) As Boolean
            Dim candidates As List(Of MethodInfo) = Nothing
            Dim instance As Object = Nothing
            Dim callArgs As LuaValue() = If(arguments, Array.Empty(Of LuaValue)())

            ' Lua's ':' syntax prepends the receiver; drop it because the CLR method is
            ' already bound to that receiver.
            If callArgs.Length > 0 AndAlso callArgs(0).Kind = LuaValueKind.UserDataValue AndAlso
               LuaValue.SameValue(callArgs(0), LuaValue.FromUserData(Receiver)) Then
                callArgs = RuntimeHelpers.SelectArguments(callArgs, 2)
            End If

            Dim objectProxy As LuaObject = TryCast(Receiver, LuaObject)
            If objectProxy IsNot Nothing Then
                instance = objectProxy.Target
                If Not LuaMembers.InstanceSet(objectProxy.TargetType).Methods.TryGetValue(Name, candidates) Then
                    Throw LuaError.FromMessage("'" & Name & "' is not an instance method")
                End If
            Else
                Dim typeProxy As LuaType = TryCast(Receiver, LuaType)
                If typeProxy Is Nothing Then Throw LuaError.FromMessage("invalid method receiver")
                If Not LuaMembers.StaticSet(typeProxy.UnderlyingType).Methods.TryGetValue(Name, candidates) Then
                    Throw LuaError.FromMessage("'" & Name & "' is not a static method")
                End If
            End If

            Dim resolved As LuaCall = LuaMembers.ResolveMethod(candidates, state, callArgs, Name)
            Dim method As MethodInfo = DirectCast(resolved.Info, MethodInfo)
            result = LuaHelpers.One(LuaReflect.InvokeMethod(state, method, instance, resolved.Args))
            Return True
        End Function

        Public Overrides Function DisplayString() As String
            Return "[function: " & Name & "]"
        End Function

        Public Overrides Function IdentityEquals(other As LuaUserData) As Boolean
            Dim bound As LuaBoundMethod = TryCast(other, LuaBoundMethod)
            Return bound IsNot Nothing AndAlso Object.ReferenceEquals(Receiver, bound.Receiver) AndAlso
                   String.Equals(Name, bound.Name, StringComparison.Ordinal)
        End Function

        Public Overrides Function Unwrap() As Object
            Return If(Receiver Is Nothing, Nothing, Receiver.Unwrap())
        End Function

    End Class

    ''' <summary>
    ''' A Lua function bound to a CLR delegate type, or a CLR delegate callable from Lua.
    ''' </summary>
    Public NotInheritable Class LuaDelegate
        Inherits LuaClrUserData

        Private ReadOnly m_function As LuaValue
        Private ReadOnly m_delegate As [Delegate]

        Private Sub New(state As LuaState, functionValue As LuaValue, managed As [Delegate])
            MyBase.New(state)
            m_function = functionValue
            m_delegate = managed
        End Sub

        ''' <summary>The CLR delegate instance, or Nothing for a pure Lua function proxy.</summary>
        Public ReadOnly Property ManagedDelegate As [Delegate]
            Get
                Return m_delegate
            End Get
        End Property

        ''' <summary>True when this proxy wraps a Lua function.</summary>
        Public ReadOnly Property IsLuaFunction As Boolean
            Get
                Return Not m_function.IsNil
            End Get
        End Property

        Friend Shared Function FromValue(state As LuaState, functionValue As LuaValue, delegateType As Type) As LuaDelegate
            If functionValue.Kind <> LuaValueKind.FunctionValue Then
                Throw LuaError.FromMessage("a Lua function is required for delegate conversion")
            End If
            Return New LuaDelegate(state, functionValue, BuildDelegate(state, functionValue, delegateType))
        End Function

        Friend Shared Function FromCallable(state As LuaState, callable As ILuaCallable, delegateType As Type) As LuaDelegate
            Return FromValue(state, LuaValue.FromCallable(callable), delegateType)
        End Function

        Friend Shared Function FromManaged(state As LuaState, managed As [Delegate]) As LuaDelegate
            Return New LuaDelegate(state, LuaValue.Nil, managed)
        End Function

        Public Overrides Function GetMember(name As String) As LuaValue
            Select Case name
                Case "function"
                    Return m_function
                Case "delegate"
                    Return If(m_delegate Is Nothing, LuaValue.Nil, LuaValue.FromObject(m_delegate.GetType().Name))
                Case "type"
                    Return LuaValue.FromString(If(m_delegate Is Nothing, "LuaDelegate", m_delegate.GetType().FullName))
                Case Else
                    Return LuaValue.Nil
            End Select
        End Function

        Public Overrides Sub SetMember(name As String, value As LuaValue)
            Throw LuaError.FromMessage("a CLR delegate is immutable")
        End Sub

        Public Overrides Function TryInvoke(state As LuaState, arguments As LuaValue(), ByRef result As LuaValue()) As Boolean
            If m_delegate IsNot Nothing Then
                result = LuaHelpers.One(InvokeManaged(state, m_delegate, arguments))
                Return True
            End If
            If m_function.Kind = LuaValueKind.FunctionValue Then
                result = Evaluator.InvokeCallable(state, m_function, arguments)
                Return True
            End If
            Return False
        End Function

        ''' <summary>Invoke a CLR delegate using the normal overload resolver on its Invoke method.</summary>
        Friend Shared Function InvokeManaged(state As LuaState, managed As [Delegate],
                                            arguments As LuaValue()) As LuaValue
            Dim invoke As MethodInfo = managed.GetType().GetMethod("Invoke")
            If invoke Is Nothing Then Throw LuaError.FromMessage("delegate has no Invoke method")
            Dim candidates As New List(Of MethodInfo) From {invoke}
            Dim resolved As LuaCall = LuaMembers.ResolveMethod(candidates, state, arguments, "Invoke")
            Return LuaReflect.InvokeMethod(state, invoke, managed, resolved.Args)
        End Function

        ''' <summary>Create a strongly typed delegate that forwards CLR calls to a Lua function.</summary>
        Private Shared Function BuildDelegate(state As LuaState, functionValue As LuaValue,
                                              delegateType As Type) As [Delegate]
            Dim invoke As MethodInfo = delegateType.GetMethod("Invoke")
            If invoke Is Nothing Then Throw LuaError.FromMessage("'" & delegateType.Name & "' is not a delegate type")

            Dim parameters As ParameterInfo() = invoke.GetParameters()
            For Each parameter As ParameterInfo In parameters
                If parameter.ParameterType.IsByRef Then
                    Throw LuaError.FromMessage("by-ref delegate parameters are not supported")
                End If
            Next

            Dim invoker As New LuaDelegateInvoker(state, functionValue)
            Dim invokerMethod As MethodInfo = GetType(LuaDelegateInvoker).GetMethod("Invoke")
            Dim toLuaMethod As MethodInfo = GetType(LuaDelegateInvoker).GetMethod("ToLua")
            Dim parameterExpressions(parameters.Length - 1) As ParameterExpression
            For i As Integer = 0 To parameters.Length - 1
                parameterExpressions(i) = Expression.Parameter(parameters(i).ParameterType, "arg" & i.ToString(CultureInfo.InvariantCulture))
            Next

            Dim converted(parameters.Length - 1) As Expression
            For i As Integer = 0 To parameters.Length - 1
                converted(i) = Expression.Call(
                    Expression.Constant(invoker),
                    toLuaMethod,
                    Expression.Convert(parameterExpressions(i), GetType(Object)))
            Next
            Dim arguments As Expression = Expression.NewArrayInit(GetType(LuaValue), converted)
            Dim callExpression As Expression = Expression.Call(Expression.Constant(invoker), invokerMethod, arguments)

            Dim body As Expression
            If invoke.ReturnType Is GetType(Void) Then
                body = Expression.Block(callExpression, Expression.Empty())
            Else
                body = Expression.Convert(callExpression, invoke.ReturnType)
            End If

            Dim lambda As LambdaExpression = Expression.Lambda(delegateType, body, parameterExpressions)
            Return DirectCast(lambda.Compile(), [Delegate])
        End Function

        ''' <summary>Expression-tree target for Lua function → CLR delegate adaptation.</summary>
        Public NotInheritable Class LuaDelegateInvoker
            Private ReadOnly m_state As LuaState
            Private ReadOnly m_function As LuaValue

            Public Sub New(state As LuaState, functionValue As LuaValue)
                m_state = state
                m_function = functionValue
            End Sub

            ''' <summary>Expression-tree helper: CLR argument → LuaValue.</summary>
            Public Function ToLua(value As Object) As LuaValue
                Return LuaConvert.ToLua(m_state, value)
            End Function

            Public Function Invoke(arguments As LuaValue()) As Object
                Dim results As LuaValue() = Evaluator.InvokeCallable(m_state, m_function, arguments)
                If results Is Nothing OrElse results.Length = 0 Then Return Nothing
                Return LuaConvert.Unwrap(m_state, results(0))
            End Function
        End Class

        Public Overrides Function DisplayString() As String
            Return If(m_delegate Is Nothing, "function: lua", "function: " & m_delegate.GetType().Name)
        End Function

        Public Overrides Function Unwrap() As Object
            If m_delegate IsNot Nothing Then Return m_delegate
            Return m_function.AsCallable
        End Function

    End Class

    ''' <summary>Transparent wrapper used by <c>clr.unwrap</c> to carry a raw CLR value.</summary>
    Public NotInheritable Class LuaRawValue
        Inherits LuaClrUserData

        Private ReadOnly m_raw As Object

        Friend Sub New(raw As Object, Optional state As LuaState = Nothing)
            MyBase.New(state)
            m_raw = raw
        End Sub

        Public Overrides Function GetMember(name As String) As LuaValue
            If name = "value" AndAlso State IsNot Nothing Then Return LuaConvert.ToLua(State, m_raw)
            If name = "type" Then Return LuaValue.FromString(If(m_raw Is Nothing, "Nothing", m_raw.GetType().FullName))
            Return LuaValue.Nil
        End Function

        Public Overrides Sub SetMember(name As String, value As LuaValue)
            Throw LuaError.FromMessage("a raw CLR value is immutable")
        End Sub

        Public Overrides Function Unwrap() As Object
            Return m_raw
        End Function

        Public Overrides Function DisplayString() As String
            Return If(m_raw Is Nothing, "Nothing", m_raw.ToString())
        End Function

    End Class

    ''' <summary>Exception-safe reflection helpers used by every proxy.</summary>
    Friend Module LuaReflect

        Friend Function ToLua(state As LuaState, value As Object) As LuaValue
            Return LuaConvert.ToLua(state, value)
        End Function

        Friend Function ReadProperty(state As LuaState, [property] As PropertyInfo, instance As Object) As LuaValue
            Try
                Return ToLua(state, [property].GetValue(instance, Nothing))
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Function

        Friend Sub WriteProperty(state As LuaState, [property] As PropertyInfo, instance As Object, value As LuaValue)
            Try
                [property].SetValue(instance, LuaConvert.ToClr(state, value, [property].PropertyType), Nothing)
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Sub

        Friend Function ReadField(state As LuaState, field As FieldInfo, instance As Object) As LuaValue
            Try
                Return ToLua(state, field.GetValue(instance))
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Function

        Friend Sub WriteField(state As LuaState, field As FieldInfo, instance As Object, value As LuaValue)
            Try
                field.SetValue(instance, LuaConvert.ToClr(state, value, field.FieldType))
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Sub

        Friend Function ReadIndexer(state As LuaState, [property] As PropertyInfo,
                                    instance As Object, key As Object) As LuaValue
            Try
                Return ToLua(state, [property].GetValue(instance, New Object() {key}))
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Function

        Friend Sub WriteIndexer(state As LuaState, [property] As PropertyInfo,
                                instance As Object, key As Object, value As LuaValue)
            Try
                [property].SetValue(instance, LuaConvert.ToClr(state, value, [property].PropertyType), New Object() {key})
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Sub

        Friend Function InvokeMethod(state As LuaState, method As MethodInfo,
                                     instance As Object, arguments As Object()) As LuaValue
            Try
                Return ToLua(state, method.Invoke(instance, arguments))
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Function

    End Module

    ''' <summary>Small helpers for native Lua function results.</summary>
    Friend Module LuaHelpers
        Friend Function One(value As LuaValue) As LuaValue()
            Return New LuaValue() {value}
        End Function
    End Module

End Namespace
