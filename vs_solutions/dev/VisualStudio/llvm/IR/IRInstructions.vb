#Region "Microsoft.VisualBasic::llvm\IR\IRInstructions.vb"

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

Namespace LLVM.IR

    ''' <summary>
    ''' Base class of LLVM IR instructions. Each instruction renders its own
    ''' opcode body; optional <see cref="Result"/> is prepended as an SSA assignment.
    ''' </summary>
    Public MustInherit Class IRInstruction

        Public MustOverride ReadOnly Property OpCode As String

        ''' <summary>SSA result register, or Nothing for void / terminator instructions.</summary>
        Public Property Result As IRRegister

        ''' <summary>Optional trailing metadata / inline comment.</summary>
        Public Property Metadata As String

        ''' <summary>True for control-flow terminators that end a basic block.</summary>
        Public Overridable ReadOnly Property IsTerminator As Boolean
            Get
                Return False
            End Get
        End Property

        ''' <summary>Render the instruction body without the optional <c>%result =</c> prefix.</summary>
        Public MustOverride Function ToInstructionText() As String

        Public Overrides Function ToString() As String
            Dim body As String = ToInstructionText()

            If Result IsNot Nothing Then
                body = Result.ToString() & " = " & body
            End If

            If Not String.IsNullOrWhiteSpace(Metadata) Then
                body &= " " & Metadata.Trim()
            End If

            Return body
        End Function
    End Class

    ''' <summary><c>alloca &lt;type&gt;[, align N]</c></summary>
    Public NotInheritable Class IRAllocaInstruction
        Inherits IRInstruction

        Public ReadOnly Property ValueType As IRType
        Public Property Alignment As Integer
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "alloca"
            End Get
        End Property

        Public Sub New(valueType As IRType, Optional alignment As Integer = 0)
            _ValueType = If(valueType, IRType.I32)
            _Alignment = alignment
        End Sub

        Public Overrides Function ToInstructionText() As String
            Dim align As String = If(_Alignment > 0, ", align " & _Alignment.ToString(CultureInfo.InvariantCulture), "")
            Return $"alloca {_ValueType}{align}"
        End Function
    End Class

    ''' <summary><c>store &lt;type&gt; &lt;value&gt;, ptr &lt;pointer&gt;[, align N]</c></summary>
    Public NotInheritable Class IRStoreInstruction
        Inherits IRInstruction

        Public ReadOnly Property ValueType As IRType
        Public ReadOnly Property Value As IRValue
        Public ReadOnly Property Pointer As IRValue
        Public Property Alignment As Integer
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "store"
            End Get
        End Property

        Public Sub New(valueType As IRType, value As IRValue, pointer As IRValue, Optional alignment As Integer = 0)
            _ValueType = If(valueType, If(value, IRType.I32).Type)
            _Value = value
            _Pointer = pointer
            _Alignment = alignment
        End Sub

        Public Overrides Function ToInstructionText() As String
            Dim align As String = If(_Alignment > 0, ", align " & _Alignment.ToString(CultureInfo.InvariantCulture), "")
            Return $"store {_ValueType} {_Value}, ptr {_Pointer}{align}"
        End Function
    End Class

    ''' <summary><c>load &lt;type&gt;, ptr &lt;pointer&gt;[, align N]</c></summary>
    Public NotInheritable Class IRLoadInstruction
        Inherits IRInstruction

        Public ReadOnly Property ValueType As IRType
        Public ReadOnly Property Pointer As IRValue
        Public Property Alignment As Integer
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "load"
            End Get
        End Property

        Public Sub New(valueType As IRType, pointer As IRValue, Optional alignment As Integer = 0)
            _ValueType = If(valueType, IRType.I32)
            _Pointer = pointer
            _Alignment = alignment
        End Sub

        Public Overrides Function ToInstructionText() As String
            Dim align As String = If(_Alignment > 0, ", align " & _Alignment.ToString(CultureInfo.InvariantCulture), "")
            Return $"load {_ValueType}, ptr {_Pointer}{align}"
        End Function
    End Class

    ''' <summary><c>add/sub/mul/... &lt;type&gt; &lt;lhs&gt;, &lt;rhs&gt;</c></summary>
    Public NotInheritable Class IRBinaryInstruction
        Inherits IRInstruction

        Public ReadOnly Property BinaryOp As IRBinaryOp
        Public ReadOnly Property Left As IRValue
        Public ReadOnly Property Right As IRValue
        Public ReadOnly Property OperandType As IRType
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return IROpCodes.Binary(_BinaryOp)
            End Get
        End Property

        Public Sub New(binaryOp As IRBinaryOp, left As IRValue, right As IRValue, Optional operandType As IRType = Nothing)
            _BinaryOp = binaryOp
            _Left = left
            _Right = right
            _OperandType = If(operandType, If(left, IRType.I32).Type)
        End Sub

        Public Overrides Function ToInstructionText() As String
            Return $"{OpCode} {_OperandType} {_Left}, {_Right}"
        End Function
    End Class

    ''' <summary><c>icmp</c> / <c>fcmp</c> comparison instruction.</summary>
    Public NotInheritable Class IRCompareInstruction
        Inherits IRInstruction

        Public ReadOnly Property CompareOp As IRCompareOp
        Public ReadOnly Property Left As IRValue
        Public ReadOnly Property Right As IRValue
        Public ReadOnly Property OperandType As IRType
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return IROpCodes.ComparePrefix(_CompareOp)
            End Get
        End Property

        Public Sub New(compareOp As IRCompareOp, left As IRValue, right As IRValue, Optional operandType As IRType = Nothing)
            _CompareOp = compareOp
            _Left = left
            _Right = right
            _OperandType = If(operandType, If(left, IRType.I32).Type)
        End Sub

        Public Overrides Function ToInstructionText() As String
            Return $"{OpCode} {IROpCodes.ComparePredicate(_CompareOp)} {_OperandType} {_Left}, {_Right}"
        End Function
    End Class

    ''' <summary><c>trunc/sext/bitcast/... &lt;srcType&gt; &lt;value&gt; to &lt;targetType&gt;</c></summary>
    Public NotInheritable Class IRCastInstruction
        Inherits IRInstruction

        Public ReadOnly Property CastOp As IRCastOp
        Public ReadOnly Property Value As IRValue
        Public ReadOnly Property TargetType As IRType
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return IROpCodes.Cast(_CastOp)
            End Get
        End Property

        Public Sub New(castOp As IRCastOp, value As IRValue, targetType As IRType)
            _CastOp = castOp
            _Value = value
            _TargetType = targetType
        End Sub

        Public Overrides Function ToInstructionText() As String
            Return $"{OpCode} {_Value.Type} {_Value} to {_TargetType}"
        End Function
    End Class

    ''' <summary><c>call &lt;retType&gt; @callee(args...)</c> (direct or indirect / tail call).</summary>
    Public NotInheritable Class IRCallInstruction
        Inherits IRInstruction

        Public ReadOnly Property ReturnType As IRType
        Public ReadOnly Property Callee As IRValue
        Public ReadOnly Property Arguments As IReadOnlyList(Of IRValue)
        Public Property IsTailCall As Boolean
        Public ReadOnly Property ParameterAttributes As String
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "call"
            End Get
        End Property

        Public Sub New(returnType As IRType, callee As IRValue, arguments As IEnumerable(Of IRValue),
                       Optional isTailCall As Boolean = False,
                       Optional parameterAttributes As String = Nothing)
            _ReturnType = If(returnType, IRType.Void)
            _Callee = callee
            _Arguments = If(arguments, Enumerable.Empty(Of IRValue)()).ToList()
            _IsTailCall = isTailCall
            _ParameterAttributes = If(parameterAttributes, "")
        End Sub

        Public Sub New(returnType As IRType, callee As String, ParamArray arguments As IRValue())
            Me.New(returnType, New IRGlobalRef(callee), arguments)
        End Sub

        Public Overrides Function ToInstructionText() As String
            Dim prefix As String = If(_IsTailCall, "tail ", "")
            Dim args As String = String.Join(", ", _Arguments.Select(Function(a) $"{a.Type} {a}"))
            Dim attrs As String = If(_ParameterAttributes <> "", " " & _ParameterAttributes, "")
            Return $"{prefix}call {_ReturnType} {_Callee}({args}){attrs}"
        End Function
    End Class

    ''' <summary><c>getelementptr [inbounds] &lt;srcType&gt;, ptr &lt;base&gt;, &lt;indices&gt;</c></summary>
    Public NotInheritable Class IRGetElementPtrInstruction
        Inherits IRInstruction

        Public ReadOnly Property SourceElementType As IRType
        Public ReadOnly Property BasePointer As IRValue
        Public ReadOnly Property Indices As IReadOnlyList(Of IRValue)
        Public Property InBounds As Boolean
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "getelementptr"
            End Get
        End Property

        Public Sub New(sourceElementType As IRType, basePointer As IRValue, indices As IEnumerable(Of IRValue), Optional inBounds As Boolean = True)
            _SourceElementType = If(sourceElementType, IRType.I8)
            _BasePointer = basePointer
            _Indices = If(indices, Enumerable.Empty(Of IRValue)()).ToList()
            _InBounds = inBounds
        End Sub

        Public Overrides Function ToInstructionText() As String
            Dim prefix As String = If(_InBounds, "getelementptr inbounds", "getelementptr")
            Dim idx As String = String.Join(", ", _Indices.Select(Function(i) $"{i.Type} {i}"))
            Return $"{prefix} {_SourceElementType}, ptr {_BasePointer}, {idx}"
        End Function
    End Class

    ''' <summary><c>br label %target</c></summary>
    Public NotInheritable Class IRBranchInstruction
        Inherits IRInstruction

        Public ReadOnly Property TargetLabel As String
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "br"
            End Get
        End Property
        Public Overrides ReadOnly Property IsTerminator As Boolean
            Get
                Return True
            End Get
        End Property

        Public Sub New(targetLabel As String)
            _TargetLabel = targetLabel
        End Sub

        Public Overrides Function ToInstructionText() As String
            Return $"br label %{_TargetLabel}"
        End Function
    End Class

    ''' <summary><c>br i1 &lt;cond&gt;, label %true, label %false</c></summary>
    Public NotInheritable Class IRConditionalBranchInstruction
        Inherits IRInstruction

        Public ReadOnly Property Condition As IRValue
        Public ReadOnly Property TrueLabel As String
        Public ReadOnly Property FalseLabel As String
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "br"
            End Get
        End Property
        Public Overrides ReadOnly Property IsTerminator As Boolean
            Get
                Return True
            End Get
        End Property

        Public Sub New(condition As IRValue, trueLabel As String, falseLabel As String)
            _Condition = condition
            _TrueLabel = trueLabel
            _FalseLabel = falseLabel
        End Sub

        Public Overrides Function ToInstructionText() As String
            Return $"br {_Condition.Type} {_Condition}, label %{_TrueLabel}, label %{_FalseLabel}"
        End Function
    End Class

    ''' <summary><c>switch &lt;type&gt; &lt;value&gt;, label %default [ ... ]</c></summary>
    Public NotInheritable Class IRSwitchInstruction
        Inherits IRInstruction

        Public ReadOnly Property Value As IRValue
        Public ReadOnly Property DefaultLabel As String
        Public ReadOnly Property Cases As IReadOnlyList(Of (Constant As IRValue, Label As String))
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "switch"
            End Get
        End Property
        Public Overrides ReadOnly Property IsTerminator As Boolean
            Get
                Return True
            End Get
        End Property

        Public Sub New(value As IRValue, defaultLabel As String, cases As IEnumerable(Of (IRValue, String)))
            _Value = value
            _DefaultLabel = defaultLabel
            _Cases = If(cases, Enumerable.Empty(Of (IRValue, String))()).
                Select(Function(c) (c.Item1, c.Item2)).ToList()
        End Sub

        Public Overrides Function ToInstructionText() As String
            Dim arms As String = String.Join(" ", _Cases.Select(Function(c) $"{c.Constant.Type} {c.Constant}, label %{c.Label}"))
            Return $"switch {_Value.Type} {_Value}, label %{_DefaultLabel} [ {arms} ]"
        End Function
    End Class

    ''' <summary><c>phi &lt;type&gt; [ &lt;val&gt;, %block ], ...</c></summary>
    Public NotInheritable Class IRPHIInstruction
        Inherits IRInstruction

        Public ReadOnly Property ValueType As IRType
        Public ReadOnly Property Incoming As IReadOnlyList(Of (Value As IRValue, Label As String))
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "phi"
            End Get
        End Property

        Public Sub New(valueType As IRType, incoming As IEnumerable(Of (IRValue, String)))
            _ValueType = If(valueType, IRType.I32)
            _Incoming = If(incoming, Enumerable.Empty(Of (IRValue, String))()).
                Select(Function(i) (i.Item1, i.Item2)).ToList()
        End Sub

        Public Overrides Function ToInstructionText() As String
            Dim items As String = String.Join(", ", _Incoming.Select(Function(i) $"[ {i.Value}, %{i.Label} ]"))
            Return $"phi {_ValueType} {items}"
        End Function
    End Class

    ''' <summary>Unary opcodes: <c>neg</c>, <c>fneg</c>, <c>not</c>.</summary>
    Public NotInheritable Class IRUnaryInstruction
        Inherits IRInstruction

        Public ReadOnly Property UnaryOp As String
        Public ReadOnly Property Value As IRValue
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return _UnaryOp
            End Get
        End Property

        Public Sub New(unaryOp As String, value As IRValue)
            _UnaryOp = unaryOp
            _Value = value
        End Sub

        Public Overrides Function ToInstructionText() As String
            Return $"{_UnaryOp} {_Value.Type} {_Value}"
        End Function
    End Class

    ''' <summary><c>ret void</c> or <c>ret &lt;type&gt; &lt;value&gt;</c></summary>
    Public NotInheritable Class IRReturnInstruction
        Inherits IRInstruction

        Public ReadOnly Property Value As IRValue
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "ret"
            End Get
        End Property
        Public Overrides ReadOnly Property IsTerminator As Boolean
            Get
                Return True
            End Get
        End Property

        Public Sub New(Optional value As IRValue = Nothing)
            _Value = value
        End Sub

        Public Overrides Function ToInstructionText() As String
            If _Value Is Nothing Then
                Return "ret void"
            End If

            Return $"ret {_Value.Type} {_Value}"
        End Function
    End Class

    ''' <summary>
    ''' Verbatim instruction / comment line emitted as-is. Use this as an escape
    ''' hatch when a front-end needs an LLVM construct not yet modeled here.
    ''' </summary>
    Public NotInheritable Class IRRawInstruction
        Inherits IRInstruction

        Public ReadOnly Property Text As String
        Public Overrides ReadOnly Property OpCode As String
            Get
                Return "raw"
            End Get
        End Property

        Public Sub New(text As String)
            _Text = If(text, "")
        End Sub

        Public Overrides Function ToInstructionText() As String
            Return _Text
        End Function

        Public Overrides Function ToString() As String
            Return _Text
        End Function
    End Class
End Namespace
