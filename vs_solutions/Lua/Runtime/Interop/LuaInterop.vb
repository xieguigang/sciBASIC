Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports Lua.Language
Imports Lua.Runtime
Imports Lua.Runtime.Libs

Namespace Runtime.Interop

    ''' <summary>
    ''' Public CLR bridge used by the interpreter, import statements, require and host code.
    ''' </summary>
    Public Module LuaInterop

        ''' <summary>When True only members marked with LuaExpose are visible.</summary>
        Public Property ExplicitOnly As Boolean = False

        ''' <summary>Maximum time a completed Task is awaited at a CLR boundary.</summary>
        Public Property TaskWaitTimeoutMs As Integer = 5000

        ''' <summary>Optional process-wide host assembly resolver.</summary>
        Public Property ResolveAssembly As Func(Of String, Object)

        Private Const ClrTableKey As String = "Lua.Runtime.Interop.ClrLib"

        Private ReadOnly m_objectProxies As New ConditionalWeakTable(Of Object, LuaObject)()
        Private ReadOnly m_delegateProxies As New ConditionalWeakTable(Of [Delegate], LuaDelegate)()
        Private ReadOnly m_typeProxies As New Dictionary(Of Type, LuaType)()
        Private ReadOnly m_gate As New Object()
        Private m_proxyMetatable As LuaTable = Nothing

        ''' <summary>Install the clr library into an interpreter.</summary>
        Public Sub Install(interpreter As Lua.Runtime.Interpreter)
            If interpreter Is Nothing Then Throw New ArgumentNullException(NameOf(interpreter))
            Dim state As LuaState = interpreter.State
            Dim table As LuaTable = ClrLib.Install(state)
            state.Registry.RawSet(LuaValue.FromString(ClrTableKey), LuaValue.FromTable(table))
        End Sub

        ' ======================================================== wrapping

        ''' <summary>Wrap a CLR value for Lua. Lua-native values pass through unchanged.</summary>
        Public Function Wrap(state As LuaState, value As Object) As LuaValue
            If value Is Nothing Then Return LuaValue.Nil
            If TypeOf value Is LuaValue Then Return DirectCast(value, LuaValue)
            If TypeOf value Is LuaString Then Return LuaValue.FromString(DirectCast(value, LuaString))
            If TypeOf value Is LuaTable Then Return LuaValue.FromTable(DirectCast(value, LuaTable))
            If TypeOf value Is ILuaCallable Then Return LuaValue.FromCallable(DirectCast(value, ILuaCallable))
            If TypeOf value Is LuaThread Then Return LuaValue.FromThread(DirectCast(value, LuaThread))
            If TypeOf value Is LuaUserData Then Return LuaValue.FromUserData(DirectCast(value, LuaUserData))
            Return LuaConvert.ToLua(state, value)
        End Function

        ''' <summary>Unwrap a Lua value to its host representation (proxies yield CLR targets).</summary>
        Public Function Unwrap(value As LuaValue) As Object
            Return LuaConvert.Unwrap(Nothing, value)
        End Function

        ''' <summary>Carry a raw CLR value through Lua without creating another proxy.</summary>
        Friend Function WrapRaw(state As LuaState, value As Object) As LuaValue
            If value Is Nothing Then Return LuaValue.Nil
            Return LuaValue.FromUserData(New LuaRawValue(value, state))
        End Function

        Friend Function WrapType(t As Type) As LuaValue
            If t Is Nothing Then Return LuaValue.Nil
            SyncLock m_gate
                Dim proxy As LuaType = Nothing
                If m_typeProxies.TryGetValue(t, proxy) Then Return LuaValue.FromUserData(proxy)
                proxy = New LuaType(Nothing, t)
                m_typeProxies(t) = proxy
                Return LuaValue.FromUserData(proxy)
            End SyncLock
        End Function

        Friend Function WrapObject(state As LuaState, value As Object) As LuaValue
            If value Is Nothing Then Return LuaValue.Nil
            Dim valueType As Type = value.GetType()
            If valueType.IsValueType Then Return LuaValue.FromUserData(New LuaObject(state, value))

            Dim proxy As LuaObject = m_objectProxies.GetValue(value,
                Function(key As Object) As LuaObject
                    Return New LuaObject(state, key)
                End Function)
            Return LuaValue.FromUserData(proxy)
        End Function

        Friend Function WrapDelegate(state As LuaState, managed As [Delegate]) As LuaValue
            If managed Is Nothing Then Return LuaValue.Nil
            Dim proxy As LuaDelegate = m_delegateProxies.GetValue(managed,
                Function(key As [Delegate]) As LuaDelegate
                    Return LuaDelegate.FromManaged(state, key)
                End Function)
            Return LuaValue.FromUserData(proxy)
        End Function

        ''' <summary>Register a host value as a global Lua name.</summary>
        Public Sub Register(state As LuaState, name As String, value As Object)
            If state Is Nothing Then Throw New ArgumentNullException(NameOf(state))
            If String.IsNullOrEmpty(name) Then Throw New ArgumentException("a global name is required", NameOf(name))
            state.Globals.RawSet(LuaValue.FromString(name), Wrap(state, value))
        End Sub

        ' ======================================================== require / import

        ''' <summary>
        ''' Interop-backed require handler: <c>clr</c> plus assembly specifiers ending in .dll
        ''' or naming a path. Unknown names are left to the ordinary Lua searchers.
        ''' </summary>
        Public Function TryRequire(state As LuaState, name As String, ByRef value As LuaValue) As Boolean
            value = LuaValue.Nil
            If state Is Nothing OrElse String.IsNullOrWhiteSpace(name) Then Return False

            Dim moduleName As String = name.Trim()
            If String.Equals(moduleName, "clr", StringComparison.OrdinalIgnoreCase) Then
                value = LuaValue.FromTable(GetClrTable(state))
                Return True
            End If

            If moduleName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) OrElse
               moduleName.Contains("/"c) OrElse moduleName.Contains(ChrW(92)) Then
                value = LuaValue.FromTable(AssemblyResolver.LoadAssemblyTable(state, moduleName))
                Return True
            End If
            Return False
        End Function

        ''' <summary>
        ''' Non-standard import statement: try a public namespace first, then a type.
        ''' </summary>
        Public Function ImportName(state As LuaState, name As String, specifier As String,
                                   aliasName As String) As LuaValue
            Dim requestedName As String = If(name, "").Trim()
            Dim spec As String = If(specifier, "").Trim()
            If requestedName.Length = 0 Then Throw LuaError.FromMessage("an import name is required")

            Dim firstError As LuaError = Nothing
            Try
                Dim namespaceTable As LuaTable = AssemblyResolver.ImportNamespace(state, requestedName, spec, False)
                If namespaceTable.Count > 0 Then Return LuaValue.FromTable(namespaceTable)
            Catch ex As LuaError
                firstError = ex
            End Try

            Dim foundAssembly As Assembly = Nothing
            Dim foundType As Type = AssemblyResolver.FindType(state, requestedName, spec, foundAssembly)
            If foundType IsNot Nothing Then Return WrapType(foundType)

            Dim message As String = "cannot import '" & requestedName
            If spec.Length > 0 Then message &= "' from '" & spec
            message &= "': no matching namespace or public type"
            If firstError IsNot Nothing Then message &= " (" & firstError.Message & ")"
            Throw LuaError.FromMessage(message)
        End Function

        ''' <summary>Load an assembly and return its script-facing table.</summary>
        Public Function LoadAssembly(state As LuaState, specifier As String) As LuaValue
            Return LuaValue.FromTable(AssemblyResolver.LoadAssemblyTable(state, specifier))
        End Function

        ''' <summary>Return a table of the public types in one namespace.</summary>
        Public Function ImportNamespace(state As LuaState, namespaceName As String,
                                        specifier As String) As LuaValue
            Return LuaValue.FromTable(AssemblyResolver.ImportNamespace(state, namespaceName, specifier))
        End Function

        ''' <summary>Resolve one type by full or simple name.</summary>
        Public Function ImportType(state As LuaState, name As String, Optional specifier As String = "") As LuaValue
            Dim foundAssembly As Assembly = Nothing
            Dim foundType As Type = AssemblyResolver.FindType(state, name, specifier, foundAssembly)
            If foundType Is Nothing Then Throw LuaError.FromMessage("type '" & name & "' was not found")
            Return WrapType(foundType)
        End Function

        ''' <summary>Construct a CLR type with overload resolution.</summary>
        Public Function ConstructType(state As LuaState, t As Type, arguments As LuaValue()) As LuaValue
            If t Is Nothing Then Throw LuaError.FromMessage("a CLR type is required")
            If t.IsAbstract AndAlso t.IsSealed Then Throw LuaError.FromMessage("cannot instantiate static type " & t.Name)

            Dim args As LuaValue() = If(arguments, Array.Empty(Of LuaValue)())
            If t.IsValueType AndAlso args.Length = 0 Then Return WrapObject(state, Activator.CreateInstance(t))

            Dim constructors As List(Of ConstructorInfo) = LuaMembers.Constructors(t)
            If constructors.Count = 0 Then Throw LuaError.FromMessage("type " & t.Name & " has no public constructor")

            Dim resolved As LuaCall = LuaMembers.ResolveConstructor(constructors, state, args, "new " & t.Name)
            Try
                Return WrapObject(state, DirectCast(resolved.Info, ConstructorInfo).Invoke(resolved.Args))
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Function

        ''' <summary>Close an open generic type: clr.generic(T, ArgType, ...).</summary>
        Public Function MakeGenericType(state As LuaState, genericType As LuaValue,
                                        arguments As LuaValue()) As LuaValue
            Dim definition As Type = TryGetType(genericType)
            If definition Is Nothing Then Throw LuaError.FromMessage("a generic CLR type is required")
            If Not definition.IsGenericTypeDefinition Then Throw LuaError.FromMessage(definition.Name & " is not an open generic type")

            Dim args As LuaValue() = If(arguments, Array.Empty(Of LuaValue)())
            Dim types(args.Length - 1) As Type
            For i As Integer = 0 To args.Length - 1
                types(i) = TryGetType(args(i))
                If types(i) Is Nothing Then Throw LuaError.FromMessage("a CLR type argument is required at position " & (i + 1).ToString())
            Next

            Try
                Return WrapType(definition.MakeGenericType(types))
            Catch ex As Exception
                Throw LuaConvert.Error(ex)
            End Try
        End Function

        Private Function TryGetType(value As LuaValue) As Type
            If value.Kind = LuaValueKind.UserDataValue AndAlso value.AsUserData IsNot Nothing Then
                Dim typeProxy As LuaType = TryCast(value.AsUserData, LuaType)
                If typeProxy IsNot Nothing Then Return typeProxy.UnderlyingType
                Dim raw As LuaRawValue = TryCast(value.AsUserData, LuaRawValue)
                If raw IsNot Nothing Then Return TryCast(raw.Unwrap(), Type)
            End If
            If value.IsString Then
                Dim foundAssembly As Assembly = Nothing
                Return AssemblyResolver.FindType(Nothing, value.AsString.Text, "", foundAssembly)
            End If
            Return Nothing
        End Function

        ''' <summary>Recover the CLR exception stored in a LuaError error table.</summary>
        Public Function ToHostException(ex As Exception) As Exception
            Return LuaConvert.ToHostException(ex)
        End Function

        ''' <summary>Add a directory to the assembly probe paths.</summary>
        Public Sub AddAssemblySearchPath(path As String)
            Call AssemblyResolver.AddSearchPath(path)
        End Sub

        ''' <summary>Clear interop assembly/type caches (host test teardown).</summary>
        Public Sub ClearAssemblyCache()
            Call AssemblyResolver.Clear()
        End Sub

        ' ======================================================== metatable

        ''' <summary>Shared metatable installed on every CLR proxy.</summary>
        Friend Sub AttachMetatable(proxy As LuaClrUserData)
            If proxy Is Nothing Then Return
            Call Metamethods.SetMetatable(LuaValue.FromUserData(proxy), GetProxyMetatable())
        End Sub

        Private Function GetProxyMetatable() As LuaTable
            If m_proxyMetatable IsNot Nothing Then Return m_proxyMetatable
            SyncLock m_gate
                If m_proxyMetatable IsNot Nothing Then Return m_proxyMetatable
                Dim table As New LuaTable()
                LibHelpers.AddFunction(table, "__index",
                    Function(state As LuaState, args As LuaValue()) As LuaValue()
                        Return GetMemberValue(state, args)
                    End Function)
                LibHelpers.AddFunction(table, "__newindex",
                    Function(state As LuaState, args As LuaValue()) As LuaValue()
                        SetMemberValue(state, args)
                        Return Array.Empty(Of LuaValue)()
                    End Function)
                LibHelpers.AddFunction(table, "__tostring",
                    Function(state As LuaState, args As LuaValue()) As LuaValue()
                        Return LuaValue.FromString(If(args.Length > 0 AndAlso args(0).AsUserData IsNot Nothing,
                                                     args(0).AsUserData.DisplayString(), "userdata"))
                    End Function)
                LibHelpers.AddFunction(table, "__len",
                    Function(state As LuaState, args As LuaValue()) As LuaValue()
                        Return LuaValue.FromInteger(If(args.Length > 0 AndAlso args(0).AsUserData IsNot Nothing,
                                                       args(0).AsUserData.RawLength(), 0L))
                    End Function)
                LibHelpers.AddFunction(table, "__eq",
                    Function(state As LuaState, args As LuaValue()) As LuaValue()
                        If args.Length < 2 Then Return LuaValue.FromBoolean(False)
                        Return LuaValue.FromBoolean(LuaValue.SameValue(args(0), args(1)))
                    End Function)
                LibHelpers.AddFunction(table, "__call",
                    Function(state As LuaState, args As LuaValue()) As LuaValue()
                        Return CallUserData(state, args)
                    End Function)
                m_proxyMetatable = table
                Return m_proxyMetatable
            End SyncLock
        End Function

        Private Function GetMemberValue(state As LuaState, args As LuaValue()) As LuaValue
            If args.Length < 2 OrElse args(0).Kind <> LuaValueKind.UserDataValue Then Return LuaValue.Nil
            Dim proxy As LuaClrUserData = TryCast(args(0).AsUserData, LuaClrUserData)
            If proxy Is Nothing Then Return LuaValue.Nil
            Return proxy.GetValue(args(1))
        End Function

        Private Sub SetMemberValue(state As LuaState, args As LuaValue())
            If args.Length < 3 OrElse args(0).Kind <> LuaValueKind.UserDataValue Then Return
            Dim proxy As LuaClrUserData = TryCast(args(0).AsUserData, LuaClrUserData)
            If proxy Is Nothing Then Return
            proxy.SetValue(args(1), args(2))
        End Sub

        Private Function CallUserData(state As LuaState, args As LuaValue()) As LuaValue()
            If args.Length = 0 OrElse args(0).Kind <> LuaValueKind.UserDataValue OrElse args(0).AsUserData Is Nothing Then
                Throw LuaError.FromMessage("attempt to call a CLR proxy without a receiver")
            End If
            Dim callArgs As LuaValue() = If(args.Length > 1, RuntimeHelpers.SelectArguments(args, 2), Array.Empty(Of LuaValue)())
            Dim result As LuaValue() = Nothing
            If args(0).AsUserData.TryInvoke(state, callArgs, result) Then Return result
            Throw LuaError.FromMessage("attempt to call a non-callable CLR value")
        End Function

        Private Function GetClrTable(state As LuaState) As LuaTable
            Dim registryKey As LuaValue = LuaValue.FromString("Lua.Runtime.Interop.ClrLib")
            Dim existing As LuaValue = state.Registry.RawGet(registryKey)
            If existing.Kind = LuaValueKind.TableValue Then Return existing.AsTable
            Dim created As LuaTable = ClrLib.Install(state)
            state.Registry.RawSet(registryKey, LuaValue.FromTable(created))
            Return created
        End Function

    End Module

End Namespace
