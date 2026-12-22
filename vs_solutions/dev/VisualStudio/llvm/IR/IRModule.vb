#Region "Microsoft.VisualBasic::llvm\IR\IRModule.vb"

    ' Author:
    '
    '       xieguigang (xie.guigang@live.com)
    '
    ' Copyright (c) 2018 GPL3 Licensed

#End Region

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text

Namespace LLVM.IR

    ''' <summary>
    ''' A basic block with an optional label and a sequence of instructions.
    ''' </summary>
    Public Class IRBasicBlock

        Public Property Label As String
        Public ReadOnly Property Instructions As New List(Of IRInstruction)()

        Public Sub New(label As String)
            _Label = label
        End Sub

        ''' <summary>Append an instruction to this block.</summary>
        Public Function Add(instruction As IRInstruction) As IRInstruction
            If instruction Is Nothing Then
                Throw New ArgumentNullException(NameOf(instruction))
            End If

            Call Instructions.Add(instruction)
            Return instruction
        End Function

        ''' <summary>First terminator in the block, if present.</summary>
        Public ReadOnly Property Terminator As IRInstruction
            Get
                Return Instructions.FirstOrDefault(Function(i) i.IsTerminator)
            End Get
        End Property

        Public Overrides Function ToString() As String
            Dim sb As New StringBuilder()

            If Not String.IsNullOrWhiteSpace(_Label) Then
                Call sb.Append(_Label).AppendLine(":")
            End If

            For Each instruction As IRInstruction In Instructions
                Call sb.Append("  ").AppendLine(instruction.ToString())
            Next

            Return sb.ToString()
        End Function
    End Class

    ''' <summary>
    ''' An LLVM IR function definition or declaration.
    ''' </summary>
    Public Class IRFunction

        Public Property Name As String
        Public Property ReturnType As IRType
        Public ReadOnly Property Parameters As New List(Of IRParameter)()
        Public ReadOnly Property BasicBlocks As New List(Of IRBasicBlock)()
        Public Property Linkage As IRLinkage = IRLinkage.Public
        Public Property CallingConvention As IRCallingConvention = IRCallingConvention.C
        Public Property Attributes As String = ""
        Public Property IsDeclaration As Boolean

        Public Sub New(name As String, returnType As IRType, Optional paramList As IEnumerable(Of IRParameter) = Nothing,
                       Optional isDeclaration As Boolean = False)
            _Name = name
            _ReturnType = If(returnType, IRType.Void)
            _IsDeclaration = isDeclaration

            If paramList IsNot Nothing Then
                Call Parameters.AddRange(paramList)
            End If
        End Sub

        Public Function AddBlock(label As String) As IRBasicBlock
            Dim existing As IRBasicBlock = BasicBlocks.FirstOrDefault(Function(b) String.Equals(b.Label, label, StringComparison.Ordinal))

            If existing IsNot Nothing Then
                Return existing
            End If

            Dim block As New IRBasicBlock(label)
            Call BasicBlocks.Add(block)
            _IsDeclaration = False
            Return block
        End Function

        Public Function GetOrCreateBlock(label As String) As IRBasicBlock
            Return AddBlock(label)
        End Function

        ''' <summary>Append an instruction to the named block (creating it when needed).</summary>
        Public Function Append(instruction As IRInstruction, Optional blockLabel As String = "entry") As IRInstruction
            Return AddBlock(blockLabel).Add(instruction)
        End Function

        Public Overrides Function ToString() As String
            Dim sb As New StringBuilder()
            Dim params As String = String.Join(", ", Parameters.Select(Function(p) p.ToString()))
            Dim cc As String = If(_CallingConvention = IRCallingConvention.C, "", IROpCodes.CallingConvention(_CallingConvention) & " ")
            Dim attrs As String = If(String.IsNullOrWhiteSpace(_Attributes), "", " " & _Attributes.Trim())

            If _IsDeclaration OrElse BasicBlocks.Count = 0 Then
                Call sb.Append("declare ").Append(cc).Append(_ReturnType).Append(" @").Append(_Name).
                    Append("(").Append(params).Append(")").Append(attrs)
                Return sb.ToString()
            End If

            Dim linkage As String = IROpCodes.Linkage(_Linkage)
            Dim linkagePrefix As String = If(String.IsNullOrEmpty(linkage), "", linkage & " ")

            Call sb.Append("define ").Append(linkagePrefix).Append(cc).Append(_ReturnType).Append(" @").Append(_Name).
                Append("(").Append(params).Append(")").Append(attrs).AppendLine(" {")

            For Each block As IRBasicBlock In BasicBlocks
                Call sb.Append(block.ToString())
            Next

            Call sb.AppendLine("}")
            Return sb.ToString()
        End Function
    End Class

    ''' <summary>
    ''' A module-level global variable (<c>@name = private constant [N x i8] c"..."</c>).
    ''' </summary>
    Public Class IRGlobalVariable

        Public Property Name As String
        Public Property ValueType As IRType
        Public Property Initializer As IRValue
        Public Property IsConstant As Boolean = True
        Public Property Linkage As IRLinkage = IRLinkage.Private
        Public Property IsUnnamedAddr As Boolean
        Public Property IsExternal As Boolean

        Public Sub New(name As String, valueType As IRType, initializer As IRValue,
                       Optional isConstant As Boolean = True,
                       Optional linkage As IRLinkage = IRLinkage.Private,
                       Optional isUnnamedAddr As Boolean = False)
            _Name = name
            _ValueType = If(valueType, IRType.I32)
            _Initializer = initializer
            _IsConstant = isConstant
            _Linkage = linkage
            _IsUnnamedAddr = isUnnamedAddr
            _IsExternal = initializer Is Nothing
        End Sub

        Public Overrides Function ToString() As String
            Dim sb As New StringBuilder()
            Call sb.Append("@").Append(_Name).Append(" = ")

            Dim linkage As String = IROpCodes.Linkage(_Linkage)

            If Not String.IsNullOrEmpty(linkage) Then
                Call sb.Append(linkage).Append(" ")
            End If

            If _IsUnnamedAddr Then
                Call sb.Append("unnamed_addr ")
            End If

            If _IsExternal OrElse _Initializer Is Nothing Then
                Call sb.Append("external global ").Append(_ValueType)
                Return sb.ToString()
            End If

            Call sb.Append(If(_IsConstant, "constant ", "global ")).
                Append(_ValueType).Append(" ").Append(_Initializer)
            Return sb.ToString()
        End Function
    End Class

    ''' <summary>
    ''' Complete LLVM IR module: types, globals, function declarations/definitions,
    ''' and target information. Render with <see cref="ToString"/>, validate with
    ''' <see cref="Verify"/>, and compile with <see cref="Compile"/>.
    ''' </summary>
    Public Class IRModule

        Public Property Name As String
        Public Property SourceFileName As String
        Public Property TargetTriple As String = "x86_64-pc-windows-msvc"
        Public Property DataLayout As String = ""
        Public ReadOnly Property Functions As New List(Of IRFunction)()
        Public ReadOnly Property Globals As New List(Of IRGlobalVariable)()
        Public ReadOnly Property NamedStructTypes As New Dictionary(Of String, IRType)(StringComparer.Ordinal)

        Public Sub New(Optional name As String = "module")
            _Name = name
            _SourceFileName = name
        End Sub

        Public Function AddFunction([function] As IRFunction) As IRFunction
            Call Functions.Add([function])
            Return [function]
        End Function

        Public Function GetFunction(name As String) As IRFunction
            Return Functions.FirstOrDefault(Function(f) String.Equals(f.Name, name, StringComparison.Ordinal))
        End Function

        ''' <summary>Return an existing function or create a declaration with the given signature.</summary>
        Public Function DeclareFunction(name As String, returnType As IRType, ParamArray parameterTypes As IRType()) As IRFunction
            Dim existing As IRFunction = GetFunction(name)

            If existing IsNot Nothing Then
                Return existing
            End If

            Dim parameters As New List(Of IRParameter)()

            For i As Integer = 0 To parameterTypes.Length - 1
                Call parameters.Add(New IRParameter("arg" & i.ToString(), parameterTypes(i)))
            Next

            Return AddFunction(New IRFunction(name, returnType, parameters, isDeclaration:=True))
        End Function

        ''' <summary>Return an existing function or create a new definition.</summary>
        Public Function DefineFunction(name As String, returnType As IRType, ParamArray parameters As IRParameter()) As IRFunction
            Dim existing As IRFunction = GetFunction(name)

            If existing IsNot Nothing Then
                existing.IsDeclaration = False
                Return existing
            End If

            Return AddFunction(New IRFunction(name, returnType, parameters, isDeclaration:=False))
        End Function

        Public Function AddGlobal(variable As IRGlobalVariable) As IRGlobalVariable
            Call Globals.Add(variable)
            Return variable
        End Function

        Public Function AddStructType(name As String, ParamArray fields As IRType()) As IRType
            Dim type As IRType = IRType.NamedStructure(name, fields)
            _NamedStructTypes(name) = type
            Return type
        End Function

        ''' <summary>Render the complete module to valid textual LLVM IR.</summary>
        Public Overrides Function ToString() As String
            Dim sb As New StringBuilder()
            Call sb.AppendLine("; ModuleID = '" & _Name & "'")

            If Not String.IsNullOrWhiteSpace(_SourceFileName) Then
                Call sb.AppendLine("source_filename = """ & _SourceFileName.Replace(ChrW(92), ChrW(92) & ChrW(92)).Replace("""", ChrW(92) & ChrW(34)) & """")
            End If

            If Not String.IsNullOrWhiteSpace(_DataLayout) Then
                Call sb.AppendLine("target datalayout = """ & _DataLayout & """")
            End If

            If Not String.IsNullOrWhiteSpace(_TargetTriple) Then
                Call sb.AppendLine("target triple = """ & _TargetTriple & """")
            End If

            If _NamedStructTypes.Count > 0 Then
                Call sb.AppendLine()
            End If

            For Each entry As KeyValuePair(Of String, IRType) In _NamedStructTypes
                Dim fields As String = String.Join(", ", entry.Value.Fields.Select(Function(f) f.ToString()))

                If entry.Value.IsPacked Then
                    Call sb.AppendLine($"%{entry.Key} = type <{{ {fields} }}>")
                Else
                    Call sb.AppendLine($"%{entry.Key} = type {{ {fields} }}")
                End If
            Next

            If Globals.Count > 0 Then
                Call sb.AppendLine()

                For Each globalVar As IRGlobalVariable In Globals
                    Call sb.AppendLine(globalVar.ToString())
                Next
            End If

            For Each [function] As IRFunction In Functions
                Call sb.AppendLine()
                Call sb.AppendLine([function].ToString())
            Next

            Return sb.ToString()
        End Function

        ''' <summary>Write the rendered IR text to a <c>.ll</c> file.</summary>
        Public Sub Save(filePath As String)
            Dim dir As String = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(filePath))

            If Not String.IsNullOrEmpty(dir) AndAlso Not Directory.Exists(dir) Then
                Call Directory.CreateDirectory(dir)
            End If

            Call File.WriteAllText(filePath, ToString(), New UTF8Encoding(False))
        End Sub

        ''' <summary>Load an LLVM IR text file into the managed IR object model.</summary>
        Public Shared Function Load(filePath As String) As IRModule
            Return IRTextParser.Parse(File.ReadAllText(filePath))
        End Function

        ''' <summary>Parse LLVM IR text into the managed IR object model.</summary>
        Public Shared Function Parse(irText As String) As IRModule
            Return IRTextParser.Parse(irText)
        End Function

        ''' <summary>Wrap the rendered IR text in the native <see cref="LLVMModule"/> interop object.</summary>
        Public Function ToLLVMModule() As LLVMModule
            Return LLVMModule.Parse(ToString())
        End Function

        ''' <summary>Validate the generated IR through the native LLVM verifier.</summary>
        Public Sub Verify()
            Using native As LLVMModule = ToLLVMModule()
                Call native.Verify()
            End Using
        End Sub

        ''' <summary>
        ''' Compile this IR object model directly into an x86-64 executable,
        ''' object file or assembly file via the LLVM C API.
        ''' </summary>
        Public Function Compile(Optional outputFile As String = Nothing,
                                Optional options As LLVMOptions = Nothing,
                                Optional kind As LLVMOutputKind = LLVMOutputKind.Executable) As LLVMToolResult
            Return LLVMCompiler.CompileIR(Me, outputFile, options, kind)
        End Function
    End Class
End Namespace
