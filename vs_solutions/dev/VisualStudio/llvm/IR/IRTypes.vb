#Region "Microsoft.VisualBasic::llvm\IR\IRTypes.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.Collections.Generic
Imports System.Linq

Namespace LLVM.IR

    ''' <summary>
    ''' Kinds of LLVM IR types.
    ''' </summary>
    Public Enum IRTypeKind As Integer
        Void
        [Integer]
        Float16
        Float32
        Float64
        Float128
        Pointer
        [Array]
        Vector
        [Structure]
        NamedStructure
        [Function]
        Label
        Metadata
        Token
    End Enum

    ''' <summary>
    ''' LLVM linkage / visibility specifiers for globals and functions.
    ''' </summary>
    Public Enum IRLinkage As Integer
        None
        External
        Internal
        [Private]
        [Protected]
        [Public]
        DLLImport
        DLLExport
        LinkOnce
        Weak
        Appending
    End Enum

    ''' <summary>
    ''' LLVM calling conventions.
    ''' </summary>
    Public Enum IRCallingConvention As Integer
        C
        Fast
        Cold
        X86StdCall
        X86FastCall
        X86ThisCall
        Win64
    End Enum

    ''' <summary>
    ''' LLVM integer / floating-point binary opcodes.
    ''' </summary>
    Public Enum IRBinaryOp As Integer
        Add
        [Sub]
        Mul
        UDiv
        SDiv
        URem
        SRem
        Shl
        LShr
        AShr
        [And]
        [Or]
        [Xor]
        FAdd
        FSub
        FMul
        FDiv
        FRem
    End Enum

    ''' <summary>
    ''' LLVM <c>icmp</c> / <c>fcmp</c> comparison predicates.
    ''' </summary>
    Public Enum IRCompareOp As Integer
        EQ
        NE
        UGT
        UGE
        ULT
        ULE
        SGT
        SGE
        SLT
        SLE
        OEQ
        ONE
        OGT
        OGE
        OLT
        OLE
        UEQ
        UNE
    End Enum

    ''' <summary>
    ''' LLVM type conversion opcodes.
    ''' </summary>
    Public Enum IRCastOp As Integer
        Trunc
        ZExt
        SExt
        FPTrunc
        FPExt
        FPToUI
        FPToSI
        UIToFP
        SIToFP
        PtrToInt
        IntToPtr
        BitCast
        AddrSpaceCast
    End Enum

    ''' <summary>
    ''' Immutable representation of an LLVM IR type, with rendering to LLVM type syntax.
    ''' Pointers use LLVM's opaque <c>ptr</c> syntax (LLVM 15+); <see cref="ElementType"/>
    ''' is retained for semantic information such as load/store value types and GEP source types.
    ''' </summary>
    Public NotInheritable Class IRType

        Public Shared ReadOnly Void As New IRType(IRTypeKind.Void)
        Public Shared ReadOnly I1 As New IRType(IRTypeKind.Integer, 1)
        Public Shared ReadOnly I8 As New IRType(IRTypeKind.Integer, 8)
        Public Shared ReadOnly I16 As New IRType(IRTypeKind.Integer, 16)
        Public Shared ReadOnly I32 As New IRType(IRTypeKind.Integer, 32)
        Public Shared ReadOnly I64 As New IRType(IRTypeKind.Integer, 64)
        Public Shared ReadOnly I128 As New IRType(IRTypeKind.Integer, 128)
        Public Shared ReadOnly Half As New IRType(IRTypeKind.Float16)
        Public Shared ReadOnly Float As New IRType(IRTypeKind.Float32)
        Public Shared ReadOnly [Double] As New IRType(IRTypeKind.Float64)
        Public Shared ReadOnly FP128 As New IRType(IRTypeKind.Float128)
        Public Shared ReadOnly Ptr As New IRType(IRTypeKind.Pointer)
        Public Shared ReadOnly Label As New IRType(IRTypeKind.Label)
        Public Shared ReadOnly Metadata As New IRType(IRTypeKind.Metadata)
        Public Shared ReadOnly Token As New IRType(IRTypeKind.Token)

        Public ReadOnly Property Kind As IRTypeKind
        Public ReadOnly Property BitWidth As Integer
        Public ReadOnly Property ElementType As IRType
        Public ReadOnly Property Count As Integer
        Public ReadOnly Property Name As String
        Public ReadOnly Property Fields As IReadOnlyList(Of IRType)
        Public ReadOnly Property IsPacked As Boolean

        Private Sub New(kind As IRTypeKind,
                        Optional bitWidth As Integer = 0,
                        Optional elementType As IRType = Nothing,
                        Optional count As Integer = 0,
                        Optional name As String = Nothing,
                        Optional fields As IRType() = Nothing,
                        Optional isPacked As Boolean = False)
            _Kind = kind
            _BitWidth = bitWidth
            _ElementType = elementType
            _Count = count
            _Name = name
            _Fields = If(fields, New IRType() {})
            _IsPacked = isPacked
        End Sub

        ''' <summary>Create an integer type <c>iN</c>.</summary>
        Public Shared Function Int(bitWidth As Integer) As IRType
            If bitWidth <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(bitWidth), "LLVM integer width must be positive")
            End If

            Return New IRType(IRTypeKind.Integer, bitWidth)
        End Function

        ''' <summary>Create an opaque pointer type <c>ptr</c> with an optional semantic element type.</summary>
        Public Shared Function Pointer(Optional elementType As IRType = Nothing) As IRType
            Return New IRType(IRTypeKind.Pointer, elementType:=elementType)
        End Function

        ''' <summary>Create a fixed-size array type <c>[N x T]</c>.</summary>
        Public Shared Function Array(elementType As IRType, count As Integer) As IRType
            If elementType Is Nothing Then
                Throw New ArgumentNullException(NameOf(elementType))
            End If

            Return New IRType(IRTypeKind.Array, elementType:=elementType, count:=count)
        End Function

        ''' <summary>Create a fixed-size vector type <c>&lt;N x T&gt;</c>.</summary>
        Public Shared Function Vector(elementType As IRType, count As Integer) As IRType
            If elementType Is Nothing Then
                Throw New ArgumentNullException(NameOf(elementType))
            End If

            Return New IRType(IRTypeKind.Vector, elementType:=elementType, count:=count)
        End Function

        ''' <summary>Create a literal struct type <c>{ T1, T2 }</c>.</summary>
        Public Shared Function [Structure](ParamArray fieldTypes As IRType()) As IRType
            Return New IRType(IRTypeKind.Structure, fields:=If(fieldTypes, New IRType() {}))
        End Function

        ''' <summary>Create a packed literal struct type <c>&lt;{ T1, T2 }&gt;</c>.</summary>
        Public Shared Function PackedStructure(ParamArray fieldTypes As IRType()) As IRType
            Return New IRType(IRTypeKind.Structure, fields:=If(fieldTypes, New IRType() {}), isPacked:=True)
        End Function

        ''' <summary>Create a reference to a module-level named struct <c>%Name</c>.</summary>
        Public Shared Function NamedStructure(name As String, ParamArray fieldTypes As IRType()) As IRType
            If String.IsNullOrWhiteSpace(name) Then
                Throw New ArgumentException("Struct name cannot be empty", NameOf(name))
            End If

            Return New IRType(IRTypeKind.NamedStructure, name:=name, fields:=If(fieldTypes, New IRType() {}))
        End Function

        ''' <summary>Create a function type <c>Ret (Arg1, Arg2)</c>.</summary>
        Public Shared Function FunctionType(returnType As IRType, ParamArray parameterTypes As IRType()) As IRType
            Return New IRType(IRTypeKind.Function, elementType:=returnType, fields:=If(parameterTypes, New IRType() {}))
        End Function

        Public Overrides Function ToString() As String
            Select Case _Kind
                Case IRTypeKind.Void
                    Return "void"
                Case IRTypeKind.Integer
                    Return "i" & _BitWidth.ToString()
                Case IRTypeKind.Float16
                    Return "half"
                Case IRTypeKind.Float32
                    Return "float"
                Case IRTypeKind.Float64
                    Return "double"
                Case IRTypeKind.Float128
                    Return "fp128"
                Case IRTypeKind.Pointer
                    Return "ptr"
                Case IRTypeKind.Array
                    Return $"[{_Count} x {_ElementType}]"
                Case IRTypeKind.Vector
                    Return $"<{_Count} x {_ElementType}>"
                Case IRTypeKind.Structure
                    Dim body As String = String.Join(", ", _Fields.Select(Function(f) f.ToString()))
                    Return If(_IsPacked, $"<{{ {body} }}>", $"{{ {body} }}")
                Case IRTypeKind.NamedStructure
                    Return "%" & _Name
                Case IRTypeKind.Function
                    Return $"{_ElementType} ({String.Join(", ", _Fields.Select(Function(f) f.ToString()))})"
                Case IRTypeKind.Label
                    Return "label"
                Case IRTypeKind.Metadata
                    Return "metadata"
                Case IRTypeKind.Token
                    Return "token"
                Case Else
                    Throw New InvalidOperationException($"Unsupported IR type kind: {_Kind}")
            End Select
        End Function
    End Class

    ''' <summary>
    ''' Helper methods for mapping LLVM IR opcode enums to their textual spellings.
    ''' </summary>
    Public Module IROpCodes

        Public Function Binary(op As IRBinaryOp) As String
            Select Case op
                Case IRBinaryOp.Add : Return "add"
                Case IRBinaryOp.Sub : Return "sub"
                Case IRBinaryOp.Mul : Return "mul"
                Case IRBinaryOp.UDiv : Return "udiv"
                Case IRBinaryOp.SDiv : Return "sdiv"
                Case IRBinaryOp.URem : Return "urem"
                Case IRBinaryOp.SRem : Return "srem"
                Case IRBinaryOp.Shl : Return "shl"
                Case IRBinaryOp.LShr : Return "lshr"
                Case IRBinaryOp.AShr : Return "ashr"
                Case IRBinaryOp.And : Return "and"
                Case IRBinaryOp.Or : Return "or"
                Case IRBinaryOp.Xor : Return "xor"
                Case IRBinaryOp.FAdd : Return "fadd"
                Case IRBinaryOp.FSub : Return "fsub"
                Case IRBinaryOp.FMul : Return "fmul"
                Case IRBinaryOp.FDiv : Return "fdiv"
                Case IRBinaryOp.FRem : Return "frem"
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(op))
            End Select
        End Function

        Public Function IsFloatingCompare(op As IRCompareOp) As Boolean
            Return op >= IRCompareOp.OEQ
        End Function

        Public Function ComparePrefix(op As IRCompareOp) As String
            Return If(IsFloatingCompare(op), "fcmp", "icmp")
        End Function

        Public Function ComparePredicate(op As IRCompareOp) As String
            Select Case op
                Case IRCompareOp.EQ : Return "eq"
                Case IRCompareOp.NE : Return "ne"
                Case IRCompareOp.UGT : Return "ugt"
                Case IRCompareOp.UGE : Return "uge"
                Case IRCompareOp.ULT : Return "ult"
                Case IRCompareOp.ULE : Return "ule"
                Case IRCompareOp.SGT : Return "sgt"
                Case IRCompareOp.SGE : Return "sge"
                Case IRCompareOp.SLT : Return "slt"
                Case IRCompareOp.SLE : Return "sle"
                Case IRCompareOp.OEQ : Return "oeq"
                Case IRCompareOp.ONE : Return "one"
                Case IRCompareOp.OGT : Return "ogt"
                Case IRCompareOp.OGE : Return "oge"
                Case IRCompareOp.OLT : Return "olt"
                Case IRCompareOp.OLE : Return "ole"
                Case IRCompareOp.UEQ : Return "ueq"
                Case IRCompareOp.UNE : Return "une"
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(op))
            End Select
        End Function

        Public Function Cast(op As IRCastOp) As String
            Select Case op
                Case IRCastOp.Trunc : Return "trunc"
                Case IRCastOp.ZExt : Return "zext"
                Case IRCastOp.SExt : Return "sext"
                Case IRCastOp.FPTrunc : Return "fptrunc"
                Case IRCastOp.FPExt : Return "fpext"
                Case IRCastOp.FPToUI : Return "fptoui"
                Case IRCastOp.FPToSI : Return "fptosi"
                Case IRCastOp.UIToFP : Return "uitofp"
                Case IRCastOp.SIToFP : Return "sitofp"
                Case IRCastOp.PtrToInt : Return "ptrtoint"
                Case IRCastOp.IntToPtr : Return "inttoptr"
                Case IRCastOp.BitCast : Return "bitcast"
                Case IRCastOp.AddrSpaceCast : Return "addrspacecast"
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(op))
            End Select
        End Function

        Public Function Linkage(value As IRLinkage) As String
            Select Case value
                Case IRLinkage.None : Return ""
                Case IRLinkage.External : Return "external"
                Case IRLinkage.Internal : Return "internal"
                Case IRLinkage.Private : Return "private"
                Case IRLinkage.Protected : Return "protected"
                Case IRLinkage.Public : Return "dso_local"
                Case IRLinkage.DLLImport : Return "dllimport"
                Case IRLinkage.DLLExport : Return "dllexport"
                Case IRLinkage.LinkOnce : Return "linkonce"
                Case IRLinkage.Weak : Return "weak"
                Case IRLinkage.Appending : Return "appending"
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(value))
            End Select
        End Function

        Public Function CallingConvention(cc As IRCallingConvention) As String
            Select Case cc
                Case IRCallingConvention.C : Return "ccc"
                Case IRCallingConvention.Fast : Return "fastcc"
                Case IRCallingConvention.Cold : Return "coldcc"
                Case IRCallingConvention.X86StdCall : Return "x86_stdcallcc"
                Case IRCallingConvention.X86FastCall : Return "x86_fastcallcc"
                Case IRCallingConvention.X86ThisCall : Return "x86_thiscallcc"
                Case IRCallingConvention.Win64 : Return "win64cc"
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(cc))
            End Select
        End Function
    End Module
End Namespace
