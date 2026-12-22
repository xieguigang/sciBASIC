#Region "Microsoft.VisualBasic::llvm\LLVMModule.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.IO
Imports System.Text

Namespace LLVM

    ''' <summary>
    ''' Managed wrapper over an ``LLVMContextRef`` / ``LLVMModuleRef`` pair.
    ''' Supports parsing textual LLVM IR, constructing IR with the LLVM C builder
    ''' API, verifying modules, and emitting x86-64 object or assembly files.
    ''' </summary>
    Public Class LLVMModule
        Implements IDisposable

        Private _context As IntPtr
        Private _module As IntPtr
        Private _disposed As Boolean

        Private Sub New(context As IntPtr, [module] As IntPtr)
            _context = context
            _module = [module]
        End Sub

        ''' <summary>
        ''' Create an empty LLVM module in a fresh context.
        ''' </summary>
        Public Shared Function Create(Optional name As String = "module") As LLVMModule
            Call LLVMConfig.InitializeTargets()

            Dim context As IntPtr = LLVMNative.LLVMContextCreate()

            If context = IntPtr.Zero Then
                Throw New InvalidOperationException("LLVMContextCreate failed.")
            End If

            Dim [module] As IntPtr = LLVMNative.LLVMModuleCreateWithNameInContext(name, context)

            If [module] = IntPtr.Zero Then
                Call LLVMNative.LLVMContextDispose(context)
                Throw New InvalidOperationException("LLVMModuleCreateWithNameInContext failed.")
            End If

            Return New LLVMModule(context, [module])
        End Function

        ''' <summary>
        ''' Parse textual LLVM IR into a module via ``LLVMParseIRInContext``.
        ''' </summary>
        Public Shared Function Parse(irText As String, Optional name As String = "ir-module") As LLVMModule
            If irText Is Nothing Then
                Throw New ArgumentNullException(NameOf(irText))
            End If

            Call LLVMConfig.InitializeTargets()

            Dim context As IntPtr = LLVMNative.LLVMContextCreate()
            Dim bytes As Byte() = Encoding.UTF8.GetBytes(irText)
            Dim memBuf As IntPtr = LLVMNative.LLVMCreateMemoryBufferWithMemoryRangeCopy(bytes, New UIntPtr(CULng(bytes.Length)), name)

            If memBuf = IntPtr.Zero Then
                Call LLVMNative.LLVMContextDispose(context)
                Throw New InvalidOperationException("LLVMCreateMemoryBufferWithMemoryRangeCopy failed.")
            End If

            Dim [module] As IntPtr = IntPtr.Zero
            Dim errPtr As IntPtr = IntPtr.Zero
            Dim failed As Integer = LLVMNative.LLVMParseIRInContext(context, memBuf, [module], errPtr)

            If failed <> 0 Then
                Dim message As String = LLVMNative.ReadAndDisposeMessage(errPtr)
                Call LLVMNative.LLVMContextDispose(context)
                Throw New InvalidOperationException("LLVM IR parse failed: " & message)
            End If

            If errPtr <> IntPtr.Zero Then
                Call LLVMNative.LLVMDisposeMessage(errPtr)
            End If

            Return New LLVMModule(context, [module])
        End Function

        ''' <summary>
        ''' Parse an LLVM IR file (``.ll``) or bitcode file (``.bc``) into a module.
        ''' </summary>
        Public Shared Function ParseFile(irFile As String) As LLVMModule
            If String.IsNullOrWhiteSpace(irFile) OrElse Not File.Exists(irFile) Then
                Throw New FileNotFoundException("LLVM IR file not found", irFile)
            End If

            Call LLVMConfig.InitializeTargets()

            Dim context As IntPtr = LLVMNative.LLVMContextCreate()
            Dim memBuf As IntPtr = IntPtr.Zero
            Dim errPtr As IntPtr = IntPtr.Zero
            Dim failed As Integer = LLVMNative.LLVMCreateMemoryBufferWithContentsOfFile(irFile, memBuf, errPtr)

            If failed <> 0 Then
                Dim message As String = LLVMNative.ReadAndDisposeMessage(errPtr)
                Call LLVMNative.LLVMContextDispose(context)
                Throw New InvalidOperationException("Cannot read LLVM IR file: " & message)
            End If

            Dim [module] As IntPtr = IntPtr.Zero
            failed = LLVMNative.LLVMParseIRInContext(context, memBuf, [module], errPtr)

            If failed <> 0 Then
                Dim message As String = LLVMNative.ReadAndDisposeMessage(errPtr)
                Call LLVMNative.LLVMContextDispose(context)
                Throw New InvalidOperationException("LLVM IR parse failed: " & message)
            End If

            If errPtr <> IntPtr.Zero Then
                Call LLVMNative.LLVMDisposeMessage(errPtr)
            End If

            Return New LLVMModule(context, [module])
        End Function

        ''' <summary>
        ''' Print the module back to textual LLVM IR via ``LLVMPrintModuleToString``.
        ''' </summary>
        Public ReadOnly Property IRText As String
            Get
                CheckDisposed()
                Return LLVMNative.ReadAndDisposeMessage(LLVMNative.LLVMPrintModuleToString(_module))
            End Get
        End Property

        ''' <summary>
        ''' Verify the module with the LLVM verifier (``LLVMVerifyModule``).
        ''' </summary>
        Public Sub Verify()
            CheckDisposed()

            Dim errPtr As IntPtr = IntPtr.Zero
            Dim failed As Integer = LLVMNative.LLVMVerifyModule(_module, LLVMNative.LLVMVerifierFailureAction.ReturnStatusAction, errPtr)

            If failed <> 0 Then
                Throw New InvalidOperationException("LLVM module verification failed: " & LLVMNative.ReadAndDisposeMessage(errPtr))
            End If

            If errPtr <> IntPtr.Zero Then
                Call LLVMNative.LLVMDisposeMessage(errPtr)
            End If
        End Sub

        ''' <summary>
        ''' Set the target triple string recorded in the module.
        ''' </summary>
        Public Sub SetTarget(triple As String)
            CheckDisposed()
            Call LLVMNative.LLVMSetTarget(_module, triple)
        End Sub

        ''' <summary>
        ''' Set the target data layout string recorded in the module.
        ''' </summary>
        Public Sub SetDataLayout(dataLayout As String)
            CheckDisposed()
            Call LLVMNative.LLVMSetDataLayout(_module, dataLayout)
        End Sub

        ''' <summary>
        ''' Build ``define i32 @name(i32 %a, i32 %b) { %sum = add i32 %a, %b; ret i32 %sum }``
        ''' directly through the LLVM C builder API.
        ''' </summary>
        Public Function AddInt32AddFunction(name As String) As IntPtr
            CheckDisposed()

            Dim i32 As IntPtr = LLVMNative.LLVMInt32TypeInContext(_context)
            Dim params As IntPtr() = {i32, i32}
            Dim fnType As IntPtr = LLVMNative.LLVMFunctionType(i32, params, CUInt(params.Length), 0)
            Dim fn As IntPtr = LLVMNative.LLVMAddFunction(_module, name, fnType)
            Dim entry As IntPtr = LLVMNative.LLVMAppendBasicBlock(fn, "entry")
            Dim builder As IntPtr = LLVMNative.LLVMCreateBuilderInContext(_context)

            Try
                Call LLVMNative.LLVMPositionBuilderAtEnd(builder, entry)
                Dim lhs As IntPtr = LLVMNative.LLVMGetParam(fn, 0UI)
                Dim rhs As IntPtr = LLVMNative.LLVMGetParam(fn, 1UI)
                Dim sum As IntPtr = LLVMNative.LLVMBuildAdd(builder, lhs, rhs, "sum")
                Call LLVMNative.LLVMBuildRet(builder, sum)
            Finally
                Call LLVMNative.LLVMDisposeBuilder(builder)
            End Try

            Return fn
        End Function

        ''' <summary>
        ''' Build ``define i32 @name() { ret i32 value }`` via the LLVM C builder API.
        ''' </summary>
        Public Function AddInt32ConstantFunction(name As String, value As Integer) As IntPtr
            CheckDisposed()

            Dim i32 As IntPtr = LLVMNative.LLVMInt32TypeInContext(_context)
            Dim fnType As IntPtr = LLVMNative.LLVMFunctionType(i32, Nothing, 0UI, 0)
            Dim fn As IntPtr = LLVMNative.LLVMAddFunction(_module, name, fnType)
            Dim entry As IntPtr = LLVMNative.LLVMAppendBasicBlock(fn, "entry")
            Dim builder As IntPtr = LLVMNative.LLVMCreateBuilderInContext(_context)

            Try
                Call LLVMNative.LLVMPositionBuilderAtEnd(builder, entry)
                Dim constant As IntPtr = LLVMNative.LLVMConstInt(i32, CULng(BitConverter.ToUInt32(BitConverter.GetBytes(value), 0)), 0)
                Call LLVMNative.LLVMBuildRet(builder, constant)
            Finally
                Call LLVMNative.LLVMDisposeBuilder(builder)
            End Try

            Return fn
        End Function

        ''' <summary>
        ''' Emit an x86-64 object file (.obj) or assembly file (.asm) from this
        ''' module using ``LLVMCreateTargetMachine`` + ``LLVMTargetMachineEmitToFile``.
        ''' </summary>
        Public Sub EmitToFile(outputPath As String,
                              Optional kind As LLVMOutputKind = LLVMOutputKind.ObjectFile,
                              Optional options As LLVMOptions = Nothing)
            CheckDisposed()

            If String.IsNullOrWhiteSpace(outputPath) Then
                Throw New ArgumentException("Output path cannot be empty", NameOf(outputPath))
            End If

            Dim opts As LLVMOptions = If(options, New LLVMOptions())
            Dim targetMachine As IntPtr = CreateTargetMachine(opts)
            Dim errPtr As IntPtr = IntPtr.Zero
            Dim fileType As LLVMNative.LLVMCodeGenFileType =
                If(kind = LLVMOutputKind.AssemblyFile, LLVMNative.LLVMCodeGenFileType.AssemblyFile, LLVMNative.LLVMCodeGenFileType.ObjectFile)

            Try
                Dim dir As String = Path.GetDirectoryName(Path.GetFullPath(outputPath))

                If Not String.IsNullOrEmpty(dir) AndAlso Not Directory.Exists(dir) Then
                    Call Directory.CreateDirectory(dir)
                End If

                Dim failed As Integer = LLVMNative.LLVMTargetMachineEmitToFile(
                    targetMachine, _module, Path.GetFullPath(outputPath), fileType, errPtr)

                If failed <> 0 Then
                    Throw New InvalidOperationException("LLVMTargetMachineEmitToFile failed: " & LLVMNative.ReadAndDisposeMessage(errPtr))
                End If

                If errPtr <> IntPtr.Zero Then
                    Call LLVMNative.LLVMDisposeMessage(errPtr)
                End If
            Finally
                Call LLVMNative.LLVMDisposeTargetMachine(targetMachine)
            End Try
        End Sub

        ''' <summary>
        ''' Create an x86-64 ``LLVMTargetMachineRef`` for the given options.
        ''' </summary>
        Friend Shared Function CreateTargetMachine(options As LLVMOptions) As IntPtr
            Call LLVMConfig.InitializeTargets()

            Dim triple As String = If(options.TargetTriple, "x86_64-pc-windows-msvc")
            Dim target As IntPtr = IntPtr.Zero
            Dim errPtr As IntPtr = IntPtr.Zero
            Dim failed As Integer = LLVMNative.LLVMGetTargetFromTriple(triple, target, errPtr)

            If failed <> 0 Then
                Throw New InvalidOperationException("LLVMGetTargetFromTriple failed: " & LLVMNative.ReadAndDisposeMessage(errPtr))
            End If

            If errPtr <> IntPtr.Zero Then
                Call LLVMNative.LLVMDisposeMessage(errPtr)
            End If

            Dim targetMachine As IntPtr = LLVMNative.LLVMCreateTargetMachine(
                target,
                triple,
                If(options.Cpu, ""),
                If(options.Features, ""),
                LLVMNative.ToOptLevel(options.Optimization),
                LLVMNative.LLVMRelocMode.Default,
                LLVMNative.LLVMCodeModel.Default)

            If targetMachine = IntPtr.Zero Then
                Throw New InvalidOperationException($"LLVMCreateTargetMachine failed for triple: {triple}")
            End If

            Return targetMachine
        End Function

        ''' <summary>
        ''' Return the data layout string of the configured target machine.
        ''' </summary>
        Friend Shared Function GetTargetDataLayout(options As LLVMOptions) As String
            Dim targetMachine As IntPtr = CreateTargetMachine(options)
            Dim targetData As IntPtr = LLVMNative.LLVMCreateTargetDataLayout(targetMachine)

            Try
                Return LLVMNative.ReadAndDisposeMessage(LLVMNative.LLVMCopyStringRepOfTargetData(targetData))
            Finally
                If targetData <> IntPtr.Zero Then
                    Call LLVMNative.LLVMDisposeTargetData(targetData)
                End If

                Call LLVMNative.LLVMDisposeTargetMachine(targetMachine)
            End Try
        End Function

        Private Sub CheckDisposed()
            If _disposed Then
                Throw New ObjectDisposedException(NameOf(LLVMModule))
            End If
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then
                Return
            End If

            If _module <> IntPtr.Zero Then
                Call LLVMNative.LLVMDisposeModule(_module)
                _module = IntPtr.Zero
            End If

            If _context <> IntPtr.Zero Then
                Call LLVMNative.LLVMContextDispose(_context)
                _context = IntPtr.Zero
            End If

            _disposed = True
            GC.SuppressFinalize(Me)
        End Sub

        Protected Overrides Sub Finalize()
            Try
                Call Dispose()
            Catch
                ' Ignore cleanup errors during finalization.
            End Try
        End Sub
    End Class
End Namespace
