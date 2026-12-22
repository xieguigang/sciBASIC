#Region "Microsoft.VisualBasic::test\LLVMTest.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.ApplicationServices.Development.VisualStudio.LLVM

Module LLVMTest

    Private ReadOnly Property FixtureRoot As String
        Get
            Return Path.Combine(AppContext.BaseDirectory, "fixtures", "LLVM")
        End Get
    End Property

    Private ReadOnly Property WorkDir As String
        Get
            Return Path.Combine(AppContext.BaseDirectory, "llvm-work")
        End Get
    End Property

    Public Function Run() As Integer
        Call DebugAudit.Reset()
        DebugAudit.MaxEvents = 4096
        DebugAudit.ThrowOnFailure = False
        Call DebugAudit.Mark("llvm-selftest", $"process={RuntimeInformation.ProcessArchitecture}")

        Dim binDir As String = FindMatchingLLVMBinDir()
        Dim defaultBin As String = Path.Combine(LLVMConfig.DefaultLLVMRoot, "bin")
        Dim x64Bin As String = Path.Combine(LLVMConfig.DefaultX64LLVMRoot, "bin")

        For Each [root] As String In {x64Bin, defaultBin}
            Dim dll As String = Path.Combine([root], "LLVM-C.dll")

            If File.Exists(dll) Then
                Dim machine As UShort = LLVMConfig.ReadImageMachine(dll)
                Call DebugAudit.Mark("provided-llvm", $"{dll} PE=0x{machine:X4}")
            End If
        Next

        If String.IsNullOrEmpty(binDir) Then
            Call DebugAudit.Test(False,
                "No architecture-matching LLVM-C.dll + clang.exe found. Set LLVM_BIN_DIR to an x64 LLVM installation.")
            Call Finish()
            Return DebugAudit.FailureCount
        End If

        Call DebugAudit.Mark("selected-llvm-bin", binDir)

        Dim options As New LLVMOptions With {
            .LLVMBinDir = binDir,
            .TargetTriple = "x86_64-pc-windows-msvc",
            .Language = "c++"
        }

        Call RunCase("arch-mismatch-guard", Sub() TestArchMismatchGuard(defaultBin))
        Call RunCase("interop-normalize-ir", Sub() TestNormalizeIR())
        Call RunCase("builder-module", Sub() TestBuilderModule(options))
        Call RunCase("source-to-ir", Sub() TestSourceToIR(options))
        Call RunCase("ir-to-x64-exe", Sub() TestIRToExecutable(options))
        Call RunCase("run-compiled-exe", Sub() TestRunExecutable())
        Call RunCase("source-pipeline", Sub() TestCompileSource(options))
        Call RunCase("asm-output", Sub() TestAssemblyOutput(options))

        ' Restore the matching toolchain after the mismatch guard test if needed.
        Call LLVMConfig.SetLLVMBinPath(binDir)
        Call Finish()
        Return DebugAudit.FailureCount
    End Function

    Private Sub Finish()
        Dim report As String = Path.Combine(AppContext.BaseDirectory, "llvm-test-report.json")
        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine("report: " & report)
    End Sub

    Private Sub RunCase(name As String, code As Action)
        Call DebugAudit.Mark(name, "start")

        Try
            Call code()
        Catch ex As Exception
            Call DebugAudit.Mark(name & "-exception", ex.ToString())
            Call DebugAudit.Test(False, $"{name} failed with exception: {ex.Message}")
        End Try
    End Sub

    Private Function FindMatchingLLVMBinDir() As String
        Dim candidates As New System.Collections.Generic.List(Of String)()

        Dim envBin As String = Environment.GetEnvironmentVariable("LLVM_BIN_DIR")

        If Not String.IsNullOrWhiteSpace(envBin) Then
            candidates.Add(envBin)
        End If

        Dim envHome As String = Environment.GetEnvironmentVariable("LLVM_HOME")

        If Not String.IsNullOrWhiteSpace(envHome) Then
            candidates.Add(Path.Combine(envHome, "bin"))
        End If

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "llvm", "bin"))
        candidates.Add(Path.Combine(LLVMConfig.DefaultX64LLVMRoot, "bin"))
        candidates.Add("C:\Program Files\LLVM\bin")
        candidates.Add(Path.Combine(LLVMConfig.DefaultLLVMRoot, "bin"))

        For Each dir As String In candidates
            If Not Directory.Exists(dir) Then
                Continue For
            End If

            Dim dll As String = Path.Combine(dir, "LLVM-C.dll")

            If Not File.Exists(dll) OrElse Not File.Exists(Path.Combine(dir, "clang.exe")) Then
                Continue For
            End If

            Try
                Call LLVMConfig.SetLLVMBinPath(dir)
                Call LLVMConfig.VerifyArchitecture()
                Return Path.GetFullPath(dir)
            Catch
                ' Architecture mismatch or invalid PE image; try the next candidate.
            End Try
        Next

        Return Nothing
    End Function

    Private Sub TestArchMismatchGuard(defaultBin As String)
        If Not Directory.Exists(defaultBin) OrElse Not File.Exists(Path.Combine(defaultBin, "LLVM-C.dll")) Then
            Call DebugAudit.Mark("arch-mismatch-guard", "ARM64 LLVM folder not present, skipped")
            Return
        End If

        Dim machine As UShort = LLVMConfig.ReadImageMachine(Path.Combine(defaultBin, "LLVM-C.dll"))

        If machine = &HAA64 AndAlso RuntimeInformation.ProcessArchitecture = Architecture.X64 Then
            Call LLVMConfig.SetLLVMBinPath(defaultBin)
            Call DebugAudit.CheckThrows(Of InvalidOperationException)(Sub() Call LLVMConfig.VerifyArchitecture())
        Else
            Call DebugAudit.Mark("arch-mismatch-guard", $"PE=0x{machine:X4}, no mismatch to assert")
        End If
    End Sub

    Private Sub TestNormalizeIR()
        Dim ir As String = "define i32 @forty_two() {" & vbLf & "  ret i32 42" & vbLf & "}" & vbLf
        Dim normalized As String = LLVMCompiler.NormalizeIR(ir)

        Call DebugAudit.Mark("normalized-ir", normalized)
        Call DebugAudit.Test(normalized.Contains("forty_two"), "LLVMPrintModuleToString did not contain the function")
        Call DebugAudit.Test(normalized.Contains("ret i32 42"), "LLVMPrintModuleToString did not contain the return instruction")
    End Sub

    Private Sub TestBuilderModule(options As LLVMOptions)
        Using llvmMod As LLVMModule = LLVMCompiler.CreateX64Module("interop-builder", options)
            Call llvmMod.AddInt32AddFunction("add_i32")
            Call llvmMod.AddInt32ConstantFunction("answer", 42)
            Call llvmMod.Verify()

            Dim ir As String = llvmMod.IRText
            Call DebugAudit.Mark("builder-ir", ir)
            Call DebugAudit.Test(ir.Contains("target triple = ""x86_64-pc-windows-msvc"""), "target triple was not set")
            Call DebugAudit.Test(ir.Contains("add i32"), "LLVMBuildAdd did not emit add instruction")
            Call DebugAudit.Test(ir.Contains("ret i32 42"), "LLVMConstInt did not emit ret i32 42")

            Dim objPath As String = Path.Combine(WorkDir, "builder.obj")
            Call Directory.CreateDirectory(WorkDir)
            Call llvmMod.EmitToFile(objPath, LLVMOutputKind.ObjectFile, options)
            Call DebugAudit.Test(File.Exists(objPath), "builder object file was not emitted")

            If File.Exists(objPath) Then
                Dim coffMachine As UShort = BitConverter.ToUInt16(File.ReadAllBytes(objPath), 0)
                Call DebugAudit.AreEqual(Of UShort)(&H8664, coffMachine, "emitted COFF object is not x86-64")
            End If
        End Using
    End Sub

    Private Sub TestSourceToIR(options As LLVMOptions)
        Dim source As String = Path.Combine(FixtureRoot, "hello.cpp")
        Dim irPath As String = Path.Combine(WorkDir, "hello.ll")
        Dim result As LLVMToolResult = LLVMCompiler.EmitIRFromSource(source, irPath, options)

        Call DebugAudit.Mark("emit-ir-result", result.ToString())
        Call DebugAudit.Test(result.Success, result.ToString() & vbLf & result.StandardError)
        Call DebugAudit.Test(File.Exists(irPath), "IR file was not generated")

        If File.Exists(irPath) Then
            Dim ir As String = File.ReadAllText(irPath)
            Call DebugAudit.Mark("generated-ir", ir)
            Call DebugAudit.Test(ir.Contains("define ") AndAlso ir.Contains("@main("), "generated IR does not define main")
            Call DebugAudit.Test(ir.Contains("LLVM x64 OK"), "generated IR does not contain the C++ string literal")
        End If
    End Sub

    Private Sub TestIRToExecutable(options As LLVMOptions)
        Dim irPath As String = Path.Combine(WorkDir, "hello.ll")
        Dim exePath As String = Path.Combine(WorkDir, "hello.exe")
        Dim result As LLVMToolResult = LLVMCompiler.CompileIR(irPath, exePath, options, LLVMOutputKind.Executable)

        Call DebugAudit.Mark("compile-ir-result", result.ToString())
        Call DebugAudit.Test(result.Success, result.ToString() & vbLf & result.StandardError)
        Call DebugAudit.Test(File.Exists(exePath), "x64 executable was not created")

        If File.Exists(exePath) Then
            Call DebugAudit.AreEqual(Of UShort)(&H8664, LLVMConfig.ReadImageMachine(exePath), "compiled executable is not x86-64")
        End If
    End Sub

    Private Sub TestRunExecutable()
        Dim exePath As String = Path.Combine(WorkDir, "hello.exe")

        If Not File.Exists(exePath) Then
            Call DebugAudit.Test(False, "executable from previous case is missing")
            Return
        End If

        Dim output As String = ""
        Dim code As Integer = RunExe(exePath, output)

        Call DebugAudit.Mark("executable-output", $"exit={code}, stdout={output.Trim()}")
        Call DebugAudit.AreEqual(42, code, "unexpected exit code from compiled C++ program")
        Call DebugAudit.Test(output.Contains("LLVM x64 OK"), "compiled program did not print expected message")
    End Sub

    Private Sub TestCompileSource(options As LLVMOptions)
        Dim source As String = Path.Combine(FixtureRoot, "hello.cpp")
        Dim exePath As String = Path.Combine(WorkDir, "pipeline.exe")
        Dim result As LLVMToolResult = LLVMCompiler.CompileSource(source, exePath, options)

        Call DebugAudit.Mark("compile-source-result", result.ToString())
        Call DebugAudit.Test(result.Success, result.ToString() & vbLf & result.StandardError)
        Call DebugAudit.Test(File.Exists(exePath), "pipeline executable was not created")

        If File.Exists(exePath) Then
            Dim output As String = ""
            Call DebugAudit.AreEqual(42, RunExe(exePath, output), "pipeline executable exit code")
            Call DebugAudit.Test(output.Contains("LLVM x64 OK"), "pipeline executable stdout")
        End If
    End Sub

    Private Sub TestAssemblyOutput(options As LLVMOptions)
        Dim irPath As String = Path.Combine(WorkDir, "hello.ll")
        Dim asmPath As String = Path.Combine(WorkDir, "hello.asm")
        Dim result As LLVMToolResult = LLVMCompiler.CompileIR(irPath, asmPath, options, LLVMOutputKind.AssemblyFile)

        Call DebugAudit.Mark("emit-asm-result", result.ToString())
        Call DebugAudit.Test(result.Success, result.ToString())

        If File.Exists(asmPath) Then
            Dim asm As String = File.ReadAllText(asmPath)
            Call DebugAudit.Test(asm.Contains("main"), "emitted assembly does not contain main")
            Call DebugAudit.Test(asm.Contains("ret"), "emitted assembly does not contain ret")
        Else
            Call DebugAudit.Test(False, "assembly file was not emitted")
        End If
    End Sub

    Private Function RunExe(exePath As String, ByRef stdout As String) As Integer
        Dim psi As New ProcessStartInfo With {
            .FileName = exePath,
            .UseShellExecute = False,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .CreateNoWindow = True
        }

        Using proc As New Process With {.StartInfo = psi}
            Call proc.Start()
            stdout = proc.StandardOutput.ReadToEnd()
            Call proc.StandardError.ReadToEnd()
            Call proc.WaitForExit()
            Return proc.ExitCode
        End Using
    End Function
End Module
