#Region "Microsoft.VisualBasic::llvm\LLVMConfig.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices

Namespace LLVM

    ''' <summary>
    ''' Locates the LLVM toolchain and resolves ``LLVM-C.dll`` for the managed
    ''' P/Invoke declarations. The LLVM installation directory can be configured
    ''' at runtime via <see cref="SetLLVMBinPath"/> or the ``LLVM_BIN_DIR`` /
    ''' ``LLVM_HOME`` environment variables.
    ''' </summary>
    Public Module LLVMConfig

        ''' <summary>
        ''' Well-known x86-64 LLVM installation used by this project on Windows x64 hosts.
        ''' </summary>
        Public Const DefaultX64LLVMRoot As String = "C:\clang+llvm-23.1.7-x86_64-pc-windows-msvc"

        ''' <summary>
        ''' Well-known ARM64 LLVM installation (for ARM64 hosts only).
        ''' </summary>
        Public Const DefaultLLVMRoot As String = "C:\clang+llvm-23.1.8-aarch64-pc-windows-msvc"

        Private Const NativeLibraryName As String = "LLVM-C.dll"

        Private ReadOnly _syncLock As New Object()
        Private _overrideBinDir As String
        Private _resolverRegistered As Boolean
        Private _targetsInitialized As Boolean

        ''' <summary>
        ''' Override the LLVM bin directory (the folder containing ``LLVM-C.dll``,
        ''' ``clang.exe`` and ``lld-link.exe``). Must match the current process architecture.
        ''' </summary>
        Public Sub SetLLVMBinPath(binDir As String)
            If String.IsNullOrWhiteSpace(binDir) Then
                Throw New ArgumentException("LLVM bin directory cannot be empty", NameOf(binDir))
            End If

            If Not Directory.Exists(binDir) Then
                Throw New DirectoryNotFoundException($"LLVM bin directory does not exist: {binDir}")
            End If

            SyncLock _syncLock
                _overrideBinDir = Path.GetFullPath(binDir)
                RegisterResolver()
            End SyncLock
        End Sub

        ''' <summary>
        ''' Resolve the LLVM bin directory from explicit override, environment
        ''' variables, the default installation, or the process PATH.
        ''' </summary>
        Public Function ResolveBinDir() As String
            Dim candidate As String = _overrideBinDir

            If Not String.IsNullOrWhiteSpace(candidate) Then
                Return candidate
            End If

            candidate = Environment.GetEnvironmentVariable("LLVM_BIN_DIR")

            If Not String.IsNullOrWhiteSpace(candidate) AndAlso Directory.Exists(candidate) Then
                Return Path.GetFullPath(candidate)
            End If

            Dim home As String = Environment.GetEnvironmentVariable("LLVM_HOME")

            If Not String.IsNullOrWhiteSpace(home) Then
                candidate = Path.Combine(home, "bin")

                If Directory.Exists(candidate) Then
                    Return Path.GetFullPath(candidate)
                End If
            End If

            For Each root As String In {DefaultX64LLVMRoot, DefaultLLVMRoot}
                If Directory.Exists(root) Then
                    candidate = Path.Combine(root, "bin")

                    If File.Exists(Path.Combine(candidate, NativeLibraryName)) Then
                        Return Path.GetFullPath(candidate)
                    End If
                End If
            Next

            Dim fromPath As String = FindInPath(NativeLibraryName)

            If Not String.IsNullOrWhiteSpace(fromPath) Then
                Return Path.GetDirectoryName(fromPath)
            End If

            Return Path.GetFullPath(Path.Combine(DefaultX64LLVMRoot, "bin"))
        End Function

        ''' <summary>
        ''' Full path of ``LLVM-C.dll`` in the resolved bin directory.
        ''' </summary>
        Public ReadOnly Property LLVMCDll As String
            Get
                Return Path.Combine(ResolveBinDir(), NativeLibraryName)
            End Get
        End Property

        ''' <summary>
        ''' Full path of the clang driver executable.
        ''' </summary>
        Public ReadOnly Property ClangExe As String
            Get
                Return Path.Combine(ResolveBinDir(), "clang.exe")
            End Get
        End Property

        ''' <summary>
        ''' Full path of the lld COFF linker executable.
        ''' </summary>
        Public ReadOnly Property LldLinkExe As String
            Get
                Return Path.Combine(ResolveBinDir(), "lld-link.exe")
            End Get
        End Property

        ''' <summary>
        ''' Verify that ``LLVM-C.dll`` matches the architecture of the current
        ''' process and throw a descriptive exception if it does not.
        ''' </summary>
        Public Sub VerifyArchitecture()
            Dim dll As String = LLVMCDll

            If Not File.Exists(dll) Then
                Throw New FileNotFoundException($"LLVM C API library not found: {dll}. Set LLVM_BIN_DIR or LLVM_HOME to a matching LLVM installation.", dll)
            End If

            Dim expected As UShort = ExpectedMachine()
            Dim actual As UShort = ReadImageMachine(dll)

            If actual <> expected Then
                Throw New InvalidOperationException(
                    $"Architecture mismatch: process is {RuntimeInformation.ProcessArchitecture} (PE 0x{expected:X4}), " &
                    $"but {dll} is PE 0x{actual:X4} ({DescribeMachine(actual)}). " &
                    "Point LLVM_BIN_DIR / LLVM_HOME to an LLVM build matching the process architecture.")
            End If
        End Sub

        ''' <summary>
        ''' Register the four X86 target initialization entry points exported by
        ''' ``LLVM-C.dll``. Required before creating an x86-64 target machine.
        ''' </summary>
        Public Sub InitializeTargets()
            If _targetsInitialized Then
                Return
            End If

            SyncLock _syncLock
                If _targetsInitialized Then
                    Return
                End If

                Call VerifyArchitecture()
                Call LLVMNative.LLVMInitializeX86TargetInfo()
                Call LLVMNative.LLVMInitializeX86Target()
                Call LLVMNative.LLVMInitializeX86TargetMC()
                Call LLVMNative.LLVMInitializeX86AsmPrinter()
                Call LLVMNative.LLVMInitializeX86AsmParser()
                _targetsInitialized = True
            End SyncLock
        End Sub

        ''' <summary>
        ''' Read the PE header Machine field of a Windows executable or DLL.
        ''' </summary>
        Public Function ReadImageMachine(path As String) As UShort
            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Using reader As New BinaryReader(stream)
                    If reader.ReadUInt16() <> &H5A4D Then
                        Throw New InvalidDataException($"Not a PE image: {path}")
                    End If

                    stream.Position = &H3C
                    Dim peOffset As Integer = reader.ReadInt32()

                    If peOffset < 0 OrElse peOffset + 6 > stream.Length Then
                        Throw New InvalidDataException($"Invalid PE header offset: {path}")
                    End If

                    stream.Position = peOffset

                    If reader.ReadUInt32() <> &H4550UI Then
                        ' PE signature is 4 bytes.
                        Throw New InvalidDataException($"Invalid PE signature: {path}")
                    End If

                    Return reader.ReadUInt16()
                End Using
            End Using
        End Function

        Private Function ExpectedMachine() As UShort
            Select Case RuntimeInformation.ProcessArchitecture
                Case Architecture.X86
                    Return &H14C
                Case Architecture.X64
                    Return &H8664
                Case Architecture.Arm64
                    Return &HAA64
                Case Architecture.Arm
                    Return &H1C0
                Case Else
                    Throw New PlatformNotSupportedException($"Unsupported process architecture: {RuntimeInformation.ProcessArchitecture}")
            End Select
        End Function

        Private Function DescribeMachine(machine As UShort) As String
            Select Case machine
                Case &H14C
                    Return "x86"
                Case &H8664
                    Return "x64"
                Case &HAA64
                    Return "ARM64"
                Case &H1C0
                    Return "ARM"
                Case Else
                    Return "unknown"
            End Select
        End Function

        Private Function FindInPath(fileName As String) As String
            Dim pathEnv As String = Environment.GetEnvironmentVariable("PATH")

            If String.IsNullOrWhiteSpace(pathEnv) Then
                Return Nothing
            End If

            For Each dir As String In pathEnv.Split(Path.PathSeparator)
                If String.IsNullOrWhiteSpace(dir) Then
                    Continue For
                End If

                Try
                    Dim full As String = Path.Combine(dir.Trim(""""c), fileName)

                    If File.Exists(full) Then
                        Return full
                    End If
                Catch
                    ' Ignore invalid PATH entries.
                End Try
            Next

            Return Nothing
        End Function

        Private Sub RegisterResolver()
            If _resolverRegistered Then
                Return
            End If

            SyncLock _syncLock
                If _resolverRegistered Then
                    Return
                End If

                Call NativeLibrary.SetDllImportResolver(GetType(LLVMConfig).Assembly, AddressOf ResolveLLVMC)
                _resolverRegistered = True
            End SyncLock
        End Sub

        Private Function ResolveLLVMC(libraryName As String, assembly As Assembly, searchPath As DllImportSearchPath?) As IntPtr
            If Not String.Equals(Path.GetFileName(libraryName), NativeLibraryName, StringComparison.OrdinalIgnoreCase) Then
                Return IntPtr.Zero
            End If

            Dim dll As String = LLVMCDll

            If File.Exists(dll) Then
                Return NativeLibrary.Load(dll)
            End If

            Return IntPtr.Zero
        End Function
    End Module
End Namespace
