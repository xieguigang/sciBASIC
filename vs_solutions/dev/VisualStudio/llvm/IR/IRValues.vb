#Region "Microsoft.VisualBasic::llvm\IR\IRValues.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text

Namespace LLVM.IR

    ''' <summary>
    ''' Base class of all LLVM IR operands (registers, parameters, globals and constants).
    ''' </summary>
    Public MustInherit Class IRValue

        Public MustOverride ReadOnly Property Type As IRType

        ''' <summary>
        ''' Interpret a textual IR operand: <c>%name</c> becomes a local register,
        ''' <c>@name</c> becomes a global reference, anything else becomes a constant literal.
        ''' </summary>
        Public Shared Function Parse(token As String, Optional type As IRType = Nothing) As IRValue
            If String.IsNullOrWhiteSpace(token) Then
                Throw New ArgumentException("IR operand cannot be empty", NameOf(token))
            End If

            Dim text As String = token.Trim()

            If text.StartsWith("%"c) Then
                Return New IRRegister(text.Substring(1), If(type, IRType.I32))
            ElseIf text.StartsWith("@"c) Then
                Return New IRGlobalRef(text.Substring(1), If(type, IRType.Ptr))
            Else
                Return New IRConstant(If(type, IRType.I32), text)
            End If
        End Function
    End Class

    ''' <summary>
    ''' An SSA local value / virtual register (<c>%name</c>).
    ''' </summary>
    Public NotInheritable Class IRRegister
        Inherits IRValue

        Public ReadOnly Property Name As String
        Public Overrides ReadOnly Property Type As IRType

        Public Sub New(name As String, type As IRType)
            If String.IsNullOrWhiteSpace(name) Then
                Throw New ArgumentException("Register name cannot be empty", NameOf(name))
            End If

            _Name = name
            _Type = If(type, IRType.I32)
        End Sub

        Public Overrides Function ToString() As String
            Return "%" & _Name
        End Function
    End Class

    ''' <summary>
    ''' A named function parameter (<c>%name</c>).
    ''' </summary>
    Public NotInheritable Class IRParameter
        Inherits IRValue

        Public ReadOnly Property Name As String
        Public Overrides ReadOnly Property Type As IRType
        Public ReadOnly Property Attributes As String

        Public Sub New(name As String, type As IRType, Optional attributes As String = Nothing)
            If String.IsNullOrWhiteSpace(name) Then
                Throw New ArgumentException("Parameter name cannot be empty", NameOf(name))
            End If

            _Name = name
            _Type = If(type, IRType.I32)
            _Attributes = If(attributes, "")
        End Sub

        Public Overrides Function ToString() As String
            Dim suffix As String = If(String.IsNullOrEmpty(_Attributes), "", " " & _Attributes)
            Return $"{_Type} %{_Name}{suffix}"
        End Function
    End Class

    ''' <summary>
    ''' A reference to a module-level global value or function (<c>@name</c>).
    ''' </summary>
    Public NotInheritable Class IRGlobalRef
        Inherits IRValue

        Public ReadOnly Property Name As String
        Public Overrides ReadOnly Property Type As IRType

        Public Sub New(name As String, Optional type As IRType = Nothing)
            If String.IsNullOrWhiteSpace(name) Then
                Throw New ArgumentException("Global name cannot be empty", NameOf(name))
            End If

            _Name = name
            _Type = If(type, IRType.Ptr)
        End Sub

        Public Overrides Function ToString() As String
            Return "@" & _Name
        End Function
    End Class

    ''' <summary>
    ''' An LLVM IR constant literal, including integers, floats, booleans,
    ''' byte strings (<c>c"..."</c>), null pointers and <c>zeroinitializer</c>.
    ''' </summary>
    Public NotInheritable Class IRConstant
        Inherits IRValue

        Public Overrides ReadOnly Property Type As IRType
        Public ReadOnly Property Literal As String

        Public Sub New(type As IRType, literal As String)
            _Type = If(type, IRType.I32)
            _Literal = If(literal, "")
        End Sub

        Public Shared Function Int(value As Long, Optional bits As Integer = 32) As IRConstant
            Return New IRConstant(IRType.Int(bits), value.ToString(CultureInfo.InvariantCulture))
        End Function

        Public Shared Function UInt(value As ULong, Optional bits As Integer = 32) As IRConstant
            Return New IRConstant(IRType.Int(bits), value.ToString(CultureInfo.InvariantCulture))
        End Function

        Public Shared Function Float(value As Double, Optional type As IRType = Nothing) As IRConstant
            Dim target As IRType = If(type, IRType.Double)
            Dim text As String = value.ToString("R", CultureInfo.InvariantCulture)

            If Not text.Contains(".") AndAlso Not text.Contains("E") AndAlso Not text.Contains("e") Then
                text &= ".0"
            End If

            Return New IRConstant(target, text)
        End Function

        Public Shared Function Bool(value As Boolean) As IRConstant
            Return New IRConstant(IRType.I1, If(value, "true", "false"))
        End Function

        Public Shared Function NullPtr(Optional elementType As IRType = Nothing) As IRConstant
            Return New IRConstant(IRType.Pointer(elementType), "null")
        End Function

        Public Shared Function Zero(type As IRType) As IRConstant
            Return New IRConstant(type, "zeroinitializer")
        End Function

        Public Shared Function Undef(type As IRType) As IRConstant
            Return New IRConstant(type, "undef")
        End Function

        Public Shared Function Poison(type As IRType) As IRConstant
            Return New IRConstant(type, "poison")
        End Function

        Public Shared Function Raw(type As IRType, literal As String) As IRConstant
            Return New IRConstant(type, literal)
        End Function

        ''' <summary>
        ''' Encode a UTF-8 string as an LLVM byte-array constant <c>c"..."</c>.
        ''' Non-printable bytes are emitted as <c>\XX</c> hex escapes.
        ''' </summary>
        Public Shared Function CString(text As String, Optional nullTerminated As Boolean = True) As IRConstant
            Dim bytes As New List(Of Byte)(Encoding.UTF8.GetBytes(If(text, "")))

            If nullTerminated Then
                Call bytes.Add(0)
            End If

            Dim sb As New StringBuilder("c""")

            For Each b As Byte In bytes
                If b = 92 Then
                    ' Backslash: emit \\
                    Call sb.Append(ChrW(92) & ChrW(92))
                ElseIf b = 34 Then
                    ' Double quote: emit \"
                    Call sb.Append(ChrW(92) & ChrW(34))
                ElseIf b >= 32 AndAlso b <= 126 Then
                    Call sb.Append(ChrW(b))
                Else
                    Call sb.Append(ChrW(92) & b.ToString("X2", CultureInfo.InvariantCulture))
                End If
            Next

            Call sb.Append(""""c)
            Return New IRConstant(IRType.Array(IRType.I8, bytes.Count), sb.ToString())
        End Function

        Public Overrides Function ToString() As String
            Return _Literal
        End Function
    End Class
End Namespace
