Option Strict On
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Runtime.Loader
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Language
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Runtime
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Runtime.Interop

Module Program

    Private Const PrimaryPrompt As String = "> "
    Private Const ContinuePrompt As String = "... "
    Private Const ReplSource As String = "[repl]"

    Private NotInheritable Class CliOptions
        Public Property Traceback As Boolean = False
        Public Property InlineCode As String = Nothing
        Public Property ScriptPath As String = Nothing
        Public ReadOnly Property ScriptArguments As New List(Of String)()
        Public ReadOnly Property Assemblies As New List(Of String)()
        Public ReadOnly Property SearchDirectories As New List(Of String)()
    End Class

    Sub Main(args As String())
        Call InstallNativeLibraryResolver()

        Dim options As CliOptions = ParseArgs(args)
        If options Is Nothing Then Return

        If options.ScriptPath IsNot Nothing Then
            Call RunScript(options)
            Return
        End If
        If options.InlineCode IsNot Nothing Then
            Call RunInline(options)
            Return
        End If
        Call RunRepl(options)
    End Sub

    ''' <summary>
    ''' 让本宿主也能加载 ``runtimes/&lt;rid&gt;/native`` 下的原生库。
    ''' <para>
    ''' 脚本通过 ``import ... from "dll"`` 加载的托管程序集不在本程序的 deps.json 里，
    ''' 它们的原生依赖（例如绘图用的 SkiaSharp 的 ``libSkiaSharp.dll``）不会被运行时自动定位；
    ''' 这里挂一个全局回调，按 nuget 的 runtime 布局再找一次。
    ''' </para>
    ''' </summary>
    Private Sub InstallNativeLibraryResolver()
        Dim root As String = AppContext.BaseDirectory
        Dim packages As String = Path.Combine(root, "runtimes")
        Dim ridFolder As String = Path.Combine(packages, RuntimeInformation.RuntimeIdentifier, "native")

        ' 先把 nuget runtime 布局里属于当前 RID 的原生库加载进来：脚本加载的托管程序集
        ' 不在本程序的 deps.json 里，DllImport 只会按 PATH 搜索，很容易命中系统里
        ' 另一个不兼容的旧版本（例如 SkiaSharp 的 native 88.x vs managed 3.x）。
        If Directory.Exists(ridFolder) Then
            For Each library As String In Directory.EnumerateFiles(ridFolder, "*.dll")
                Try
                    Call NativeLibrary.Load(library)
                Catch ex As Exception
                    ' 个别原生库可能缺少系统依赖，加载失败不影响其它库
                End Try
            Next
        End If

        AddHandler AssemblyLoadContext.Default.ResolvingUnmanagedDll,
            Function(assembly As Reflection.Assembly, libraryName As String) As IntPtr
                If Not Directory.Exists(packages) Then Return IntPtr.Zero

                Dim candidate As String = Path.Combine(ridFolder, libraryName & ".dll")
                If File.Exists(candidate) Then Return NativeLibrary.Load(candidate)

                For Each folder As String In Directory.EnumerateDirectories(packages)
                    candidate = Path.Combine(folder, "native", libraryName & ".dll")

                    If File.Exists(candidate) Then Return NativeLibrary.Load(candidate)
                Next

                Return IntPtr.Zero
            End Function
    End Sub

    ' ===================== command line =====================

    Private Function ParseArgs(args As String()) As CliOptions
        Dim result As New CliOptions()
        Dim i As Integer = 0

        While i < args.Length
            Dim arg As String = args(i)
            Select Case arg
                Case "-e"
                    If i + 1 >= args.Length Then
                        Call Console.Error.WriteLine("lua: -e requires a code string")
                        Environment.ExitCode = 1
                        Return Nothing
                    End If
                    result.InlineCode = args(i + 1)
                    i += 2
                    Continue While
                Case "--assembly"
                    If i + 1 >= args.Length Then
                        Call Console.Error.WriteLine("lua: --assembly requires a dll path")
                        Environment.ExitCode = 1
                        Return Nothing
                    End If
                    result.Assemblies.Add(args(i + 1))
                    i += 2
                    Continue While
                Case "--search"
                    If i + 1 >= args.Length Then
                        Call Console.Error.WriteLine("lua: --search requires a directory")
                        Environment.ExitCode = 1
                        Return Nothing
                    End If
                    result.SearchDirectories.Add(args(i + 1))
                    i += 2
                    Continue While
                Case "--traceback"
                    result.Traceback = True
                    i += 1
                    Continue While
                Case "--version"
                    Call Console.WriteLine(VersionText())
                    Return Nothing
                Case "-h", "--help", "/?"
                    Call PrintUsage(Console.Out)
                    Return Nothing
                Case "--"
                    i += 1
                    While i < args.Length
                        result.ScriptArguments.Add(args(i))
                        i += 1
                    End While
                    Exit While
            End Select

            If result.ScriptPath Is Nothing Then
                result.ScriptPath = arg
            Else
                result.ScriptArguments.Add(arg)
            End If
            i += 1
        End While

        Return result
    End Function

    Private Sub PrintUsage(output As TextWriter)
        Call output.WriteLine("Lua running on .NET CLR")
        Call output.WriteLine()
        Call output.WriteLine("Usage:")
        Call output.WriteLine("  lua script.lua [args...] [--assembly dll] [--search dir] [--traceback]")
        Call output.WriteLine("  lua -e ""code"" [args...]")
        Call output.WriteLine("  lua                         start an interactive REPL")
        Call output.WriteLine("  lua --version               print the engine version")
        Call output.WriteLine("  lua --help                 show this help")
        Call output.WriteLine()
        Call output.WriteLine("REPL commands: .help, .exit, .clear, .version, .reset")
    End Sub

    ' ===================== execution =====================

    Private Sub RunScript(options As CliOptions)
        Dim scriptPath As String = Nothing
        Try
            scriptPath = System.IO.Path.GetFullPath(options.ScriptPath)
        Catch ex As Exception
            Call Console.Error.WriteLine("lua: invalid script path '" & options.ScriptPath & "': " & ex.Message)
            Environment.ExitCode = 1
            Return
        End Try

        Dim scriptDirectory As String = System.IO.Path.GetDirectoryName(scriptPath)
        Dim engine As New Interpreter()

        Try
            Call Configure(engine, options, scriptDirectory, scriptPath)
            Dim source As String = File.ReadAllText(scriptPath, Encoding.UTF8)
            Call engine.Evaluate(source, "@" & scriptPath)
        Catch ex As Exception
            Call ReportError(ex, engine.State, options.Traceback, "@" & scriptPath)
            Environment.ExitCode = 1
        End Try
    End Sub

    Private Sub RunInline(options As CliOptions)
        Dim engine As New Interpreter()

        Try
            Call Configure(engine, options, System.Environment.CurrentDirectory, "-e")
            Call engine.Evaluate(options.InlineCode, "=(command line)")
        Catch ex As Exception
            Call ReportError(ex, engine.State, options.Traceback, "=(command line)")
            Environment.ExitCode = 1
        End Try
    End Sub

    Private Sub Configure(engine As Interpreter, options As CliOptions,
                          baseDirectory As String, executableName As String)
        Dim state As LuaState = engine.State
        If Not String.IsNullOrEmpty(baseDirectory) Then state.BaseDirectory = baseDirectory

        If Not String.IsNullOrEmpty(baseDirectory) Then state.AddSearchPath(baseDirectory)
        For Each directory As String In options.SearchDirectories
            Dim full As String = directory
            Try
                full = System.IO.Path.GetFullPath(directory)
            Catch ex As Exception
                ' keep the raw path; the resolver will try it as given
            End Try
            state.AddSearchPath(full)
            LuaInterop.AddAssemblySearchPath(full)
        Next

        For Each assemblyPath As String In options.Assemblies
            Dim full As String = assemblyPath
            Try
                full = System.IO.Path.GetFullPath(assemblyPath)
                Dim folder As String = System.IO.Path.GetDirectoryName(full)
                If Not String.IsNullOrEmpty(folder) Then
                    state.AddSearchPath(folder)
                    LuaInterop.AddAssemblySearchPath(folder)
                End If
            Catch ex As Exception
                full = assemblyPath
            End Try
            Call LuaInterop.LoadAssembly(state, full)
        Next

        Call SetArgumentTable(state, executableName, options.ScriptArguments)
    End Sub

    Private Sub SetArgumentTable(state As LuaState, executableName As String,
                                 arguments As List(Of String))
        Dim argTable As New LuaTable()
        argTable.RawSet(LuaValue.FromInteger(0L), LuaValue.FromString(executableName))
        For i As Integer = 0 To arguments.Count - 1
            argTable.RawSet(LuaValue.FromInteger(CLng(i + 1)), LuaValue.FromString(arguments(i)))
        Next
        state.Globals.RawSet(LuaValue.FromString("arg"), LuaValue.FromTable(argTable))
    End Sub

    Private Sub ReportError(ex As Exception, state As LuaState,
                            forceTraceback As Boolean, source As String)
        Call Console.Error.WriteLine("lua: " & ex.Message)

        Dim luaError As LuaError = TryCast(ex, LuaError)
        Dim trace As String = If(luaError IsNot Nothing, luaError.Traceback, "")
        If String.IsNullOrEmpty(trace) Then trace = Evaluator.BuildTraceback(state)
        If forceTraceback OrElse Not String.IsNullOrEmpty(trace) Then
            Call Console.Error.WriteLine(trace)
        End If

        Dim original As Exception = LuaInterop.ToHostException(ex)
        If original IsNot Nothing AndAlso Not Object.ReferenceEquals(original, ex) Then
            Call Console.Error.WriteLine("clr: " & original.GetType().Name & ": " & original.Message)

            ' 内部异常往往才是真正的原因（例如原生库加载失败、依赖版本冲突），
            ' 这里把异常链逐层打印出来，脚本排错时不必再猜
            Dim inner As Exception = original.InnerException
            Dim depth As Integer = 1

            While inner IsNot Nothing AndAlso depth <= 4
                Call Console.Error.WriteLine($"clr#{depth}: {inner.GetType().Name}: {inner.Message}")
                inner = inner.InnerException
                depth += 1
            End While
        End If
    End Sub

    ' ===================== REPL =====================

    Private Sub RunRepl(options As CliOptions)
        Dim interactive As Boolean = Not Console.IsInputRedirected
        Dim engine As Interpreter = Nothing
        Dim pending As New StringBuilder()

        Try
            engine = NewInterpreter(options)
        Catch ex As Exception
            Call ReportError(ex, Nothing, options.Traceback, ReplSource)
            Environment.ExitCode = 1
            Return
        End Try

        If interactive Then
            Call Console.WriteLine("Lua on .NET CLR — " & VersionText())
            Call Console.WriteLine("Type .help for commands.")
        End If

        While True
            If interactive Then Console.Write(If(pending.Length = 0, PrimaryPrompt, ContinuePrompt))

            Dim line As String = Console.ReadLine()
            If line Is Nothing Then
                If interactive Then Console.WriteLine()
                Exit While
            End If
            If line.Length > 0 AndAlso line(0) = ChrW(&HFEFF) Then line = line.Substring(1)

            If pending.Length = 0 AndAlso line.TrimStart().StartsWith("."c) Then
                Dim command As String = line.Trim().ToLowerInvariant()
                If command = ".exit" OrElse command = ".quit" Then Exit While
                If command = ".help" Then
                    Call PrintReplHelp()
                ElseIf command = ".clear" Then
                    Try
                        Console.Clear()
                    Catch ex As Exception
                        ' redirected consoles cannot be cleared
                    End Try
                ElseIf command = ".version" Then
                    Call Console.WriteLine(VersionText())
                ElseIf command = ".reset" Then
                    Try
                        engine = NewInterpreter(options)
                        Call Console.WriteLine("(globals cleared)")
                    Catch ex As Exception
                        Call ReportError(ex, Nothing, options.Traceback, ReplSource)
                    End Try
                Else
                    Call Console.Error.WriteLine("(unknown command '" & command & "'; .help lists commands)")
                End If
                Continue While
            End If

            If pending.Length = 0 AndAlso line.Trim().Length = 0 Then Continue While
            Call pending.AppendLine(line)

            Dim source As String = pending.ToString()
            Dim directError As String = Nothing
            Dim wrappedError As String = Nothing
            Dim chunk = TryParseChunk(source, ReplSource, directError)
            Dim wrapped As Boolean = False
            If chunk Is Nothing Then
                chunk = TryParseChunk("return " & source, ReplSource, wrappedError)
                wrapped = True
            End If

            If chunk Is Nothing Then
                If IsIncomplete(directError) OrElse IsIncomplete(wrappedError) Then Continue While
                Call Console.Error.WriteLine("lua: [string] incomplete or invalid input")
                Call pending.Clear()
                Continue While
            End If

            Call pending.Clear()
            Try
                Dim results As LuaValue() = Evaluator.RunChunk(chunk, engine.State, engine.State.Globals,
                                                               Array.Empty(Of LuaValue)(), ReplSource)
                If results IsNot Nothing AndAlso results.Length > 0 Then
                    Call Console.WriteLine(RuntimeHelpers.ToDisplayString(engine.State, results(0)))
                ElseIf wrapped Then
                    Call Console.WriteLine("nil")
                End If
            Catch ex As Exception
                Call ReportError(ex, engine.State, options.Traceback, ReplSource)
            End Try
        End While
    End Sub

    Private Function NewInterpreter(options As CliOptions) As Interpreter
        Dim engine As New Interpreter()
        Call Configure(engine, options, System.Environment.CurrentDirectory, "lua")
        Return engine
    End Function

    Private Function TryParseChunk(source As String, chunkName As String,
                                   ByRef errorMessage As String) As AST.Chunk
        errorMessage = Nothing
        Try
            Return Parser.Parse(source, chunkName)
        Catch ex As ParseException
            errorMessage = ex.Message
            Return Nothing
        End Try
    End Function

    Private Function IsIncomplete(message As String) As Boolean
        Dim text As String = If(message, "").ToLowerInvariant()
        Return text.Contains("unexpected end of input") OrElse
               text.Contains("<eof>") OrElse
               text.Contains("unterminated")
    End Function

    Private Sub PrintReplHelp()
        Call Console.WriteLine("  .help      show this help")
        Call Console.WriteLine("  .clear     clear the console")
        Call Console.WriteLine("  .reset     create a fresh interpreter")
        Call Console.WriteLine("  .version   print the engine version")
        Call Console.WriteLine("  .exit      leave the session (Ctrl+D also works)")
        Call Console.WriteLine("Multi-line blocks continue on the ... prompt.")
    End Sub

    Private Function VersionText() As String
        Dim version As Version = GetType(Interpreter).Assembly.GetName().Version
        Return If(version Is Nothing, "Lua (unknown version)", "Lua " & version.ToString())
    End Function

End Module
