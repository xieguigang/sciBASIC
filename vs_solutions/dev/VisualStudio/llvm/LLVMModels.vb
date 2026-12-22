#Region "Microsoft.VisualBasic::llvm\LLVMModels.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Text

Namespace LLVM

    ''' <summary>
    ''' Optimization level passed both to the clang frontend and to the LLVM target machine.
    ''' </summary>
    Public Enum LLVMOptimizationLevel As Integer
        None = 0
        Less = 1
        [Default] = 2
        Aggressive = 3
    End Enum

    ''' <summary>
    ''' Output kind produced from an LLVM IR module.
    ''' </summary>
    Public Enum LLVMOutputKind As Integer
        ''' <summary>Link the emitted x86-64 object file into a native executable.</summary>
        Executable = 0
        ''' <summary>Emit a relocatable x86-64 COFF object file (.obj).</summary>
        ObjectFile = 1
        ''' <summary>Emit x86-64 assembly text (.asm).</summary>
        AssemblyFile = 2
    End Enum

    ''' <summary>
    ''' Options for source-to-IR translation and IR-to-x64 compilation.
    ''' </summary>
    Public Class LLVMOptions

        ''' <summary>
        ''' Optional override of the LLVM bin directory (containing ``LLVM-C.dll``, ``clang.exe`` and ``lld-link.exe``).
        ''' </summary>
        Public Property LLVMBinDir As String

        ''' <summary>
        ''' LLVM target triple. Defaults to ``x86_64-pc-windows-msvc``.
        ''' </summary>
        Public Property TargetTriple As String = "x86_64-pc-windows-msvc"

        ''' <summary>
        ''' Target CPU name passed to ``LLVMCreateTargetMachine`` (empty string means LLVM default).
        ''' </summary>
        Public Property Cpu As String = ""

        ''' <summary>
        ''' Comma-separated target features passed to ``LLVMCreateTargetMachine``.
        ''' </summary>
        Public Property Features As String = ""

        ''' <summary>
        ''' Optimization level for IR generation and code emission.
        ''' </summary>
        Public Property Optimization As LLVMOptimizationLevel = LLVMOptimizationLevel.Default

        ''' <summary>
        ''' Source language for ``clang -x`` when emitting IR (e.g. ``c++``, ``c``).
        ''' </summary>
        Public Property Language As String = "c++"

        ''' <summary>
        ''' Additional arguments appended to the clang IR-generation command line.
        ''' </summary>
        Public Property ExtraClangArgs As String()

        ''' <summary>
        ''' Additional arguments appended to the clang link command line.
        ''' </summary>
        Public Property ExtraLinkArgs As String()

        ''' <summary>
        ''' Process timeout in milliseconds for external clang/linker invocations. Zero means no timeout.
        ''' </summary>
        Public Property TimeoutMs As Integer = 120000
    End Class

    ''' <summary>
    ''' Structured result of an external LLVM tool invocation or an IR compilation step.
    ''' </summary>
    Public Class LLVMToolResult

        Public Property Success As Boolean
        Public Property ExitCode As Integer
        Public Property StandardOutput As String = ""
        Public Property StandardError As String = ""
        Public Property OutputFile As String
        Public Property ErrorMessage As String = ""

        Public Overrides Function ToString() As String
            If Success Then
                Return $"OK (exit={ExitCode}): {OutputFile}"
            Else
                Dim detail As String = If(String.IsNullOrWhiteSpace(ErrorMessage), StandardError, ErrorMessage)

                Return $"FAILED (exit={ExitCode}): {detail.Trim()}"
            End If
        End Function

        Friend Shared Function FromProcess(exitCode As Integer, stdOut As String, stdErr As String, outputFile As String) As LLVMToolResult
            Return New LLVMToolResult With {
                .Success = exitCode = 0,
                .ExitCode = exitCode,
                .StandardOutput = If(stdOut, ""),
                .StandardError = If(stdErr, ""),
                .OutputFile = outputFile
            }
        End Function

        Friend Shared Function Failure(message As String, Optional outputFile As String = Nothing) As LLVMToolResult
            Return New LLVMToolResult With {
                .Success = False,
                .ExitCode = -1,
                .ErrorMessage = If(message, "unknown LLVM error"),
                .OutputFile = outputFile
            }
        End Function
    End Class
End Namespace
