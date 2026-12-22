#Region "Microsoft.VisualBasic::llvm\LLVMCompiler.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Text

Namespace LLVM

    ''' <summary>
    ''' High-level LLVM compilation pipeline:
    ''' C/C++ source -&gt; LLVM IR (clang driver) -&gt; x86-64 object/assembly/executable
    ''' (LLVM C API target machine + clang linker driver).
    ''' </summary>
    Public Module LLVMCompiler

        ''' <summary>
        ''' Translate a C/C++ source file into textual LLVM IR (``.ll``) using clang.
        ''' </summary>
        ''' <param name="sourceFile">Path of the C/C++ source file.</param>
        ''' <param name="outputIr">Destination ``.ll`` path; defaults to the source path with a ``.ll`` extension.</param>
        ''' <param name="options">Optional LLVM toolchain options.</param>
        Public Function EmitIRFromSource(sourceFile As String,
                                         Optional outputIr As String = Nothing,
                                         Optional options As LLVMOptions = Nothing) As LLVMToolResult
            If String.IsNullOrWhiteSpace(sourceFile) OrElse Not File.Exists(sourceFile) Then
                Return LLVMToolResult.Failure($"Source file not found: {sourceFile}")
            End If

            Dim opts As LLVMOptions = If(options, New LLVMOptions())

            Try
                Call PrepareToolchain(opts)
            Catch ex As Exception
                Return LLVMToolResult.Failure(ex.Message)
            End Try

            Dim irPath As String = If(String.IsNullOrWhiteSpace(outputIr),
                                      Path.ChangeExtension(Path.GetFullPath(sourceFile), ".ll"),
                                      Path.GetFullPath(outputIr))

            Try
                Call EnsureParentDirectory(irPath)
            Catch ex As Exception
                Return LLVMToolResult.Failure(ex.Message, irPath)
            End Try

            Dim args As New List(Of String) From {
                "-S",
                "-emit-llvm",
                "-x", If(opts.Language, "c++"),
                "--target=" & If(opts.TargetTriple, "x86_64-pc-windows-msvc"),
                "-O" & CInt(opts.Optimization).ToString(),
                Path.GetFullPath(sourceFile),
                "-o", irPath
            }

            If opts.ExtraClangArgs IsNot Nothing Then
                args.AddRange(opts.ExtraClangArgs)
            End If

            Dim result As LLVMToolResult = RunProcess(LLVMConfig.ClangExe, args, Path.GetDirectoryName(Path.GetFullPath(sourceFile)), opts.TimeoutMs)
            result.OutputFile = irPath

            If result.Success AndAlso Not File.Exists(irPath) Then
                result.Success = False
                result.ErrorMessage = $"clang exited successfully but no IR file was created: {irPath}"
            End If

            Return result
        End Function

        ''' <summary>
        ''' Compile an LLVM IR file into an x86-64 executable, COFF object file or assembly file.
        ''' IR parsing, verification and code emission are performed through the LLVM C API
        ''' P/Invoke calls in <see cref="LLVMModule"/>.
        ''' </summary>
        ''' <param name="irFile">Path of the textual ``.ll`` or bitcode ``.bc`` IR file.</param>
        ''' <param name="outputFile">Destination path; defaults to the IR path with the target extension.</param>
        ''' <param name="options">Optional LLVM toolchain options.</param>
        ''' <param name="kind">Output kind (executable by default).</param>
        Public Function CompileIR(irFile As String,
                                  Optional outputFile As String = Nothing,
                                  Optional options As LLVMOptions = Nothing,
                                  Optional kind As LLVMOutputKind = LLVMOutputKind.Executable) As LLVMToolResult
            If String.IsNullOrWhiteSpace(irFile) OrElse Not File.Exists(irFile) Then
                Return LLVMToolResult.Failure($"LLVM IR file not found: {irFile}")
            End If

            Dim opts As LLVMOptions = If(options, New LLVMOptions())

            Try
                Call PrepareToolchain(opts)
            Catch ex As Exception
                Return LLVMToolResult.Failure(ex.Message)
            End Try

            Dim extension As String = If(kind = LLVMOutputKind.AssemblyFile, ".asm",
                                         If(kind = LLVMOutputKind.ObjectFile, ".obj", ".exe"))
            Dim outPath As String = If(String.IsNullOrWhiteSpace(outputFile),
                                       Path.ChangeExtension(Path.GetFullPath(irFile), extension),
                                       Path.GetFullPath(outputFile))

            Try
                Using llvmMod As LLVMModule = LLVMModule.ParseFile(irFile)
                    Return EmitAndLink(llvmMod, outPath, opts, kind)
                End Using
            Catch ex As Exception
                Return LLVMToolResult.Failure(ex.Message, outPath)
            End Try
        End Function

        ''' <summary>
        ''' Compile an in-memory <see cref="IR.IRModule"/> object model into an
        ''' x86-64 executable, COFF object file or assembly file. The IR text is
        ''' generated from the object model, parsed and verified by ``LLVM-C.dll``,
        ''' emitted through the LLVM target machine and linked by the clang driver.
        ''' </summary>
        Public Function CompileIR(irModel As IR.IRModule,
                                  Optional outputFile As String = Nothing,
                                  Optional options As LLVMOptions = Nothing,
                                  Optional kind As LLVMOutputKind = LLVMOutputKind.Executable) As LLVMToolResult
            If irModel Is Nothing Then
                Return LLVMToolResult.Failure("IR module cannot be Nothing")
            End If

            Dim opts As LLVMOptions = If(options, New LLVMOptions())

            Try
                Call PrepareToolchain(opts)
            Catch ex As Exception
                Return LLVMToolResult.Failure(ex.Message)
            End Try

            Dim extension As String = If(kind = LLVMOutputKind.AssemblyFile, ".asm",
                                         If(kind = LLVMOutputKind.ObjectFile, ".obj", ".exe"))
            Dim outPath As String = If(String.IsNullOrWhiteSpace(outputFile),
                                       Path.Combine(AppContext.BaseDirectory, irModel.Name & extension),
                                       Path.GetFullPath(outputFile))

            Try
                Using llvmMod As LLVMModule = LLVMModule.Parse(irModel.ToString())
                    Return EmitAndLink(llvmMod, outPath, opts, kind)
                End Using
            Catch ex As Exception
                Return LLVMToolResult.Failure(ex.Message, outPath)
            End Try
        End Function

        ''' <summary>Render an in-memory IR object model to a <c>.ll</c> file.</summary>
        Public Function EmitIR(irModel As IR.IRModule, filePath As String) As LLVMToolResult
            If irModel Is Nothing Then
                Return LLVMToolResult.Failure("IR module cannot be Nothing")
            End If

            Try
                Call irModel.Save(filePath)
                Return LLVMToolResult.FromProcess(0, "", "", Path.GetFullPath(filePath))
            Catch ex As Exception
                Return LLVMToolResult.Failure(ex.Message, filePath)
            End Try
        End Function

        Private Function EmitAndLink(llvmMod As LLVMModule, outPath As String,
                                     opts As LLVMOptions, kind As LLVMOutputKind) As LLVMToolResult
            Call EnsureParentDirectory(outPath)

            Dim objPath As String = If(kind = LLVMOutputKind.Executable,
                                       Path.ChangeExtension(outPath, ".obj"),
                                       outPath)

            Call llvmMod.Verify()
            Call llvmMod.EmitToFile(objPath, If(kind = LLVMOutputKind.AssemblyFile, LLVMOutputKind.AssemblyFile, LLVMOutputKind.ObjectFile), opts)

            If kind <> LLVMOutputKind.Executable Then
                Return LLVMToolResult.FromProcess(0, "", "", outPath)
            End If

            ' Use the clang driver to link the emitted COFF object against the
            ' detected MSVC CRT and Windows SDK libraries.
            Dim linkArgs As New List(Of String) From {
                objPath,
                "-o", outPath,
                "--target=" & If(opts.TargetTriple, "x86_64-pc-windows-msvc")
            }

            If opts.ExtraLinkArgs IsNot Nothing Then
                linkArgs.AddRange(opts.ExtraLinkArgs)
            End If

            Dim link As LLVMToolResult = RunProcess(LLVMConfig.ClangExe, linkArgs, Path.GetDirectoryName(outPath), opts.TimeoutMs)
            link.OutputFile = outPath
            Return link
        End Function

        ''' <summary>
        ''' Compile C/C++ source code straight through LLVM IR into an x86-64 executable.
        ''' The intermediate ``.ll`` file is kept next to the executable for inspection.
        ''' </summary>
        Public Function CompileSource(sourceFile As String,
                                      Optional outputExe As String = Nothing,
                                      Optional options As LLVMOptions = Nothing) As LLVMToolResult
            Dim opts As LLVMOptions = If(options, New LLVMOptions())
            Dim exePath As String = If(String.IsNullOrWhiteSpace(outputExe),
                                       Path.ChangeExtension(Path.GetFullPath(sourceFile), ".exe"),
                                       Path.GetFullPath(outputExe))
            Dim irPath As String = Path.ChangeExtension(exePath, ".ll")

            Dim ir As LLVMToolResult = EmitIRFromSource(sourceFile, irPath, opts)

            If Not ir.Success Then
                Return ir
            End If

            Dim compiled As LLVMToolResult = CompileIR(irPath, exePath, opts, LLVMOutputKind.Executable)
            compiled.StandardOutput = ir.StandardOutput & compiled.StandardOutput
            compiled.StandardError = ir.StandardError & compiled.StandardError
            Return compiled
        End Function

        ''' <summary>
        ''' Parse textual LLVM IR through ``LLVM-C.dll`` and return canonical printed IR.
        ''' Useful for validating the managed interop bindings without external tools.
        ''' </summary>
        Public Function NormalizeIR(irText As String) As String
            Using llvmMod As LLVMModule = LLVMModule.Parse(irText)
                Return llvmMod.IRText
            End Using
        End Function

        ''' <summary>
        ''' Construct a new LLVM IR module using the LLVM C builder API and set
        ''' the target triple / data layout for x86-64 code generation.
        ''' </summary>
        Public Function CreateX64Module(name As String, Optional options As LLVMOptions = Nothing) As LLVMModule
            Dim opts As LLVMOptions = If(options, New LLVMOptions())
            Call PrepareToolchain(opts)

            Dim llvmMod As LLVMModule = LLVMModule.Create(name)
            Dim triple As String = If(opts.TargetTriple, "x86_64-pc-windows-msvc")

            Call llvmMod.SetTarget(triple)
            Call llvmMod.SetDataLayout(LLVMModule.GetTargetDataLayout(opts))
            Return llvmMod
        End Function

        Private Sub PrepareToolchain(options As LLVMOptions)
            If Not String.IsNullOrWhiteSpace(options.LLVMBinDir) Then
                Call LLVMConfig.SetLLVMBinPath(options.LLVMBinDir)
            End If

            Call LLVMConfig.VerifyArchitecture()

            If Not File.Exists(LLVMConfig.ClangExe) Then
                Throw New FileNotFoundException($"clang.exe not found in {LLVMConfig.ResolveBinDir()}. Set LLVM_BIN_DIR or LLVM_HOME.", LLVMConfig.ClangExe)
            End If
        End Sub

        Private Sub EnsureParentDirectory(filePath As String)
            Dim dir As String = Path.GetDirectoryName(Path.GetFullPath(filePath))

            If Not String.IsNullOrEmpty(dir) AndAlso Not Directory.Exists(dir) Then
                Call Directory.CreateDirectory(dir)
            End If
        End Sub

        Private Function RunProcess(exe As String, args As IEnumerable(Of String),
                                    workDir As String, timeoutMs As Integer) As LLVMToolResult
            Dim psi As New ProcessStartInfo With {
                .FileName = exe,
                .UseShellExecute = False,
                .RedirectStandardOutput = True,
                .RedirectStandardError = True,
                .CreateNoWindow = True
            }

            If Not String.IsNullOrWhiteSpace(workDir) AndAlso Directory.Exists(workDir) Then
                psi.WorkingDirectory = workDir
            End If

            For Each arg As String In args
                Call psi.ArgumentList.Add(arg)
            Next

            Dim stdout As New StringBuilder()
            Dim stderr As New StringBuilder()

            Using proc As New Process With {.StartInfo = psi}
                AddHandler proc.OutputDataReceived,
                    Sub(sender As Object, e As DataReceivedEventArgs)
                        If e.Data IsNot Nothing Then
                            SyncLock stdout
                                Call stdout.AppendLine(e.Data)
                            End SyncLock
                        End If
                    End Sub

                AddHandler proc.ErrorDataReceived,
                    Sub(sender As Object, e As DataReceivedEventArgs)
                        If e.Data IsNot Nothing Then
                            SyncLock stderr
                                Call stderr.AppendLine(e.Data)
                            End SyncLock
                        End If
                    End Sub

                Call proc.Start()
                Call proc.BeginOutputReadLine()
                Call proc.BeginErrorReadLine()

                If timeoutMs > 0 Then
                    If Not proc.WaitForExit(timeoutMs) Then
                        Try
                            Call proc.Kill(True)
                        Catch
                            ' Process may have exited already.
                        End Try

                        Return LLVMToolResult.Failure($"LLVM tool timed out after {timeoutMs} ms: {exe}")
                    End If
                Else
                    Call proc.WaitForExit()
                End If

                Call proc.WaitForExit()
                Return LLVMToolResult.FromProcess(proc.ExitCode, stdout.ToString(), stderr.ToString(), Nothing)
            End Using
        End Function
    End Module
End Namespace
