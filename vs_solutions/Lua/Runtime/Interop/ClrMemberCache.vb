Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Reflection
Imports Lua.Runtime

Namespace Runtime.Interop

    ''' <summary>Cached reflection view of one CLR type (instance or static).</summary>
    Friend NotInheritable Class LuaMemberSet
        Friend ReadOnly [Properties] As New Dictionary(Of String, PropertyInfo)(StringComparer.Ordinal)
        Friend ReadOnly Fields As New Dictionary(Of String, FieldInfo)(StringComparer.Ordinal)
        Friend ReadOnly Methods As New Dictionary(Of String, List(Of MethodInfo))(StringComparer.Ordinal)
        Friend ReadOnly Indexers As New List(Of PropertyInfo)()
        Friend ReadOnly Names As New List(Of String)()

        Friend Function HasMember(name As String) As Boolean
            Return [Properties].ContainsKey(name) OrElse Fields.ContainsKey(name) OrElse Methods.ContainsKey(name)
        End Function
    End Class

    ''' <summary>A resolved call: the chosen member plus its converted argument array.</summary>
    Friend NotInheritable Class LuaCall
        Friend ReadOnly Info As MethodBase
        Friend ReadOnly Args As Object()

        Friend Sub New(info As MethodBase, args As Object())
            Me.Info = info
            Me.Args = args
        End Sub
    End Class

    ''' <summary>Reflection scan, member cache and overload resolution for the CLR bridge.</summary>
    Friend Module LuaMembers

        Private ReadOnly m_instanceSets As New Dictionary(Of String, LuaMemberSet)(StringComparer.Ordinal)
        Private ReadOnly m_staticSets As New Dictionary(Of String, LuaMemberSet)(StringComparer.Ordinal)
        Private ReadOnly m_constructors As New Dictionary(Of String, List(Of ConstructorInfo))(StringComparer.Ordinal)
        Private ReadOnly m_gate As New Object()

        Friend Function InstanceSet(t As Type) As LuaMemberSet
            Dim key As String = CacheKey(t)
            SyncLock m_gate
                Dim cached As LuaMemberSet = Nothing
                If m_instanceSets.TryGetValue(key, cached) Then Return cached
                cached = Build(t, False)
                m_instanceSets(key) = cached
                Return cached
            End SyncLock
        End Function

        Friend Function StaticSet(t As Type) As LuaMemberSet
            Dim key As String = CacheKey(t)
            SyncLock m_gate
                Dim cached As LuaMemberSet = Nothing
                If m_staticSets.TryGetValue(key, cached) Then Return cached
                cached = Build(t, True)
                m_staticSets(key) = cached
                Return cached
            End SyncLock
        End Function

        Friend Function Constructors(t As Type) As List(Of ConstructorInfo)
            Dim key As String = CacheKey(t)
            SyncLock m_gate
                Dim cached As List(Of ConstructorInfo) = Nothing
                If m_constructors.TryGetValue(key, cached) Then Return cached
                Dim whitelist As Boolean = WhitelistFor(t)
                Dim result As New List(Of ConstructorInfo)()
                For Each constructor As ConstructorInfo In t.GetConstructors(BindingFlags.Public Or BindingFlags.Instance)
                    If IncludeMember(constructor, whitelist) Then result.Add(constructor)
                Next
                m_constructors(key) = result
                Return result
            End SyncLock
        End Function

        Friend Function ResolveMethod(candidates As List(Of MethodInfo), state As LuaState,
                                      arguments As LuaValue(), name As String) As LuaCall
            Dim bases As New List(Of MethodBase)()
            If candidates IsNot Nothing Then
                For Each method As MethodInfo In candidates
                    bases.Add(method)
                Next
            End If
            Return Resolve(bases, state, arguments, name)
        End Function

        Friend Function ResolveConstructor(candidates As List(Of ConstructorInfo), state As LuaState,
                                           arguments As LuaValue(), name As String) As LuaCall
            Dim bases As New List(Of MethodBase)()
            If candidates IsNot Nothing Then
                For Each constructor As ConstructorInfo In candidates
                    bases.Add(constructor)
                Next
            End If
            Return Resolve(bases, state, arguments, name)
        End Function

        ''' <summary>Pick a one-argument indexer whose key conversion is possible.</summary>
        Friend Function ResolveIndexer(candidates As List(Of PropertyInfo), state As LuaState,
                                       key As LuaValue, ByRef convertedKey As Object) As PropertyInfo
            Dim best As PropertyInfo = Nothing
            Dim bestScore As Integer = Integer.MaxValue
            For Each candidate As PropertyInfo In candidates
                Dim parameters As ParameterInfo() = candidate.GetIndexParameters()
                If parameters.Length <> 1 Then Continue For
                Dim candidateScore As Integer = LuaConvert.ConvertScore(state, key, parameters(0).ParameterType)
                If candidateScore < 0 OrElse candidateScore >= bestScore Then Continue For
                bestScore = candidateScore
                best = candidate
            Next
            If best Is Nothing Then Return Nothing
            convertedKey = LuaConvert.ToClr(state, key, best.GetIndexParameters()(0).ParameterType)
            Return best
        End Function

        Private Function Resolve(candidates As List(Of MethodBase), state As LuaState,
                                 arguments As LuaValue(), name As String) As LuaCall
            Dim args As LuaValue() = If(arguments, Array.Empty(Of LuaValue)())
            Dim best As MethodBase = Nothing
            Dim bestScore As Integer = Integer.MaxValue

            For Each candidate As MethodBase In candidates
                If Not Accepts(candidate, args.Length) Then Continue For
                Dim candidateScore As Integer = Score(candidate, state, args)
                If candidateScore < 0 OrElse candidateScore >= bestScore Then Continue For
                bestScore = candidateScore
                best = candidate
            Next

            If best Is Nothing Then Throw LuaConvert.NoOverload(name, candidates, args)
            Return New LuaCall(best, BindArgs(best, state, args))
        End Function

        Private Function Accepts(member As MethodBase, argumentCount As Integer) As Boolean
            Dim parameters As ParameterInfo() = member.GetParameters()
            If parameters.Length = 0 Then Return argumentCount = 0
            Dim required As Integer = 0
            For Each parameter As ParameterInfo In parameters
                If Not parameter.IsOptional Then required += 1
            Next
            If LuaConvert.HasParamArray(parameters(parameters.Length - 1)) Then
                Return argumentCount >= required - 1
            End If
            Return argumentCount >= required AndAlso argumentCount <= parameters.Length
        End Function

        Private Function Score(member As MethodBase, state As LuaState, arguments As LuaValue()) As Integer
            Dim parameters As ParameterInfo() = member.GetParameters()
            Dim isParamArray As Boolean = parameters.Length > 0 AndAlso
                                          LuaConvert.HasParamArray(parameters(parameters.Length - 1))
            Dim total As Integer = 0

            For i As Integer = 0 To arguments.Length - 1
                Dim target As Type
                If isParamArray AndAlso i >= parameters.Length - 1 Then
                    target = parameters(parameters.Length - 1).ParameterType.GetElementType()
                ElseIf i < parameters.Length Then
                    target = parameters(i).ParameterType
                Else
                    Return -1
                End If
                Dim part As Integer = LuaConvert.ConvertScore(state, arguments(i), target)
                If part < 0 Then Return -1
                total += part
            Next
            Return total
        End Function

        Private Function BindArgs(member As MethodBase, state As LuaState,
                                  arguments As LuaValue()) As Object()
            Dim parameters As ParameterInfo() = member.GetParameters()
            If parameters.Length = 0 Then Return Array.Empty(Of Object)()

            Dim isParamArray As Boolean = LuaConvert.HasParamArray(parameters(parameters.Length - 1))
            If isParamArray AndAlso arguments.Length = parameters.Length AndAlso
               LuaConvert.ConvertScore(state, arguments(arguments.Length - 1),
                                        parameters(parameters.Length - 1).ParameterType) >= 0 Then
                Dim direct(arguments.Length - 1) As Object
                For i As Integer = 0 To arguments.Length - 1
                    direct(i) = LuaConvert.ToClr(state, arguments(i), parameters(i).ParameterType)
                Next
                Return direct
            End If

            Dim bound(parameters.Length - 1) As Object
            For i As Integer = 0 To parameters.Length - 1
                If i < arguments.Length Then
                    If isParamArray AndAlso i = parameters.Length - 1 Then
                        bound(i) = BindParamArray(parameters(i), state, arguments, i)
                    Else
                        bound(i) = LuaConvert.ToClr(state, arguments(i), parameters(i).ParameterType)
                    End If
                ElseIf parameters(i).IsOptional Then
                    bound(i) = OptionalValue(parameters(i))
                Else
                    bound(i) = LuaConvert.DefaultValue(parameters(i).ParameterType)
                End If
            Next
            Return bound
        End Function

        Private Function BindParamArray(parameter As ParameterInfo, state As LuaState,
                                        arguments As LuaValue(), firstIndex As Integer) As Object
            Dim elementType As Type = parameter.ParameterType.GetElementType()
            Dim count As Integer = Math.Max(0, arguments.Length - firstIndex)
            Dim array As Array = Array.CreateInstance(elementType, count)
            For i As Integer = 0 To count - 1
                array.SetValue(LuaConvert.ToClr(state, arguments(firstIndex + i), elementType), i)
            Next
            Return array
        End Function

        Private Function OptionalValue(parameter As ParameterInfo) As Object
            Dim value As Object = parameter.DefaultValue
            If value Is Missing.Value OrElse value Is DBNull.Value OrElse
               (value Is Nothing AndAlso parameter.ParameterType.IsValueType) Then
                Return LuaConvert.DefaultValue(parameter.ParameterType)
            End If
            Return value
        End Function

        ' ======================================================== scan

        Private Function CacheKey(t As Type) As String
            Return t.AssemblyQualifiedName & "|" & If(LuaInterop.ExplicitOnly, "explicit", "default")
        End Function

        Private Function Build(t As Type, isStatic As Boolean) As LuaMemberSet
            Dim result As New LuaMemberSet()
            Dim flags As BindingFlags = BindingFlags.Public Or
                                        If(isStatic, BindingFlags.Static, BindingFlags.Instance)
            If isStatic Then flags = flags Or BindingFlags.FlattenHierarchy
            Dim whitelist As Boolean = WhitelistFor(t)

            For Each [property] As PropertyInfo In t.GetProperties(flags)
                Dim parameters As ParameterInfo() = [property].GetIndexParameters()
                If parameters.Length > 0 Then
                    If IncludeMember([property], whitelist) Then result.Indexers.Add([property])
                    Continue For
                End If
                If Not IncludeMember([property], whitelist) Then Continue For
                Dim name As String = MemberName([property], [property].Name)
                If result.Properties.ContainsKey(name) OrElse result.Fields.ContainsKey(name) Then Continue For
                result.Properties(name) = [property]
                result.Names.Add(name)
            Next

            For Each field As FieldInfo In t.GetFields(flags)
                If Not IncludeMember(field, whitelist) Then Continue For
                Dim name As String = MemberName(field, field.Name)
                If result.Properties.ContainsKey(name) OrElse result.Fields.ContainsKey(name) Then Continue For
                result.Fields(name) = field
                result.Names.Add(name)
            Next

            For Each method As MethodInfo In t.GetMethods(flags)
                If method.IsSpecialName Then Continue For
                If Not IncludeMember(method, whitelist) Then Continue For
                Dim name As String = MemberName(method, method.Name)
                Dim methodList As List(Of MethodInfo) = Nothing
                If Not result.Methods.TryGetValue(name, methodList) Then
                    methodList = New List(Of MethodInfo)()
                    result.Methods(name) = methodList
                End If
                methodList.Add(method)
            Next
            Return result
        End Function

        Private Function WhitelistFor(t As Type) As Boolean
            If LuaInterop.ExplicitOnly Then Return True
            For Each member As MemberInfo In t.GetMembers(BindingFlags.Public Or BindingFlags.Instance Or
                                                          BindingFlags.Static Or BindingFlags.FlattenHierarchy)
                If HasAttribute(member, GetType(LuaExposeAttribute)) Then Return True
            Next
            Return False
        End Function

        Private Function IncludeMember(member As MemberInfo, whitelist As Boolean) As Boolean
            If HasAttribute(member, GetType(LuaIgnoreAttribute)) Then Return False
            If whitelist Then Return HasAttribute(member, GetType(LuaExposeAttribute))
            Return True
        End Function

        Private Function HasAttribute(member As MemberInfo, attributeType As Type) As Boolean
            Return member.GetCustomAttributes(attributeType, True).Length > 0
        End Function

        Private Function MemberName(member As MemberInfo, fallback As String) As String
            For Each attribute As Object In member.GetCustomAttributes(GetType(LuaNameAttribute), True)
                Dim named As LuaNameAttribute = TryCast(attribute, LuaNameAttribute)
                If named IsNot Nothing AndAlso Not String.IsNullOrEmpty(named.Name) Then Return named.Name
            Next
            Return fallback
        End Function

    End Module

End Namespace
