#Region "Microsoft.VisualBasic::llvm\LLVMNative.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.Runtime.InteropServices

Namespace LLVM

    ''' <summary>
    ''' Raw P/Invoke declarations for the stable LLVM C API (``LLVM-C.dll``).
    ''' Declarations mirror ``llvm-c/Core.h``, ``llvm-c/IRReader.h``,
    ''' ``llvm-c/Analysis.h``, ``llvm-c/Target.h`` and ``llvm-c/TargetMachine.h``.
    ''' </summary>
    Friend Module LLVMNative

        Friend Const DllName As String = "LLVM-C.dll"

        Friend Enum LLVMVerifierFailureAction As Integer
            AbortProcessAction = 0
            PrintMessageAction = 1
            ReturnStatusAction = 2
        End Enum

        Friend Enum LLVMCodeGenOptLevel As Integer
            None = 0
            Less = 1
            [Default] = 2
            Aggressive = 3
        End Enum

        Friend Enum LLVMRelocMode As Integer
            [Default] = 0
            [Static] = 1
            PIC = 2
            DynamicNoPic = 3
        End Enum

        Friend Enum LLVMCodeModel As Integer
            [Default] = 0
            JITDefault = 1
            Tiny = 2
            Small = 3
            Kernel = 4
            Medium = 5
            Large = 6
        End Enum

        Friend Enum LLVMCodeGenFileType As Integer
            AssemblyFile = 0
            ObjectFile = 1
        End Enum

        ' ---------------------------------------------------------------------
        ' Target initialization (LLVMInitializeAllTargets for X86 / AArch64)
        ' ---------------------------------------------------------------------

        <DllImport(DllName, EntryPoint:="LLVMInitializeX86TargetInfo", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeX86TargetInfo()
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMInitializeX86Target", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeX86Target()
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMInitializeX86TargetMC", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeX86TargetMC()
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMInitializeX86AsmPrinter", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeX86AsmPrinter()
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMInitializeX86AsmParser", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeX86AsmParser()
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMInitializeAArch64TargetInfo", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeAArch64TargetInfo()
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMInitializeAArch64Target", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeAArch64Target()
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMInitializeAArch64TargetMC", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeAArch64TargetMC()
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMInitializeAArch64AsmPrinter", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMInitializeAArch64AsmPrinter()
        End Sub

        ' ---------------------------------------------------------------------
        ' Message and memory buffer helpers
        ' ---------------------------------------------------------------------

        <DllImport(DllName, EntryPoint:="LLVMDisposeMessage", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMDisposeMessage(message As IntPtr)
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMCreateMemoryBufferWithMemoryRangeCopy", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMCreateMemoryBufferWithMemoryRangeCopy(
            InputData As Byte(),
            InputDataLength As UIntPtr,
            <MarshalAs(UnmanagedType.LPUTF8Str)> BufferName As String) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMCreateMemoryBufferWithContentsOfFile", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMCreateMemoryBufferWithContentsOfFile(
            <MarshalAs(UnmanagedType.LPUTF8Str)> Path As String,
            ByRef OutMemBuf As IntPtr,
            ByRef OutMessage As IntPtr) As Integer
        End Function

        <DllImport(DllName, EntryPoint:="LLVMDisposeMemoryBuffer", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMDisposeMemoryBuffer(memBuf As IntPtr)
        End Sub

        ' ---------------------------------------------------------------------
        ' Context, module and IR parsing / printing / verification
        ' ---------------------------------------------------------------------

        <DllImport(DllName, EntryPoint:="LLVMContextCreate", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMContextCreate() As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMContextDispose", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMContextDispose(context As IntPtr)
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMModuleCreateWithNameInContext", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMModuleCreateWithNameInContext(
            <MarshalAs(UnmanagedType.LPUTF8Str)> ModuleID As String,
            context As IntPtr) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMDisposeModule", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMDisposeModule([module] As IntPtr)
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMParseIRInContext", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMParseIRInContext(
            context As IntPtr,
            memBuf As IntPtr,
            ByRef OutM As IntPtr,
            ByRef OutMessage As IntPtr) As Integer
        End Function

        <DllImport(DllName, EntryPoint:="LLVMPrintModuleToString", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMPrintModuleToString([module] As IntPtr) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMVerifyModule", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMVerifyModule(
            [module] As IntPtr,
            action As LLVMVerifierFailureAction,
            ByRef OutMessage As IntPtr) As Integer
        End Function

        <DllImport(DllName, EntryPoint:="LLVMSetTarget", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMSetTarget([module] As IntPtr, <MarshalAs(UnmanagedType.LPUTF8Str)> triple As String)
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMSetDataLayout", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMSetDataLayout([module] As IntPtr, <MarshalAs(UnmanagedType.LPUTF8Str)> dataLayout As String)
        End Sub

        ' ---------------------------------------------------------------------
        ' IR builder APIs (programmatic IR construction)
        ' ---------------------------------------------------------------------

        <DllImport(DllName, EntryPoint:="LLVMInt32TypeInContext", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMInt32TypeInContext(context As IntPtr) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMFunctionType", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMFunctionType(
            ReturnType As IntPtr,
            ParamTypes As IntPtr(),
            ParamCount As UInteger,
            IsVarArg As Integer) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMAddFunction", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMAddFunction(
            [module] As IntPtr,
            <MarshalAs(UnmanagedType.LPUTF8Str)> Name As String,
            FunctionTy As IntPtr) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMGetParam", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMGetParam(fn As IntPtr, ParamIdx As UInteger) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMAppendBasicBlock", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMAppendBasicBlock(
            fn As IntPtr,
            <MarshalAs(UnmanagedType.LPUTF8Str)> Name As String) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMCreateBuilderInContext", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMCreateBuilderInContext(context As IntPtr) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMDisposeBuilder", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMDisposeBuilder(builder As IntPtr)
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMPositionBuilderAtEnd", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMPositionBuilderAtEnd(builder As IntPtr, [block] As IntPtr)
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMConstInt", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMConstInt(IntTy As IntPtr, N As ULong, SignExtends As Integer) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMBuildAdd", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMBuildAdd(
            builder As IntPtr,
            lhs As IntPtr,
            rhs As IntPtr,
            <MarshalAs(UnmanagedType.LPUTF8Str)> Name As String) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMBuildRet", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMBuildRet(builder As IntPtr, V As IntPtr) As IntPtr
        End Function

        ' ---------------------------------------------------------------------
        ' Target machine and code emission (x64)
        ' ---------------------------------------------------------------------

        <DllImport(DllName, EntryPoint:="LLVMGetDefaultTargetTriple", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMGetDefaultTargetTriple() As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMGetTargetFromTriple", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMGetTargetFromTriple(
            <MarshalAs(UnmanagedType.LPUTF8Str)> triple As String,
            ByRef OutTarget As IntPtr,
            ByRef OutMessage As IntPtr) As Integer
        End Function

        <DllImport(DllName, EntryPoint:="LLVMCreateTargetMachine", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMCreateTargetMachine(
            target As IntPtr,
            <MarshalAs(UnmanagedType.LPUTF8Str)> triple As String,
            <MarshalAs(UnmanagedType.LPUTF8Str)> CPU As String,
            <MarshalAs(UnmanagedType.LPUTF8Str)> Features As String,
            Level As LLVMCodeGenOptLevel,
            Reloc As LLVMRelocMode,
            CodeModel As LLVMCodeModel) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMDisposeTargetMachine", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMDisposeTargetMachine(target As IntPtr)
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMCreateTargetDataLayout", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMCreateTargetDataLayout(target As IntPtr) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMCopyStringRepOfTargetData", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMCopyStringRepOfTargetData(targetData As IntPtr) As IntPtr
        End Function

        <DllImport(DllName, EntryPoint:="LLVMDisposeTargetData", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Sub LLVMDisposeTargetData(targetData As IntPtr)
        End Sub

        <DllImport(DllName, EntryPoint:="LLVMTargetMachineEmitToFile", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
        Friend Function LLVMTargetMachineEmitToFile(
            target As IntPtr,
            [module] As IntPtr,
            <MarshalAs(UnmanagedType.LPUTF8Str)> Filename As String,
            codegen As LLVMCodeGenFileType,
            ByRef ErrorMessage As IntPtr) As Integer
        End Function

        ''' <summary>
        ''' Marshal a UTF-8 C string returned by LLVM and release it with ``LLVMDisposeMessage``.
        ''' </summary>
        Friend Function ReadAndDisposeMessage(ptr As IntPtr) As String
            If ptr = IntPtr.Zero Then
                Return ""
            End If

            Dim text As String = Marshal.PtrToStringUTF8(ptr)
            Call LLVMDisposeMessage(ptr)
            Return If(text, "")
        End Function

        Friend Function ToOptLevel(level As LLVMOptimizationLevel) As LLVMCodeGenOptLevel
            Select Case level
                Case LLVMOptimizationLevel.None
                    Return LLVMCodeGenOptLevel.None
                Case LLVMOptimizationLevel.Less
                    Return LLVMCodeGenOptLevel.Less
                Case LLVMOptimizationLevel.Aggressive
                    Return LLVMCodeGenOptLevel.Aggressive
                Case Else
                    Return LLVMCodeGenOptLevel.Default
            End Select
        End Function
    End Module
End Namespace
