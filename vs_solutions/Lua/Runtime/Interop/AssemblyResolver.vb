Option Strict On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Runtime.Loader
Imports Lua.Runtime

Namespace Runtime.Interop

    ''' <summary>
    ''' Assembly resolution for <c>require("x.dll")</c>, <c>clr.load</c> and
    ''' <c>import ... from "x.dll"</c>. Explicit paths, already loaded assemblies,
    ''' Assembly.Load, script/base/libs probe roots and the host callback are all tried.
    ''' </summary>
    Friend Module AssemblyResolver

        Private ReadOnly m_assemblies As New Dictionary(Of String, Assembly)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly m_types As New Dictionary(Of String, Type)(StringComparer.OrdinalIgnoreCase)
        Private ReadOnly m_probeDirectories As New List(Of String)()
        Private ReadOnly m_searchPaths As New List(Of String)()
        Private ReadOnly m_gate As New Object()
        Private m_resolvingHooked As Boolean

        Friend Sub AddSearchPath(path As String)
            If String.IsNullOrWhiteSpace(path) Then Return
            Dim full As String = Nothing
            Try
                full = System.IO.Path.GetFullPath(path)
            Catch ex As Exception
                full = path
            End Try
            SyncLock m_gate
                If Not m_searchPaths.Contains(full) Then m_searchPaths.Add(full)
            End SyncLock
        End Sub

        Friend Function GetSearchPaths() As List(Of String)
            SyncLock m_gate
                Return New List(Of String)(m_searchPaths)
            End SyncLock
        End Function

        Friend Function Resolve(state As LuaState, specifier As String) As Assembly
            Dim spec As String = If(specifier, "").Trim()
            If spec.Length = 0 Then Throw Failure("an assembly specifier is required")

            Dim key As String = CacheKey(state, spec)
            SyncLock m_gate
                Dim cached As Assembly = Nothing
                If m_assemblies.TryGetValue(key, cached) Then Return cached
            End SyncLock

            Dim tried As New List(Of String)()
            Dim found As Assembly = Nothing

            Dim explicitPath As String = ResolveExistingPath(state, spec)
            If explicitPath IsNot Nothing Then
                tried.Add(explicitPath)
                Try
                    found = Assembly.LoadFrom(explicitPath)
                    Call AddProbeDirectory(explicitPath)
                Catch ex As Exception
                    Throw Failure("cannot load assembly '" & spec & "' from '" & explicitPath & "': " & ex.Message)
                End Try
            End If

            If found Is Nothing Then
                found = FindLoaded(spec)
                If found IsNot Nothing Then tried.Add("already loaded assembly " & found.GetName().Name)
            End If

            If found Is Nothing Then
                Dim bare As String = BareAssemblyName(spec)
                tried.Add("Assembly.Load(" & bare & ")")
                Try
                    found = Assembly.Load(New AssemblyName(bare))
                Catch ex As Exception
                    ' fall through to the explicit probe roots and host callbacks
                End Try
            End If

            If found Is Nothing Then
                For Each folder As String In SearchRoots(state)
                    Dim candidate As String = System.IO.Path.Combine(folder, BareAssemblyName(spec) & ".dll")
                    Call tried.Add(candidate)
                    If Not File.Exists(candidate) Then Continue For
                    Try
                        found = Assembly.LoadFrom(candidate)
                        Call AddProbeDirectory(candidate)
                    Catch ex As Exception
                        found = Nothing
                    End Try
                    If found IsNot Nothing Then Exit For
                Next
            End If

            If found Is Nothing AndAlso state IsNot Nothing AndAlso state.ResolveAssembly IsNot Nothing Then
                tried.Add("LuaState.ResolveAssembly callback")
                Try
                    Dim resolved As Object = state.ResolveAssembly(spec)
                    found = TryCast(resolved, Assembly)
                    If found Is Nothing AndAlso TypeOf resolved Is String AndAlso
                       Not String.Equals(CStr(resolved), spec, StringComparison.OrdinalIgnoreCase) Then
                        found = Resolve(state, CStr(resolved))
                    End If
                Catch ex As LuaError
                    Throw
                Catch ex As Exception
                    found = Nothing
                End Try
            End If

            If found Is Nothing AndAlso LuaInterop.ResolveAssembly IsNot Nothing Then
                tried.Add("LuaInterop.ResolveAssembly callback")
                Try
                    Dim resolved As Object = LuaInterop.ResolveAssembly(spec)
                    found = TryCast(resolved, Assembly)
                Catch ex As Exception
                    found = Nothing
                End Try
            End If

            If found Is Nothing Then
                Throw Failure("cannot load assembly '" & spec & "'; tried: " & String.Join(", ", tried.ToArray()))
            End If

            SyncLock m_gate
                m_assemblies(key) = found
            End SyncLock
            Return found
        End Function

        ''' <summary>Public types of a namespace as a Lua table of simple type names.</summary>
        Friend Function ImportNamespace(state As LuaState, namespaceName As String,
                                        specifier As String,
                                        Optional throwIfEmpty As Boolean = True) As LuaTable
            Dim ns As String = If(namespaceName, "").Trim()
            If ns.Length = 0 Then Throw Failure("a namespace name is required")

            Dim assembly As Assembly = Resolve(state, specifier)
            Dim result As New LuaTable()
            For Each t As Type In ExportedTypes(assembly)
                If t.IsNested OrElse t.IsGenericTypeDefinition Then Continue For
                If Not String.Equals(t.Namespace, ns, StringComparison.Ordinal) Then Continue For
                If result.RawGet(LuaValue.FromString(t.Name)).IsNil Then
                    result.RawSet(LuaValue.FromString(t.Name), LuaInterop.WrapType(t))
                End If
            Next

            If throwIfEmpty AndAlso result.Count = 0 Then
                Throw Failure("namespace '" & ns & "' has no public types in '" & assembly.GetName().Name & "'")
            End If
            Return result
        End Function

        ''' <summary>Find a type by full name, then by simple name, in one or all assemblies.</summary>
        Friend Function FindType(state As LuaState, name As String, specifier As String,
                                 ByRef assembly As Assembly) As Type
            Dim fullName As String = If(name, "").Trim()
            If fullName.Length = 0 Then Return Nothing

            Dim key As String = If(specifier, "").Trim() & "|" & fullName
            SyncLock m_gate
                Dim cached As Type = Nothing
                If m_types.TryGetValue(key, cached) Then
                    assembly = cached.Assembly
                    Return cached
                End If
            End SyncLock

            Dim target As Assembly = Nothing
            If Not String.IsNullOrWhiteSpace(specifier) Then target = Resolve(state, specifier)

            Dim direct As Type = Nothing
            If target IsNot Nothing Then
                direct = target.GetType(fullName, False, True)
            Else
                For Each loaded As Assembly In AppDomain.CurrentDomain.GetAssemblies()
                    Try
                        direct = loaded.GetType(fullName, False, True)
                    Catch ex As Exception
                        direct = Nothing
                    End Try
                    If direct IsNot Nothing Then
                        target = loaded
                        Exit For
                    End If
                Next
            End If

            If direct Is Nothing Then
                Dim assemblies As IEnumerable(Of Assembly)
                If target IsNot Nothing Then
                    assemblies = New Assembly() {target}
                Else
                    assemblies = AppDomain.CurrentDomain.GetAssemblies()
                End If
                For Each candidateAssembly As Assembly In assemblies
                    For Each candidate As Type In ExportedTypes(candidateAssembly)
                        If String.Equals(candidate.FullName, fullName, StringComparison.OrdinalIgnoreCase) OrElse
                           String.Equals(candidate.Name, fullName, StringComparison.OrdinalIgnoreCase) Then
                            direct = candidate
                            target = candidateAssembly
                            Exit For
                        End If
                    Next
                    If direct IsNot Nothing Then Exit For
                Next
            End If

            If direct Is Nothing Then Return Nothing
            assembly = target

            SyncLock m_gate
                m_types(key) = direct
            End SyncLock
            Return direct
        End Function

        ''' <summary>A script-facing view of one assembly: name, location, types and namespaces.</summary>
        Friend Function LoadAssemblyTable(state As LuaState, specifier As String) As LuaTable
            Dim assembly As Assembly = Resolve(state, specifier)
            Dim result As New LuaTable()
            result.RawSet(LuaValue.FromString("name"), LuaValue.FromString(assembly.GetName().Name))
            result.RawSet(LuaValue.FromString("fullName"), LuaValue.FromString(assembly.FullName))
            Dim location As String = Nothing
            Try
                location = assembly.Location
            Catch ex As Exception
                location = ""
            End Try
            result.RawSet(LuaValue.FromString("location"), LuaValue.FromString(location))

            Dim typeTable As New LuaTable()
            Dim namespaceTable As New LuaTable()
            For Each t As Type In ExportedTypes(assembly)
                If t.IsNested Then Continue For
                If Not typeTable.RawGet(LuaValue.FromString(t.FullName)).IsNil Then Continue For
                typeTable.RawSet(LuaValue.FromString(t.FullName), LuaInterop.WrapType(t))
                If Not String.IsNullOrEmpty(t.Namespace) Then
                    Dim key As LuaValue = LuaValue.FromString(t.Namespace)
                    Dim bucket As LuaTable = Nothing
                    If namespaceTable.RawGet(key).Kind = LuaValueKind.TableValue Then
                        bucket = namespaceTable.RawGet(key).AsTable
                    Else
                        bucket = New LuaTable()
                        namespaceTable.RawSet(key, LuaValue.FromTable(bucket))
                    End If
                    If bucket.RawGet(LuaValue.FromString(t.Name)).IsNil Then
                        bucket.RawSet(LuaValue.FromString(t.Name), LuaInterop.WrapType(t))
                    End If
                End If
            Next

            result.RawSet(LuaValue.FromString("types"), LuaValue.FromTable(typeTable))
            result.RawSet(LuaValue.FromString("namespaces"), LuaValue.FromTable(namespaceTable))
            Return result
        End Function

        Friend Function LoadedTypeTable(state As LuaState) As LuaTable
            Dim result As New LuaTable()
            For Each loaded As Assembly In AppDomain.CurrentDomain.GetAssemblies()
                For Each t As Type In ExportedTypes(loaded)
                    If t.IsNested OrElse t.IsGenericTypeDefinition Then Continue For
                    If result.RawGet(LuaValue.FromString(t.FullName)).IsNil Then
                        result.RawSet(LuaValue.FromString(t.FullName), LuaInterop.WrapType(t))
                    End If
                Next
            Next
            Return result
        End Function

        Friend Sub Clear()
            SyncLock m_gate
                m_assemblies.Clear()
                m_types.Clear()
            End SyncLock
        End Sub

        ' ======================================================== probing

        Private Function ExportedTypes(assembly As Assembly) As IEnumerable(Of Type)
            Dim exported As Type() = Nothing
            Try
                exported = assembly.GetExportedTypes()
            Catch ex As ReflectionTypeLoadException
                exported = ex.Types
            Catch ex As Exception
                Return Array.Empty(Of Type)()
            End Try
            Dim result As New List(Of Type)()
            If exported IsNot Nothing Then
                For Each t As Type In exported
                    If t IsNot Nothing Then result.Add(t)
                Next
            End If
            Return result
        End Function

        Private Function CacheKey(state As LuaState, spec As String) As String
            Dim baseDirectory As String = If(state Is Nothing, AppContext.BaseDirectory, state.BaseDirectory)
            Return If(baseDirectory, "") & "|" & spec
        End Function

        Private Function FindLoaded(spec As String) As Assembly
            Dim wanted As String = BareAssemblyName(spec)
            For Each assembly As Assembly In AppDomain.CurrentDomain.GetAssemblies()
                If String.Equals(assembly.GetName().Name, wanted, StringComparison.OrdinalIgnoreCase) Then Return assembly
                Dim path As String = Nothing
                Try
                    path = assembly.Location
                Catch ex As Exception
                    Continue For
                End Try
                If Not String.IsNullOrEmpty(path) AndAlso
                   String.Equals(System.IO.Path.GetFileNameWithoutExtension(path), wanted, StringComparison.OrdinalIgnoreCase) Then
                    Return assembly
                End If
            Next
            Return Nothing
        End Function

        Private Function ResolveExistingPath(state As LuaState, spec As String) As String
            If Not LooksLikeAssembly(spec) Then Return Nothing
            Dim names As String() = If(spec.EndsWith(".dll", StringComparison.OrdinalIgnoreCase),
                                       New String() {spec},
                                       New String() {spec, spec & ".dll"})

            If System.IO.Path.IsPathRooted(spec) Then
                For Each name As String In names
                    If File.Exists(name) Then Return System.IO.Path.GetFullPath(name)
                Next
                Return Nothing
            End If

            For Each folder As String In SearchRoots(state)
                For Each name As String In names
                    Dim candidate As String = System.IO.Path.Combine(folder, name)
                    If File.Exists(candidate) Then Return System.IO.Path.GetFullPath(candidate)
                Next
            Next
            Return Nothing
        End Function

        Friend Function SearchRoots(state As LuaState) As String()
            Dim roots As New List(Of String)()
            If state IsNot Nothing Then
                Call AddRoot(roots, state.BaseDirectory)
                For Each path As String In state.SearchPaths
                    Call AddRoot(roots, path)
                Next
            End If

            Dim application As String = AppContext.BaseDirectory
            Call AddRoot(roots, application)
            Call AddRoot(roots, SafeCombine(application, "libs"))
            Call AddRoot(roots, SafeCombine(SafeCombine(application, ".."), "libs"))
            For Each path As String In GetSearchPaths()
                Call AddRoot(roots, path)
            Next
            Return roots.ToArray()
        End Function

        Private Sub AddRoot(roots As List(Of String), folder As String)
            If String.IsNullOrWhiteSpace(folder) Then Return
            Dim full As String
            Try
                full = System.IO.Path.GetFullPath(folder)
            Catch ex As Exception
                full = folder
            End Try
            For Each existing As String In roots
                If String.Equals(existing, full, StringComparison.OrdinalIgnoreCase) Then Return
            Next
            roots.Add(full)
        End Sub

        Private Function SafeCombine(root As String, name As String) As String
            If String.IsNullOrEmpty(root) Then Return Nothing
            Try
                Return System.IO.Path.Combine(root, name)
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        Private Function LooksLikeAssembly(spec As String) As Boolean
            If String.IsNullOrWhiteSpace(spec) Then Return False
            Select Case System.IO.Path.GetExtension(spec).ToLowerInvariant()
                Case ".lua", ".js", ".mjs", ".cjs", ".json", ".ts"
                    Return False
                Case Else
                    Return True
            End Select
        End Function

        Private Function BareAssemblyName(spec As String) As String
            Dim name As String = System.IO.Path.GetFileName(If(spec, ""))
            If name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) Then
                name = name.Substring(0, name.Length - 4)
            End If
            Return name
        End Function

        Private Sub AddProbeDirectory(dllPath As String)
            Dim fullPath As String = Nothing
            Dim folder As String = Nothing
            Try
                fullPath = System.IO.Path.GetFullPath(dllPath)
                folder = System.IO.Path.GetDirectoryName(fullPath)
            Catch ex As Exception
                Return
            End Try
            If String.IsNullOrEmpty(folder) Then Return

            SyncLock m_gate
                If Not m_probeDirectories.Contains(folder) Then m_probeDirectories.Insert(0, folder)
                If Not m_resolvingHooked Then
                    AddHandler AssemblyLoadContext.Default.Resolving, AddressOf OnResolving
                    AddHandler AssemblyLoadContext.Default.ResolvingUnmanagedDll, AddressOf OnResolveNative
                    m_resolvingHooked = True
                End If
            End SyncLock
        End Sub

        Private Function ProbeDirectories() As String()
            SyncLock m_gate
                Return m_probeDirectories.ToArray()
            End SyncLock
        End Function

        Private Function OnResolving(context As AssemblyLoadContext, name As AssemblyName) As Assembly
            Dim candidates As New List(Of String)()
            For Each folder As String In ProbeDirectories()
                candidates.Add(System.IO.Path.Combine(folder, name.Name & ".dll"))
            Next
            For Each folder As String In SearchRoots(Nothing)
                candidates.Add(System.IO.Path.Combine(folder, name.Name & ".dll"))
            Next

            For Each candidate As String In candidates
                If Not File.Exists(candidate) Then Continue For
                Try
                    Return context.LoadFromAssemblyPath(System.IO.Path.GetFullPath(candidate))
                Catch ex As Exception
                    ' probe the next candidate
                End Try
            Next
            Return Nothing
        End Function

        Private Function OnResolveNative(assembly As Assembly, libraryName As String) As IntPtr
            Dim fileName As String = libraryName
            If Not fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) Then fileName &= ".dll"

            Dim candidates As New List(Of String)()
            For Each folder As String In ProbeDirectories()
                candidates.Add(System.IO.Path.Combine(folder, fileName))
                Dim runtimes As String = System.IO.Path.Combine(folder, "runtimes")
                If Not Directory.Exists(runtimes) Then Continue For
                Try
                    For Each rid As String In Directory.GetDirectories(runtimes)
                        candidates.Add(System.IO.Path.Combine(rid, "native", fileName))
                    Next
                Catch ex As Exception
                    ' an unreadable runtimes folder is simply skipped
                End Try
            Next

            For Each candidate As String In candidates
                If Not File.Exists(candidate) Then Continue For
                Dim handle As IntPtr = IntPtr.Zero
                If NativeLibrary.TryLoad(candidate, handle) Then Return handle
            Next
            Return IntPtr.Zero
        End Function

        Private Function Failure(message As String) As LuaError
            Return LuaError.FromMessage(message)
        End Function

    End Module

End Namespace
