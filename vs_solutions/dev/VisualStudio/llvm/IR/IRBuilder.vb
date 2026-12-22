#Region "Microsoft.VisualBasic::llvm\IR\IRBuilder.vb"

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
    ''' Fluent builder for constructing an <see cref="IRModule"/> from a lexer/parser.
    ''' </summary>
    Public Class IRModuleBuilder

        Private ReadOnly _module As IRModule

        Public Sub New(Optional name As String = "module")
            _module = New IRModule(name)
        End Sub

        ''' <summary>The underlying IR module being built.</summary>
        Public ReadOnly Property IRModule As IRModule
            Get
                Return _module
            End Get
        End Property

        Public Function WithTarget(triple As String, Optional dataLayout As String = Nothing) As IRModuleBuilder
            _module.TargetTriple = triple
            _module.DataLayout = If(dataLayout, "")
            Return Me
        End Function

        ''' <summary>Declare an external function (no body).</summary>
        Public Function DeclareFunction(name As String, returnType As IRType, ParamArray parameterTypes As IRType()) As IRFunction
            Return _module.DeclareFunction(name, returnType, parameterTypes)
        End Function

        ''' <summary>Start building a function definition with typed parameters.</summary>
        Public Function DefineFunction(name As String, returnType As IRType, ParamArray parameters As IRParameter()) As IRFunctionBuilder
            Return New IRFunctionBuilder(_module.DefineFunction(name, returnType, parameters))
        End Function

        ''' <summary>Start building a function definition with auto-named parameters (<c>arg0</c>, <c>arg1</c>, ...).</summary>
        Public Function DefineFunctionWithTypes(name As String, returnType As IRType, ParamArray parameterTypes As IRType()) As IRFunctionBuilder
            Dim list As New List(Of IRParameter)()

            For i As Integer = 0 To parameterTypes.Length - 1
                Call list.Add(New IRParameter("arg" & i.ToString(), parameterTypes(i)))
            Next

            Return DefineFunction(name, returnType, list.ToArray())
        End Function

        Public Function AddGlobal(name As String,
                                  valueType As IRType,
                                  initializer As IRValue,
                                  Optional isConstant As Boolean = True,
                                  Optional linkage As IRLinkage = IRLinkage.Private,
                                  Optional isUnnamedAddr As Boolean = False) As IRGlobalVariable
            Return _module.AddGlobal(New IRGlobalVariable(name, valueType, initializer, isConstant, linkage, isUnnamedAddr))
        End Function

        ''' <summary>Add a null-terminated UTF-8 byte-string constant (<c>c"..."</c>).</summary>
        Public Function AddCString(name As String, text As String, Optional linkage As IRLinkage = IRLinkage.Private) As IRGlobalVariable
            Dim constant As IRConstant = IRConstant.CString(text)
            Return AddGlobal(name, constant.Type, constant, isConstant:=True, linkage:=linkage, isUnnamedAddr:=True)
        End Function

        Public Function AddStructType(name As String, ParamArray fields As IRType()) As IRType
            Return _module.AddStructType(name, fields)
        End Function

        ''' <summary>Return the finished IR module.</summary>
        Public Function Build() As IRModule
            Return _module
        End Function
    End Class

    ''' <summary>
    ''' Fluent builder for populating an <see cref="IRFunction"/>'s basic blocks
    ''' and instructions. Anonymous SSA registers are numbered automatically.
    ''' </summary>
    Public Class IRFunctionBuilder

        Private ReadOnly _function As IRFunction
        Private _currentBlock As IRBasicBlock
        Private _nextRegister As Integer

        Public Sub New([function] As IRFunction)
            _function = [function]
            _currentBlock = Nothing
        End Sub

        Public ReadOnly Property IRFunction As IRFunction
            Get
                Return _function
            End Get
        End Property

        ''' <summary>Switch the insertion point to a basic block (creating it if needed).</summary>
        Public Function Block(label As String) As IRFunctionBuilder
            _currentBlock = _function.GetOrCreateBlock(label)
            Return Me
        End Function

        ''' <summary>Insert an arbitrary instruction into the current block.</summary>
        Public Function Emit(instruction As IRInstruction) As IRFunctionBuilder
            Call ActiveBlock().Add(instruction)
            Return Me
        End Function

        Public Function Alloca(valueType As IRType, Optional name As String = Nothing, Optional alignment As Integer = 0) As IRRegister
            Dim reg As IRRegister = NextRegister(IRType.Pointer(valueType), name)
            Dim inst As New IRAllocaInstruction(valueType, alignment) With {.Result = reg}
            Call ActiveBlock().Add(inst)
            Return reg
        End Function

        Public Function Load(valueType As IRType, pointer As IRValue, Optional name As String = Nothing, Optional alignment As Integer = 0) As IRRegister
            Dim reg As IRRegister = NextRegister(valueType, name)
            Dim inst As New IRLoadInstruction(valueType, pointer, alignment) With {.Result = reg}
            Call ActiveBlock().Add(inst)
            Return reg
        End Function

        Public Function Store(valueType As IRType, value As IRValue, pointer As IRValue, Optional alignment As Integer = 0) As IRFunctionBuilder
            Call ActiveBlock().Add(New IRStoreInstruction(valueType, value, pointer, alignment))
            Return Me
        End Function

        Public Function Binary(op As IRBinaryOp, lhs As IRValue, rhs As IRValue,
                               Optional name As String = Nothing, Optional valueType As IRType = Nothing) As IRRegister
            Dim reg As IRRegister = NextRegister(If(valueType, lhs.Type), name)
            Dim inst As New IRBinaryInstruction(op, lhs, rhs, If(valueType, lhs.Type)) With {.Result = reg}
            Call ActiveBlock().Add(inst)
            Return reg
        End Function

        Public Function Compare(op As IRCompareOp, lhs As IRValue, rhs As IRValue, Optional name As String = Nothing) As IRRegister
            Dim reg As IRRegister = NextRegister(IRType.I1, name)
            Dim inst As New IRCompareInstruction(op, lhs, rhs) With {.Result = reg}
            Call ActiveBlock().Add(inst)
            Return reg
        End Function

        Public Function Cast(op As IRCastOp, value As IRValue, targetType As IRType, Optional name As String = Nothing) As IRRegister
            Dim reg As IRRegister = NextRegister(targetType, name)
            Dim inst As New IRCastInstruction(op, value, targetType) With {.Result = reg}
            Call ActiveBlock().Add(inst)
            Return reg
        End Function

        Public Function EmitCall(returnType As IRType, callee As IRValue, ParamArray arguments As IRValue()) As IRRegister
            Dim reg As IRRegister = NextRegister(returnType)
            Dim inst As New IRCallInstruction(returnType, callee, arguments) With {.Result = reg}
            Call ActiveBlock().Add(inst)
            Return reg
        End Function

        Public Function EmitCall(returnType As IRType, calleeName As String, ParamArray arguments As IRValue()) As IRRegister
            Return EmitCall(returnType, New IRGlobalRef(calleeName), arguments)
        End Function

        Public Function EmitCallVoid(calleeName As String, ParamArray arguments As IRValue()) As IRFunctionBuilder
            Dim inst As New IRCallInstruction(IRType.Void, New IRGlobalRef(calleeName), arguments)
            Call ActiveBlock().Add(inst)
            Return Me
        End Function

        Public Function GetElementPtr(sourceElementType As IRType, basePointer As IRValue,
                                      ParamArray indices As IRValue()) As IRRegister
            Dim reg As IRRegister = NextRegister(IRType.Pointer(sourceElementType))
            Dim inst As New IRGetElementPtrInstruction(sourceElementType, basePointer, indices, True) With {.Result = reg}
            Call ActiveBlock().Add(inst)
            Return reg
        End Function

        Public Function Phi(valueType As IRType, ParamArray incoming As (IRValue, String)()) As IRRegister
            Dim reg As IRRegister = NextRegister(valueType)
            Dim inst As New IRPHIInstruction(valueType, incoming) With {.Result = reg}
            Call ActiveBlock().Add(inst)
            Return reg
        End Function

        Public Function Branch(label As String) As IRFunctionBuilder
            Call ActiveBlock().Add(New IRBranchInstruction(label))
            Return Me
        End Function

        Public Function Branch(condition As IRValue, trueLabel As String, falseLabel As String) As IRFunctionBuilder
            Call ActiveBlock().Add(New IRConditionalBranchInstruction(condition, trueLabel, falseLabel))
            Return Me
        End Function

        Public Function Switch(value As IRValue, defaultLabel As String, ParamArray cases As (IRValue, String)()) As IRFunctionBuilder
            Call ActiveBlock().Add(New IRSwitchInstruction(value, defaultLabel, cases))
            Return Me
        End Function

        Public Function EmitReturn(Optional value As IRValue = Nothing) As IRFunctionBuilder
            Call ActiveBlock().Add(New IRReturnInstruction(value))
            Return Me
        End Function

        ''' <summary>Emit a verbatim IR line (escape hatch for uncommon LLVM constructs).</summary>
        Public Function Raw(text As String) As IRFunctionBuilder
            Call ActiveBlock().Add(New IRRawInstruction(text))
            Return Me
        End Function

        Private Function ActiveBlock() As IRBasicBlock
            If _currentBlock Is Nothing Then
                _currentBlock = _function.AddBlock("entry")
            End If

            Return _currentBlock
        End Function

        Private Function NextRegister(type As IRType, Optional name As String = Nothing) As IRRegister
            If Not String.IsNullOrWhiteSpace(name) Then
                Return New IRRegister(name, type)
            End If

            Dim reg As New IRRegister(_nextRegister.ToString(), type)
            _nextRegister += 1
            Return reg
        End Function
    End Class
End Namespace
