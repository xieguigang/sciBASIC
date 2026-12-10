Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Reflection
Imports Lua.Runtime
Imports Lua.Runtime.Interop

Namespace Runtime.Libs

    ''' <summary>
    ''' The <c>clr</c> library: assembly loading, reflection, type construction,
    ''' enum helpers, delegate binding and error inspection.
    ''' </summary>
    Public NotInheritable Class ClrLib
        Private Sub New()
        End Sub

        ''' <summary>Create and install the global <c>clr</c> table; also seed package.loaded.</summary>
        Public Shared Function Install(state As LuaState) As LuaTable
            If state Is Nothing Then Throw New ArgumentNullException(NameOf(state))

            Dim library As New LuaTable()
            Dim versionValue As LuaValue = LuaValue.FromString("Lua CLR bridge 1.0")

            LibHelpers.AddValue(library, "version", versionValue)

            LibHelpers.AddFunction(library, "assembly",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return One(LuaInterop.LoadAssembly(host, RuntimeHelpers.StringAt(args, 1).Text))
                End Function)
            LibHelpers.AddFunction(library, "load",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return One(LuaInterop.LoadAssembly(host, RuntimeHelpers.StringAt(args, 1).Text))
                End Function)
            LibHelpers.AddFunction(library, "namespace",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim namespaceName As String = RuntimeHelpers.StringAt(args, 1).Text
                    Dim specifier As String = RuntimeHelpers.OptionalString(args, 2)
                    Return One(LuaInterop.ImportNamespace(host, namespaceName, specifier))
                End Function)
            LibHelpers.AddFunction(library, "import",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim namespaceName As String = RuntimeHelpers.StringAt(args, 1).Text
                    Dim specifier As String = RuntimeHelpers.OptionalString(args, 2)
                    Return One(LuaInterop.ImportNamespace(host, namespaceName, specifier))
                End Function)
            LibHelpers.AddFunction(library, "types",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return One(LuaValue.FromTable(AssemblyResolver.LoadedTypeTable(host)))
                End Function)
            LibHelpers.AddFunction(library, "search",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    LuaInterop.AddAssemblySearchPath(RuntimeHelpers.StringAt(args, 1).Text)
                    Return One(LuaValue.FromBoolean(True))
                End Function)

            LibHelpers.AddFunction(library, "type",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim name As String = RuntimeHelpers.StringAt(args, 1).Text
                    Dim specifier As String = RuntimeHelpers.OptionalString(args, 2)
                    Return One(LuaInterop.ImportType(host, name, specifier))
                End Function)
            LibHelpers.AddFunction(library, "generic",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    If args.Length < 2 Then Throw LuaError.FromMessage("clr.generic needs a type and at least one type argument")
                    Return One(LuaInterop.MakeGenericType(host, args(0), RuntimeHelpers.SelectArguments(args, 2)))
                End Function)
            LibHelpers.AddFunction(library, "new",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    If args.Length = 0 Then Throw LuaError.FromMessage("clr.new needs a type")
                    Dim t As Type = TryGetType(host, args(0))
                    If t Is Nothing Then Throw LuaError.FromMessage("clr.new needs a CLR type")
                    Return One(LuaInterop.ConstructType(host, t, RuntimeHelpers.SelectArguments(args, 2)))
                End Function)

            LibHelpers.AddFunction(library, "enum",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    If args.Length = 0 Then Throw LuaError.FromMessage("clr.enum needs a CLR enum type")
                    Dim t As Type = TryGetType(host, args(0))
                    If t Is Nothing OrElse Not t.IsEnum Then Throw LuaError.FromMessage("clr.enum needs a CLR enum type")

                    Dim result As New LuaTable()
                    Dim names As String() = [Enum].GetNames(t)
                    Dim values As Array = [Enum].GetValues(t)
                    Dim nameTable As New LuaTable()
                    For i As Integer = 0 To names.Length - 1
                        Dim numeric As Long = Convert.ToInt64(values.GetValue(i), CultureInfo.InvariantCulture)
                        result.RawSet(LuaValue.FromString(names(i)), LuaValue.FromInteger(numeric))
                        nameTable.RawSet(LuaValue.FromInteger(CLng(i + 1)), LuaValue.FromString(names(i)))
                    Next
                    result.RawSet(LuaValue.FromString("__names"), LuaValue.FromTable(nameTable))

                    If args.Length >= 2 AndAlso Not args(1).IsNil Then
                        Dim wanted As Long = CLng(If(args(1).IsNumber, args(1).AsInteger, 0L))
                        Dim matched As String = Nothing
                        For i As Integer = 0 To names.Length - 1
                            If Convert.ToInt64(values.GetValue(i), CultureInfo.InvariantCulture) = wanted Then
                                matched = names(i)
                                Exit For
                            End If
                        Next
                        Return One(LuaValue.FromString(If(matched, "")))
                    End If
                    Return One(LuaValue.FromTable(result))
                End Function)

            LibHelpers.AddFunction(library, "wrap",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    If args.Length = 0 Then Return One(LuaValue.Nil)
                    Dim rawValue As LuaRawValue = TryCast(RuntimeHelpers.Argument(host, args, 1).AsUserData, LuaRawValue)
                    If rawValue IsNot Nothing Then Return One(LuaInterop.Wrap(host, rawValue.Unwrap()))
                    Return One(args(0))
                End Function)
            LibHelpers.AddFunction(library, "unwrap",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    If args.Length = 0 OrElse args(0).Kind <> LuaValueKind.UserDataValue OrElse args(0).AsUserData Is Nothing Then
                        Return One(LuaValue.Nil)
                    End If
                    Return One(LuaInterop.WrapRaw(host, args(0).AsUserData.Unwrap()))
                End Function)
            LibHelpers.AddFunction(library, "register",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim name As String = RuntimeHelpers.StringAt(args, 1).Text
                    If args.Length < 2 Then Throw LuaError.FromMessage("clr.register needs a value")
                    LuaInterop.Register(host, name, args(1))
                    Return One(LuaValue.FromBoolean(True))
                End Function)
            LibHelpers.AddFunction(library, "members",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return One(MembersOf(host, args))
                End Function)
            LibHelpers.AddFunction(library, "exceptions",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return One(ExceptionInfo(RuntimeHelpers.Argument(host, args, 1)))
                End Function)
            LibHelpers.AddFunction(library, "delegate",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    If args.Length < 2 Then Throw LuaError.FromMessage("clr.delegate needs a delegate type and a function")
                    Dim delegateType As Type = TryGetType(host, args(0))
                    If delegateType Is Nothing OrElse Not LuaConvert.IsDelegate(delegateType) Then
                        Throw LuaError.FromMessage("clr.delegate needs a CLR delegate type")
                    End If
                    Dim functionValue As LuaValue = args(args.Length - 1)
                    If functionValue.Kind <> LuaValueKind.FunctionValue Then Throw LuaError.FromMessage("a Lua function is required")
                    Return One(LuaValue.FromUserData(LuaDelegate.FromValue(host, functionValue, delegateType)))
                End Function)

            state.Globals.RawSet(LuaValue.FromString("clr"), LuaValue.FromTable(library))

            Dim packageValue As LuaValue = state.Globals.RawGet(LuaValue.FromString("package"))
            If packageValue.Kind = LuaValueKind.TableValue AndAlso packageValue.AsTable IsNot Nothing Then
                Dim loaded As LuaValue = packageValue.AsTable.RawGet(LuaValue.FromString("loaded"))
                If loaded.Kind = LuaValueKind.TableValue AndAlso loaded.AsTable IsNot Nothing Then
                    loaded.AsTable.RawSet(LuaValue.FromString("clr"), LuaValue.FromTable(library))
                End If
            End If
            Return library
        End Function

        ' ======================================================== helpers

        Private Shared Function TryGetType(state As LuaState, value As LuaValue) As Type
            If value.Kind = LuaValueKind.UserDataValue AndAlso value.AsUserData IsNot Nothing Then
                Dim typeProxy As LuaType = TryCast(value.AsUserData, LuaType)
                If typeProxy IsNot Nothing Then Return typeProxy.UnderlyingType
                Dim raw As LuaRawValue = TryCast(value.AsUserData, LuaRawValue)
                If raw IsNot Nothing Then Return TryCast(raw.Unwrap(), Type)
            End If
            If value.IsString Then
                Dim foundAssembly As Assembly = Nothing
                Return AssemblyResolver.FindType(state, value.AsString.Text, "", foundAssembly)
            End If
            Return Nothing
        End Function

        Private Shared Function MembersOf(state As LuaState, args As LuaValue()) As LuaTable
            If args.Length = 0 OrElse args(0).Kind <> LuaValueKind.UserDataValue OrElse args(0).AsUserData Is Nothing Then
                Throw LuaError.FromMessage("clr.members needs a CLR proxy")
            End If

            Dim isStatic As Boolean = args.Length >= 2 AndAlso args(1).Truthy()
            Dim members As LuaMemberSet = Nothing
            Dim label As String = ""

            Dim objectProxy As LuaObject = TryCast(args(0).AsUserData, LuaObject)
            If objectProxy IsNot Nothing Then
                members = LuaMembers.InstanceSet(objectProxy.TargetType)
                label = objectProxy.TargetType.FullName
            Else
                Dim typeProxy As LuaType = TryCast(args(0).AsUserData, LuaType)
                If typeProxy IsNot Nothing Then
                    members = If(isStatic, LuaMembers.StaticSet(typeProxy.UnderlyingType),
                                 LuaMembers.InstanceSet(typeProxy.UnderlyingType))
                    label = typeProxy.UnderlyingType.FullName
                End If
            End If
            If members Is Nothing Then Throw LuaError.FromMessage("clr.members needs a CLR proxy")

            Dim result As New LuaTable()
            result.RawSet(LuaValue.FromString("type"), LuaValue.FromString(label))
            result.RawSet(LuaValue.FromString("count"), LuaValue.FromInteger(CLng(members.Names.Count)))

            Dim names As New LuaTable()
            For i As Integer = 0 To members.Names.Count - 1
                names.RawSet(LuaValue.FromInteger(CLng(i + 1)), LuaValue.FromString(members.Names(i)))
            Next
            result.RawSet(LuaValue.FromString("names"), LuaValue.FromTable(names))

            Dim properties As New LuaTable()
            For Each name As String In members.Properties.Keys
                properties.RawSet(LuaValue.FromString(name), LuaValue.FromBoolean(True))
            Next
            result.RawSet(LuaValue.FromString("properties"), LuaValue.FromTable(properties))

            Dim fields As New LuaTable()
            For Each name As String In members.Fields.Keys
                fields.RawSet(LuaValue.FromString(name), LuaValue.FromBoolean(True))
            Next
            result.RawSet(LuaValue.FromString("fields"), LuaValue.FromTable(fields))

            Dim methods As New LuaTable()
            For Each name As String In members.Methods.Keys
                methods.RawSet(LuaValue.FromString(name), LuaValue.FromBoolean(True))
            Next
            result.RawSet(LuaValue.FromString("methods"), LuaValue.FromTable(methods))

            Dim indexers As New LuaTable()
            For i As Integer = 0 To members.Indexers.Count - 1
                indexers.RawSet(LuaValue.FromInteger(CLng(i + 1)),
                                LuaValue.FromString(members.Indexers(i).Name))
            Next
            result.RawSet(LuaValue.FromString("indexers"), LuaValue.FromTable(indexers))
            Return result
        End Function

        Private Shared Function ExceptionInfo(value As LuaValue) As LuaTable
            Dim result As New LuaTable()
            Dim original As Exception = Nothing
            If value.Kind = LuaValueKind.TableValue Then
                original = LuaConvert.OriginalException(value)
                For Each pair As KeyValuePair(Of LuaValue, LuaValue) In value.AsTable.Pairs()
                    If pair.Key.IsString AndAlso pair.Key.AsString.Text <> "original" AndAlso
                       pair.Key.AsString.Text <> "clrException" AndAlso pair.Key.AsString.Text <> "__tostring" Then
                        result.RawSet(pair.Key, pair.Value)
                    End If
                Next
            Else
                result.RawSet(LuaValue.FromString("message"), LuaValue.FromString(value.ToString()))
            End If

            If original IsNot Nothing Then
                result.RawSet(LuaValue.FromString("original"), LuaInterop.WrapRaw(Nothing, original))
                result.RawSet(LuaValue.FromString("originalType"), LuaValue.FromString(original.GetType().FullName))
            End If
            Return result
        End Function

        Private Shared Function One(value As LuaValue) As LuaValue()
            Return New LuaValue() {value}
        End Function

    End Class

End Namespace
