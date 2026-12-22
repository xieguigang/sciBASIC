#Region "Microsoft.VisualBasic::test\IRTest.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.ApplicationServices.Development.VisualStudio.LLVM
Imports Microsoft.VisualBasic.ApplicationServices.Development.VisualStudio.LLVM.IR

Module IRTest

    Private ReadOnly Property WorkDir As String
        Get
            Return Path.Combine(AppContext.BaseDirectory, "ir-work")
        End Get
    End Property

    Public Function Run() As Integer
        Call DebugAudit.Reset()
        DebugAudit.MaxEvents = 4096
        DebugAudit.ThrowOnFailure = False
        Call DebugAudit.Mark("ir-selftest", "object-model -> IR text -> LLVM x64")

        Dim binDir As String = Path.Combine(LLVMConfig.DefaultX64LLVMRoot, "bin")
        Call LLVMConfig.SetLLVMBinPath(binDir)

        Dim options As New LLVMOptions With {
            .LLVMBinDir = binDir,
            .TargetTriple = "x86_64-pc-windows-msvc"
        }

        Call Directory.CreateDirectory(WorkDir)

        Call RunCase("type-rendering", Sub() TestTypesAndConstants())
        Call RunCase("builder-object-model", Sub() TestBuilderModel())
        Call RunCase("compile-object-model", Sub() TestCompileModel(options))
        Call RunCase("save-load-roundtrip", Sub() TestSaveLoadRoundtrip(options))
        Call RunCase("parse-control-flow", Sub() TestParseControlFlow())

        Dim report As String = Path.Combine(AppContext.BaseDirectory, "ir-test-report.json")
        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine("report: " & report)

        Return DebugAudit.FailureCount
    End Function

    Private Sub RunCase(name As String, code As Action)
        Call DebugAudit.Mark(name, "start")

        Try
            Call code()
        Catch ex As Exception
            Call DebugAudit.Mark(name & "-exception", ex.ToString())
            Call DebugAudit.Test(False, $"{name} failed with exception: {ex.Message}")
        End Try
    End Sub

    Private Sub TestTypesAndConstants()
        Call DebugAudit.AreEqual("i32", IRType.I32.ToString())
        Call DebugAudit.AreEqual("i64", IRType.Int(64).ToString())
        Call DebugAudit.AreEqual("ptr", IRType.Pointer(IRType.I32).ToString())
        Call DebugAudit.AreEqual("[12 x i8]", IRType.Array(IRType.I8, 12).ToString())
        Call DebugAudit.AreEqual("<4 x float>", IRType.Vector(IRType.Float, 4).ToString())
        Call DebugAudit.AreEqual("{ i32, i64 }", IRType.Structure(IRType.I32, IRType.I64).ToString())
        Call DebugAudit.AreEqual("%Point", IRType.NamedStructure("Point", IRType.I32, IRType.I32).ToString())
        Call DebugAudit.AreEqual("i32 (i32, i32)", IRType.FunctionType(IRType.I32, IRType.I32, IRType.I32).ToString())
        Call DebugAudit.AreEqual("42", IRConstant.Int(42).ToString())
        Call DebugAudit.AreEqual("true", IRConstant.Bool(True).ToString())
        Call DebugAudit.AreEqual("1.5", IRConstant.Float(1.5).ToString())
        Call DebugAudit.AreEqual("null", IRConstant.NullPtr().ToString())
        Call DebugAudit.AreEqual("zeroinitializer", IRConstant.Zero(IRType.I32).ToString())
        Call DebugAudit.AreEqual("c""A\0AB\00""", IRConstant.CString("A" & vbLf & "B").ToString())
    End Sub

    Private Function BuildSampleModule() As IRModule
        Dim builder As New IRModuleBuilder("ir-demo")
        Call builder.WithTarget("x86_64-pc-windows-msvc")
        Call builder.AddCString("msg", "LLVM IR OK")
        Call builder.DeclareFunction("puts", IRType.I32, IRType.Ptr)

        Dim addFn As IRFunctionBuilder = builder.DefineFunction(
            "add_i32", IRType.I32,
            New IRParameter("a", IRType.I32),
            New IRParameter("b", IRType.I32))
        Dim sum As IRRegister = addFn.Binary(IRBinaryOp.Add,
                                             New IRRegister("a", IRType.I32),
                                             New IRRegister("b", IRType.I32), "sum")
        Call addFn.EmitReturn(sum)

        Dim mainFn As IRFunctionBuilder = builder.DefineFunctionWithTypes("main", IRType.I32)
        Call mainFn.EmitCall(IRType.I32, "puts", New IRGlobalRef("msg"))
        Dim answer As IRRegister = mainFn.EmitCall(IRType.I32, "add_i32", IRConstant.Int(40), IRConstant.Int(2))
        Call mainFn.EmitReturn(answer)

        Return builder.Build()
    End Function

    Private Sub TestBuilderModel()
        Dim built As IRModule = BuildSampleModule()
        Dim text As String = built.ToString()

        Call DebugAudit.Mark("generated-ir", text)
        Call DebugAudit.AreEqual(3, built.Functions.Count)
        Call DebugAudit.AreEqual(1, built.Globals.Count)
        Call DebugAudit.AreEqual(1, built.GetFunction("main").BasicBlocks.Count)
        Call DebugAudit.Test(text.Contains("target triple = ""x86_64-pc-windows-msvc"""), "missing target triple")
        Call DebugAudit.Test(text.Contains("@msg = private unnamed_addr constant [11 x i8] c""LLVM IR OK\00"""), "missing string global")
        Call DebugAudit.Test(text.Contains("define dso_local i32 @add_i32(i32 %a, i32 %b)"), "missing add_i32 signature")
        Call DebugAudit.Test(text.Contains("%sum = add i32 %a, %b"), "missing add instruction")
        Call DebugAudit.Test(text.Contains("call i32 @puts(ptr @msg)"), "missing puts call")
        Call DebugAudit.Test(text.Contains("call i32 @add_i32(i32 40, i32 2)"), "missing add_i32 call")

        Call built.Verify()
        Call DebugAudit.Test(True, "IR verifier accepted the object model")
    End Sub

    Private Sub TestCompileModel(options As LLVMOptions)
        Dim built As IRModule = BuildSampleModule()
        Dim exePath As String = Path.Combine(WorkDir, "ir_demo.exe")
        Dim result As LLVMToolResult = built.Compile(exePath, options, LLVMOutputKind.Executable)

        Call DebugAudit.Mark("compile-result", result.ToString())
        Call DebugAudit.Test(result.Success, result.ToString() & vbLf & result.StandardError)
        Call DebugAudit.Test(File.Exists(exePath), "compiled x64 program was not created")

        If File.Exists(exePath) Then
            Call DebugAudit.AreEqual(Of UShort)(&H8664, LLVMConfig.ReadImageMachine(exePath), "compiled PE is not x86-64")

            Dim stdout As String = ""
            Call DebugAudit.AreEqual(42, RunExe(exePath, stdout), "compiled program exit code")
            Call DebugAudit.Test(stdout.Contains("LLVM IR OK"), "compiled program stdout")
        End If
    End Sub

    Private Sub TestSaveLoadRoundtrip(options As LLVMOptions)
        Dim built As IRModule = BuildSampleModule()
        Dim llPath As String = Path.Combine(WorkDir, "ir_demo.ll")
        Call built.Save(llPath)

        Dim loaded As IRModule = IRModule.Load(llPath)
        Call DebugAudit.Mark("roundtrip-ir", loaded.ToString())
        Call DebugAudit.AreEqual(built.ToString(), loaded.ToString(), "IR text changed after save/load round-trip")
        Call DebugAudit.AreEqual(3, loaded.Functions.Count)
        Call DebugAudit.AreEqual(1, loaded.Globals.Count)
        Call DebugAudit.Test(TypeOf loaded.GetFunction("add_i32").BasicBlocks(0).Instructions(0) Is IRBinaryInstruction, "binary instruction was not reconstructed")

        Dim exePath As String = Path.Combine(WorkDir, "ir_roundtrip.exe")
        Dim result As LLVMToolResult = loaded.Compile(exePath, options, LLVMOutputKind.Executable)

        Call DebugAudit.Test(result.Success, result.ToString() & vbLf & result.StandardError)

        If File.Exists(exePath) Then
            Dim stdout As String = ""
            Call DebugAudit.AreEqual(42, RunExe(exePath, stdout), "round-trip executable exit code")
        End If
    End Sub

    Private Sub TestParseControlFlow()
        Dim ir As String = String.Join(vbLf,
            "; ModuleID = 'cfg'",
            "target triple = ""x86_64-pc-windows-msvc""",
            "",
            "define i32 @classify(i32 %x) {",
            "entry:",
            "  %cmp = icmp sgt i32 %x, 0",
            "  br i1 %cmp, label %positive, label %nonpositive",
            "",
            "positive:",
            "  br label %merge",
            "",
            "nonpositive:",
            "  br label %merge",
            "",
            "merge:",
            "  %result = phi i32 [ 1, %positive ], [ -1, %nonpositive ]",
            "  ret i32 %result",
            "}",
            "")

        Dim model As IRModule = IRModule.Parse(ir)
        Dim fn As IRFunction = model.GetFunction("classify")

        Call DebugAudit.Test(fn IsNot Nothing, "classify function was not parsed")
        If fn Is Nothing Then
            Return
        End If

        Call DebugAudit.AreEqual(4, fn.BasicBlocks.Count)
        Call DebugAudit.Test(TypeOf fn.BasicBlocks(0).Instructions(0) Is IRCompareInstruction, "icmp was not reconstructed")
        Call DebugAudit.Test(TypeOf fn.BasicBlocks(0).Instructions(1) Is IRConditionalBranchInstruction, "conditional branch was not reconstructed")
        Call DebugAudit.Test(TypeOf fn.BasicBlocks(3).Instructions(0) Is IRPHIInstruction, "phi was not reconstructed")

        Dim rebuilt As String = model.ToString()
        Call DebugAudit.Mark("cfg-rebuilt-ir", rebuilt)
        Call model.Verify()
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
