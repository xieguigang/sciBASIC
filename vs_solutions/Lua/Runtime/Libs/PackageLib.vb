Option Strict On
Imports System.Globalization
Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Language
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Runtime.Interop

Namespace Runtime.Libs

    Public NotInheritable Class PackageLib
        Private Sub New()
        End Sub

        Public Shared Sub Install(state As LuaState)
            Dim packageTable As New LuaTable()
            Dim loaded As New LuaTable()
            Dim preload As New LuaTable()
            Dim searchers As New LuaTable()

            packageTable.RawSet(LuaValue.FromString("loaded"), LuaValue.FromTable(loaded))
            packageTable.RawSet(LuaValue.FromString("preload"), LuaValue.FromTable(preload))
            packageTable.RawSet(LuaValue.FromString("searchers"), LuaValue.FromTable(searchers))
            packageTable.RawSet(LuaValue.FromString("path"), LuaValue.FromString(DefaultPath(state)))
            packageTable.RawSet(LuaValue.FromString("cpath"), LuaValue.FromString(""))
            packageTable.RawSet(LuaValue.FromString("config"), LuaValue.FromString("/;"))

            LibHelpers.AddFunction(packageTable, "searchpath",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim pathValue = RuntimeHelpers.StringAt(args, 1).Text
                    Dim name = RuntimeHelpers.StringAt(args, 2).Text
                    Dim separator = RuntimeHelpers.OptionalString(args, 3, ".")
                    Dim replacement = RuntimeHelpers.OptionalString(args, 4, If(separator = ".", "/", separator))
                    Dim found = SearchPath(host, pathValue, name, separator, replacement)
                    If found Is Nothing Then
                        Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString("no file '" & name & "' in path"))
                    End If
                    Return LibHelpers.Values(LuaValue.FromString(found))
                End Function)

            LibHelpers.AddFunction(packageTable, "loadlib",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim libraryName = RuntimeHelpers.StringAt(args, 1).Text
                    Dim symbol = RuntimeHelpers.StringAt(args, 2).Text
                    If host.ResolveAssembly IsNot Nothing Then
                        Dim resolved = host.ResolveAssembly(libraryName)
                        If resolved IsNot Nothing Then Return LuaInterop.Wrap(host, resolved)
                    End If
                    Return LibHelpers.Values(LuaValue.Nil, LuaValue.FromString("cannot load library '" & libraryName & "'"))
                End Function)

            LibHelpers.AddFunction(searchers, "1",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim name = RuntimeHelpers.StringAt(args, 1).Text
                    Dim loader = preload.RawGet(LuaValue.FromString(name))
                    If loader.IsNil Then Return LibHelpers.Values(LuaValue.FromString("\n\tno field package.preload['" & name & "']"))
                    Return LibHelpers.Values(loader)
                End Function)

            LibHelpers.AddFunction(searchers, "2",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim name = RuntimeHelpers.StringAt(args, 1).Text
                    Dim pathValue = packageTable.RawGet(LuaValue.FromString("path")).AsString.Text
                    Dim found = SearchPath(host, pathValue, name, ".", "/")
                    If found Is Nothing Then Return LibHelpers.Values(LuaValue.FromString("\n\tno file '" & name & "' in package.path"))
                    Return LibHelpers.Values(LoadFile(host, found, "@" & found))
                End Function)

            LibHelpers.AddFunction(searchers, "3",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Return LibHelpers.Values(LuaValue.FromString("\n\tno C searcher available"))
                End Function)

            Dim interopSearcher As New LuaNativeFunction("searcher-4",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim name = RuntimeHelpers.StringAt(args, 1).Text
                    Dim interopValue As LuaValue = LuaValue.Nil
                    If LuaInterop.TryRequire(host, name, interopValue) Then
                        Return LibHelpers.Values(LuaValue.FromNative("interop:" & name,
                            Function(loaderState As LuaState, loaderArgs As LuaValue()) As LuaValue()
                                Return LibHelpers.Values(interopValue)
                            End Function))
                    End If
                    Return LibHelpers.Values(LuaValue.FromString("\n\tno interop module '" & name & "'"))
                End Function)
            LibHelpers.AddValue(searchers, "4", LuaValue.FromCallable(interopSearcher))

            For i = 1 To 4
                searchers.RawSet(LuaValue.FromInteger(CLng(i)), searchers.RawGet(LuaValue.FromString(i.ToString(CultureInfo.InvariantCulture))))
            Next

            LibHelpers.AddFunction(state.Globals, "require",
                Function(host As LuaState, args As LuaValue()) As LuaValue()
                    Dim name = RuntimeHelpers.StringAt(args, 1).Text
                    Dim existing = loaded.RawGet(LuaValue.FromString(name))
                    If Not existing.IsNil Then Return LibHelpers.Values(existing)

                    Dim loader As LuaValue = LuaValue.Nil
                    Dim messages As New List(Of String)()
                    For i = 1 To searchers.Count
                        Dim searcher = searchers.RawGet(LuaValue.FromInteger(CLng(i)))
                        If searcher.IsNil Then Continue For
                        Dim results = Evaluator.InvokeCallable(host, searcher, New LuaValue() {LuaValue.FromString(name)})
                        If results.Length > 0 AndAlso results(0).Kind = LuaValueKind.FunctionValue Then
                            loader = results(0)
                            Exit For
                        End If
                        If results.Length > 0 AndAlso results(0).IsString Then messages.Add(results(0).AsString.Text)
                    Next

                    Dim directModule As LuaValue = LuaValue.Nil
                    If loader.IsNil Then
                        Dim interopValue As LuaValue = LuaValue.Nil
                        If LuaInterop.TryRequire(host, name, interopValue) Then directModule = interopValue
                    End If
                    If loader.IsNil AndAlso directModule.IsNil Then Throw LuaError.FromMessage("module '" & name & "' not found:" & String.Concat(messages))

                    Dim moduleValue As LuaValue
                    If loader.IsNil Then
                        moduleValue = directModule
                    Else
                        moduleValue = Metamethods.First(Evaluator.InvokeCallable(host, loader, New LuaValue() {LuaValue.FromString(name)}))
                    End If
                    If moduleValue.IsNil Then moduleValue = LuaValue.FromBoolean(True)
                    loaded.RawSet(LuaValue.FromString(name), moduleValue)
                    Return LibHelpers.Values(moduleValue)
                End Function)

            state.Globals.RawSet(LuaValue.FromString("package"), LuaValue.FromTable(packageTable))
        End Sub

        Private Shared Function DefaultPath(state As LuaState) As String
            Dim templates As New List(Of String)()
            For Each directory In state.SearchPaths
                templates.Add(System.IO.Path.Combine(directory, "?.lua"))
            Next
            templates.Add(System.IO.Path.Combine(state.BaseDirectory, "?.lua"))
            templates.Add(System.IO.Path.Combine(state.BaseDirectory, "?", "init.lua"))
            Return String.Join(";", templates.ToArray())
        End Function

        Private Shared Function SearchPath(state As LuaState, pathValue As String, name As String,
                                           separator As String, replacement As String) As String
            Dim fileName = If(String.IsNullOrEmpty(separator), name, name.Replace(separator, replacement))
            For Each template In pathValue.Split(";"c)
                If template.Length = 0 Then Continue For
                Dim candidate = System.IO.Path.Combine(state.BaseDirectory, template.Replace("?"c, fileName))
                If File.Exists(candidate) Then Return candidate
            Next
            Return Nothing
        End Function

        Private Shared Function LoadFile(state As LuaState, path As String, chunkName As String) As LuaValue
            Dim chunk = Parser.Parse(File.ReadAllText(path), chunkName)
            Return LuaValue.FromCallable(New LuaClosure(chunk, state.Globals, chunkName))
        End Function
    End Class

End Namespace
