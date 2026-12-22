#Region "Microsoft.VisualBasic::llvm\IR\IRTextParser.vb"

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
    ''' Lightweight parser that reconstructs an <see cref="IRModule"/> object model
    ''' from LLVM IR text. Unrecognized statements are preserved verbatim as
    ''' <see cref="IRRawInstruction"/> so no information is lost on round-trip.
    ''' </summary>
    Public Module IRTextParser

        Public Function Parse(irText As String) As IRModule
            Dim [module] As New IRModule("module")
            Dim lines As String() = If(irText, "").Replace(vbCrLf, vbLf).Split(ControlChars.Lf)
            Dim i As Integer = 0

            While i < lines.Length
                Dim line As String = lines(i).Trim()

                If line.Length = 0 Then
                    i += 1
                    Continue While
                End If

                If line.StartsWith(";"c) Then
                    Dim id As String = ParseQuotedValue(line, "ModuleID = ")

                    If Not String.IsNullOrEmpty(id) Then
                        [module].Name = id
                        [module].SourceFileName = id
                    End If

                    i += 1
                    Continue While
                End If

                Dim tokens As List(Of String) = Tokenize(line)

                If tokens.Count = 0 Then
                    i += 1
                    Continue While
                End If

                If tokens(0) = "source_filename" AndAlso tokens.Count >= 3 AndAlso tokens(2).StartsWith(""""c) Then
                    [module].SourceFileName = Unquote(tokens(2))
                ElseIf tokens(0) = "target" AndAlso tokens.Count >= 4 AndAlso tokens(2) = "=" Then
                    If tokens(1) = "datalayout" Then
                        [module].DataLayout = Unquote(tokens(3))
                    ElseIf tokens(1) = "triple" Then
                        [module].TargetTriple = Unquote(tokens(3))
                    End If
                ElseIf tokens(0).StartsWith("%"c) AndAlso tokens.Count >= 4 AndAlso tokens(2) = "type" Then
                    Dim fields As New List(Of IRType)()
                    Dim pos As Integer = 3
                    Call ReadStructFields(tokens, pos, fields)
                    Call [module].AddStructType(tokens(0).Substring(1), fields.ToArray())
                ElseIf tokens(0).StartsWith("@"c) Then
                    Call ParseGlobal([module], tokens)
                ElseIf tokens(0) = "declare" Then
                    Call [module].AddFunction(ParseSignature(tokens, isDeclaration:=True))
                ElseIf tokens(0) = "define" Then
                    Dim fn As IRFunction = ParseSignature(tokens, isDeclaration:=False)
                    Call [module].AddFunction(fn)
                    i += 1

                    While i < lines.Length
                        Dim body As String = lines(i).TrimEnd()

                        If body.Trim() = "}" Then
                            Exit While
                        End If

                        Call ParseFunctionLine(fn, body.Trim())
                        i += 1
                    End While
                End If

                i += 1
            End While

            Return [module]
        End Function

        Private Function ParseQuotedValue(line As String, prefix As String) As String
            Dim idx As Integer = line.IndexOf(prefix, StringComparison.Ordinal)

            If idx < 0 Then
                Return Nothing
            End If

            Dim start As Integer = idx + prefix.Length
            Dim endQuote As Integer = line.IndexOf("'"c, start)

            If endQuote < 0 Then
                Return Nothing
            End If

            Return line.Substring(start, endQuote - start)
        End Function

        Private Function Unquote(token As String) As String
            Dim inner As String = token

            If inner.StartsWith(""""c) AndAlso inner.EndsWith(""""c) AndAlso inner.Length >= 2 Then
                inner = inner.Substring(1, inner.Length - 2)
            End If

            Return inner.Replace(ChrW(92) & ChrW(34), """").Replace(ChrW(92) & ChrW(92), ChrW(92))
        End Function

        ''' <summary>
        ''' Tokenize an IR line. Quoted strings stay intact; structural characters
        ''' <c>( ) [ ] { } &lt; &gt; ,</c> become standalone tokens.
        ''' </summary>
        Private Function Tokenize(line As String) As List(Of String)
            Dim tokens As New List(Of String)()
            Dim i As Integer = 0

            While i < line.Length
                Dim c As Char = line(i)

                If Char.IsWhiteSpace(c) Then
                    i += 1
                ElseIf c = ";"c Then
                    Exit While
                ElseIf c = "("c OrElse c = ")"c OrElse c = "["c OrElse c = "]"c OrElse c = "{"c OrElse c = "}"c OrElse c = "<"c OrElse c = ">"c OrElse c = ","c Then
                    If c = "<"c AndAlso i + 1 < line.Length AndAlso line(i + 1) = "{"c Then
                        Call tokens.Add("<{")
                        i += 2
                    ElseIf c = "}"c AndAlso i + 1 < line.Length AndAlso line(i + 1) = ">"c Then
                        Call tokens.Add("}>")
                        i += 2
                    Else
                        Call tokens.Add(c.ToString())
                        i += 1
                    End If
                ElseIf c = "c"c AndAlso i + 1 < line.Length AndAlso line(i + 1) = """"c Then
                    Dim start As Integer = i
                    i += 1

                    While i < line.Length
                        If line(i) = ChrW(92) AndAlso i + 1 < line.Length Then
                            i += 2
                        ElseIf line(i) = """"c Then
                            i += 1
                            Exit While
                        Else
                            i += 1
                        End If
                    End While

                    Call tokens.Add(line.Substring(start, i - start))
                ElseIf c = """"c Then
                    Dim start As Integer = i
                    i += 1

                    While i < line.Length
                        If line(i) = ChrW(92) AndAlso i + 1 < line.Length Then
                            i += 2
                        ElseIf line(i) = """"c Then
                            i += 1
                            Exit While
                        Else
                            i += 1
                        End If
                    End While

                    Call tokens.Add(line.Substring(start, i - start))
                Else
                    Dim start As Integer = i

                    While i < line.Length AndAlso Not Char.IsWhiteSpace(line(i)) AndAlso
                          line(i) <> "("c AndAlso line(i) <> ")"c AndAlso line(i) <> "["c AndAlso line(i) <> "]"c AndAlso
                          line(i) <> "{"c AndAlso line(i) <> "}"c AndAlso line(i) <> "<"c AndAlso line(i) <> ">"c AndAlso
                          line(i) <> ","c AndAlso line(i) <> ";"c AndAlso line(i) <> """"c
                        i += 1
                    End While

                    Call tokens.Add(line.Substring(start, i - start))
                End If
            End While

            Return tokens
        End Function

        Private Function ReadType(tokens As List(Of String), ByRef pos As Integer) As IRType
            If pos >= tokens.Count Then
                Throw New FormatException("Unexpected end of IR while reading a type")
            End If

            Dim token As String = tokens(pos)
            pos += 1

            Select Case token
                Case "void" : Return IRType.Void
                Case "ptr" : Return IRType.Ptr
                Case "half" : Return IRType.Half
                Case "float" : Return IRType.Float
                Case "double" : Return IRType.Double
                Case "fp128" : Return IRType.FP128
                Case "label" : Return IRType.Label
                Case "metadata" : Return IRType.Metadata
                Case "token" : Return IRType.Token
                Case "["
                    Dim count As Integer = Integer.Parse(tokens(pos), CultureInfo.InvariantCulture)
                    pos += 1

                    If tokens(pos) <> "x" Then
                        Throw New FormatException("Expected 'x' in array type")
                    End If

                    pos += 1
                    Dim elem As IRType = ReadType(tokens, pos)

                    If tokens(pos) <> "]" Then
                        Throw New FormatException("Expected ']' in array type")
                    End If

                    pos += 1
                    Return IRType.Array(elem, count)
                Case "<"
                    Dim count As Integer = Integer.Parse(tokens(pos), CultureInfo.InvariantCulture)
                    pos += 1

                    If tokens(pos) <> "x" Then
                        Throw New FormatException("Expected 'x' in vector type")
                    End If

                    pos += 1
                    Dim elem As IRType = ReadType(tokens, pos)

                    If tokens(pos) <> ">" Then
                        Throw New FormatException("Expected '>' in vector type")
                    End If

                    pos += 1
                    Return IRType.Vector(elem, count)
                Case "{", "<{"
                    Dim fields As New List(Of IRType)()
                    Call ReadStructFields(tokens, pos, fields, fromOpenToken:=True)
                    Return If(token = "<{", IRType.PackedStructure(fields.ToArray()), IRType.Structure(fields.ToArray()))
                Case Else
                    If token.StartsWith("i"c) AndAlso token.Length > 1 AndAlso token.Substring(1).All(Function(ch) Char.IsDigit(ch)) Then
                        Return IRType.Int(Integer.Parse(token.Substring(1), CultureInfo.InvariantCulture))
                    ElseIf token.StartsWith("%"c) Then
                        Return IRType.NamedStructure(token.Substring(1))
                    Else
                        Throw New FormatException($"Unknown IR type token: {token}")
                    End If
            End Select
        End Function

        Private Sub ReadStructFields(tokens As List(Of String), ByRef pos As Integer, fields As List(Of IRType),
                                     Optional fromOpenToken As Boolean = False)
            Dim closeToken As String = "}"

            If fromOpenToken Then
                Dim open As String = tokens(pos)
                pos += 1
                closeToken = If(open = "<{", "}>", "}")
            End If

            While pos < tokens.Count AndAlso tokens(pos) <> closeToken
                If tokens(pos) = "," Then
                    pos += 1
                    Continue While
                End If

                Call fields.Add(ReadType(tokens, pos))
            End While

            If pos < tokens.Count AndAlso tokens(pos) = closeToken Then
                pos += 1
            End If
        End Sub

        Private Sub ParseGlobal([module] As IRModule, tokens As List(Of String))
            Dim name As String = tokens(0).Substring(1)
            Dim pos As Integer = 2
            Dim linkage As IRLinkage = IRLinkage.None
            Dim unnamedAddr As Boolean = False

            While pos < tokens.Count
                Dim token As String = tokens(pos)

                If token = "unnamed_addr" Then
                    unnamedAddr = True
                    pos += 1
                ElseIf token = "global" OrElse token = "constant" Then
                    Exit While
                Else
                    Dim parsed As IRLinkage = ParseLinkage(token)

                    If parsed = IRLinkage.None AndAlso token <> "external" Then
                        Exit While
                    End If

                    If token = "external" Then
                        linkage = IRLinkage.External
                    Else
                        linkage = parsed
                    End If

                    pos += 1
                End If
            End While

            If pos >= tokens.Count Then
                Return
            End If

            Dim isConstant As Boolean = tokens(pos) = "constant"
            pos += 1

            Dim isExternal As Boolean = False

            If pos < tokens.Count AndAlso tokens(pos) = "external" Then
                isExternal = True
                pos += 1
            End If

            If pos >= tokens.Count Then
                Return
            End If

            Dim valueType As IRType

            Try
                valueType = ReadType(tokens, pos)
            Catch
                Return
            End Try

            Dim initializer As IRValue = Nothing

            If Not isExternal AndAlso pos < tokens.Count Then
                Dim literal As String = String.Join(" ", tokens.Skip(pos))
                initializer = IRConstant.Raw(valueType, literal)
            End If

            Call [module].AddGlobal(New IRGlobalVariable(name, valueType, initializer, isConstant, linkage, unnamedAddr))
        End Sub

        Private Function ParseLinkage(text As String) As IRLinkage
            Select Case text
                Case "external" : Return IRLinkage.External
                Case "internal" : Return IRLinkage.Internal
                Case "private" : Return IRLinkage.Private
                Case "protected" : Return IRLinkage.Protected
                Case "dso_local" : Return IRLinkage.Public
                Case "dllimport" : Return IRLinkage.DLLImport
                Case "dllexport" : Return IRLinkage.DLLExport
                Case "linkonce" : Return IRLinkage.LinkOnce
                Case "weak" : Return IRLinkage.Weak
                Case "appending" : Return IRLinkage.Appending
                Case Else : Return IRLinkage.None
            End Select
        End Function

        Private Function ParseSignature(tokens As List(Of String), isDeclaration As Boolean) As IRFunction
            Dim openParen As Integer = tokens.IndexOf("("c)
            Dim closeParen As Integer = tokens.LastIndexOf(")"c)

            If openParen < 0 OrElse closeParen <= openParen Then
                Throw New FormatException("Invalid LLVM function signature")
            End If

            Dim name As String = tokens(openParen - 1)
            Dim header As List(Of String) = tokens.GetRange(1, openParen - 2)
            Dim cc As IRCallingConvention = IRCallingConvention.C
            Dim linkage As IRLinkage = IRLinkage.None
            Dim pos As Integer = 0

            While pos < header.Count
                Dim word As String = header(pos)
                Dim parsedCC As IRCallingConvention = ParseCallingConvention(word)

                If parsedCC <> IRCallingConvention.C Then
                    cc = parsedCC
                    pos += 1
                Else
                    Dim parsedLinkage As IRLinkage = ParseLinkage(word)

                    If parsedLinkage <> IRLinkage.None Then
                        linkage = parsedLinkage
                        pos += 1
                    Else
                        Exit While
                    End If
                End If
            End While

            Dim returnType As IRType = ReadType(header, pos)
            Dim parameters As New List(Of IRParameter)()
            ParseParameters(tokens.GetRange(openParen + 1, closeParen - openParen - 1), parameters)

            Dim fn As New IRFunction(name.Substring(1), returnType, parameters, isDeclaration)
            fn.Linkage = linkage
            fn.CallingConvention = cc

            If closeParen + 1 < tokens.Count AndAlso tokens(closeParen + 1) <> "{" Then
                fn.Attributes = String.Join(" ", tokens.Skip(closeParen + 1))
            End If

            Return fn
        End Function

        Private Function ParseCallingConvention(text As String) As IRCallingConvention
            Select Case text
                Case "ccc" : Return IRCallingConvention.C
                Case "fastcc" : Return IRCallingConvention.Fast
                Case "coldcc" : Return IRCallingConvention.Cold
                Case "x86_stdcallcc" : Return IRCallingConvention.X86StdCall
                Case "x86_fastcallcc" : Return IRCallingConvention.X86FastCall
                Case "x86_thiscallcc" : Return IRCallingConvention.X86ThisCall
                Case "win64cc" : Return IRCallingConvention.Win64
                Case Else : Return IRCallingConvention.C
            End Select
        End Function

        Private Sub ParseParameters(paramTokens As List(Of String), parameters As List(Of IRParameter))
            Dim segments As New List(Of List(Of String))()
            Dim current As New List(Of String)()
            Dim depth As Integer = 0

            For Each token As String In paramTokens
                If token = "," AndAlso depth = 0 Then
                    Call segments.Add(current)
                    current = New List(Of String)()
                Else
                    If token = "(" OrElse token = "[" OrElse token = "{" OrElse token = "<" OrElse token = "<{" Then
                        depth += 1
                    ElseIf token = ")" OrElse token = "]" OrElse token = "}" OrElse token = ">" OrElse token = "}>" Then
                        depth -= 1
                    End If

                    Call current.Add(token)
                End If
            Next

            If current.Count > 0 Then
                Call segments.Add(current)
            End If

            For Each segment As List(Of String) In segments
                If segment.Count = 0 Then
                    Continue For
                End If

                Dim pos As Integer = 0
                Dim type As IRType = ReadType(segment, pos)
                Dim name As String = "arg" & parameters.Count.ToString(CultureInfo.InvariantCulture)

                If pos < segment.Count AndAlso segment(pos).StartsWith("%"c) Then
                    name = segment(pos).Substring(1)
                    pos += 1
                End If

                Dim attrs As String = If(pos < segment.Count, String.Join(" ", segment.Skip(pos)), Nothing)
                Call parameters.Add(New IRParameter(name, type, attrs))
            Next
        End Sub

        Private Sub ParseFunctionLine(fn As IRFunction, line As String)
            If line.Length = 0 Then
                Return
            End If

            If line.StartsWith(";"c) Then
                If fn.BasicBlocks.Count > 0 Then
                    Call fn.BasicBlocks.Last().Add(New IRRawInstruction(line))
                End If

                Return
            End If

            If line.EndsWith(":"c) Then
                Call fn.AddBlock(line.TrimEnd(":"c))
                Return
            End If

            If fn.BasicBlocks.Count = 0 Then
                Call fn.AddBlock("entry")
            End If

            Dim block As IRBasicBlock = fn.BasicBlocks.Last()
            Dim body As String = line
            Dim result As IRRegister = Nothing
            Dim assign As Integer = body.IndexOf(" = ", StringComparison.Ordinal)

            If assign > 0 AndAlso body.StartsWith("%"c) Then
                Dim resultName As String = body.Substring(1, assign - 1)
                result = New IRRegister(resultName, IRType.I32)
                body = body.Substring(assign + 3).TrimStart()
            End If

            Dim instruction As IRInstruction = ParseInstruction(body)

            If TypeOf instruction Is IRRawInstruction AndAlso result IsNot Nothing Then
                instruction = New IRRawInstruction(line)
            Else
                instruction.Result = result
            End If

            Call block.Add(instruction)
        End Sub

        Private Function ParseInstruction(body As String) As IRInstruction
            Dim tokens As List(Of String) = Tokenize(body)

            If tokens.Count = 0 Then
                Return New IRRawInstruction(body)
            End If

            Dim pos As Integer = 0
            Dim isTail As Boolean = False

            If tokens(pos) = "tail" Then
                isTail = True
                pos += 1
            End If

            If pos >= tokens.Count Then
                Return New IRRawInstruction(body)
            End If

            Dim opcode As String = tokens(pos)
            pos += 1

            Try
                Select Case opcode
                    Case "alloca"
                        Dim valueType As IRType = ReadType(tokens, pos)
                        Dim align As Integer = ReadAlign(tokens, pos)
                        Return New IRAllocaInstruction(valueType, align)

                    Case "load"
                        Dim valueType As IRType = ReadType(tokens, pos)
                        SkipToken(tokens, pos, ",")
                        SkipToken(tokens, pos, "ptr")
                        Dim ptr As IRValue = ReadValue(tokens, pos)
                        Dim align As Integer = ReadAlign(tokens, pos)
                        Return New IRLoadInstruction(valueType, ptr, align)

                    Case "store"
                        Dim valueType As IRType = ReadType(tokens, pos)
                        Dim value As IRValue = ReadValue(tokens, pos)
                        SkipToken(tokens, pos, ",")
                        SkipToken(tokens, pos, "ptr")
                        Dim ptr As IRValue = ReadValue(tokens, pos)
                        Dim align As Integer = ReadAlign(tokens, pos)
                        Return New IRStoreInstruction(valueType, value, ptr, align)

                    Case "add", "sub", "mul", "udiv", "sdiv", "urem", "srem", "shl", "lshr", "ashr",
                         "and", "or", "xor", "fadd", "fsub", "fmul", "fdiv", "frem"
                        Dim binOp As IRBinaryOp = CType([Enum].Parse(GetType(IRBinaryOp), opcode, True), IRBinaryOp)
                        Dim opType As IRType = ReadType(tokens, pos)
                        Dim lhs As IRValue = ReadValue(tokens, pos)
                        SkipToken(tokens, pos, ",")
                        Dim rhs As IRValue = ReadValue(tokens, pos)
                        Return New IRBinaryInstruction(binOp, lhs, rhs, opType)

                    Case "icmp", "fcmp"
                        Dim predicate As String = tokens(pos).ToUpperInvariant()
                        pos += 1
                        Dim cmpOp As IRCompareOp = CType([Enum].Parse(GetType(IRCompareOp), predicate, True), IRCompareOp)
                        Dim opType As IRType = ReadType(tokens, pos)
                        Dim lhs As IRValue = ReadValue(tokens, pos)
                        SkipToken(tokens, pos, ",")
                        Dim rhs As IRValue = ReadValue(tokens, pos)
                        Return New IRCompareInstruction(cmpOp, lhs, rhs, opType)

                    Case "trunc", "zext", "sext", "fptrunc", "fpext", "fptoui", "fptosi",
                         "uitofp", "sitofp", "ptrtoint", "inttoptr", "bitcast", "addrspacecast"
                        Dim castOp As IRCastOp = CType([Enum].Parse(GetType(IRCastOp), opcode, True), IRCastOp)
                        Dim sourceType As IRType = ReadType(tokens, pos)
                        Dim value As IRValue = ReadTypedValue(tokens, pos, sourceType)
                        SkipToken(tokens, pos, "to")
                        Dim targetType As IRType = ReadType(tokens, pos)
                        Return New IRCastInstruction(castOp, value, targetType)

                    Case "call"
                        Dim retType As IRType = ReadType(tokens, pos)
                        Dim callee As IRValue = IRValue.Parse(tokens(pos))
                        pos += 1
                        SkipToken(tokens, pos, "(")
                        Dim args As New List(Of IRValue)()

                        While pos < tokens.Count AndAlso tokens(pos) <> ")"
                            If tokens(pos) = "," Then
                                pos += 1
                                Continue While
                            End If

                            Call ReadType(tokens, pos)
                            Call args.Add(ReadValue(tokens, pos))
                        End While

                        SkipToken(tokens, pos, ")")
                        Dim attrs As String = If(pos < tokens.Count, String.Join(" ", tokens.Skip(pos)), Nothing)
                        Return New IRCallInstruction(retType, callee, args, isTail, attrs)

                    Case "getelementptr"
                        Dim inBounds As Boolean = False

                        If pos < tokens.Count AndAlso tokens(pos) = "inbounds" Then
                            inBounds = True
                            pos += 1
                        End If

                        Dim srcType As IRType = ReadType(tokens, pos)
                        SkipToken(tokens, pos, ",")
                        SkipToken(tokens, pos, "ptr")
                        Dim basePtr As IRValue = ReadValue(tokens, pos)
                        Dim indices As New List(Of IRValue)()

                        While pos < tokens.Count
                            If tokens(pos) = "," Then
                                pos += 1
                                Continue While
                            End If

                            Call ReadType(tokens, pos)
                            Call indices.Add(ReadValue(tokens, pos))
                        End While

                        Return New IRGetElementPtrInstruction(srcType, basePtr, indices, inBounds)

                    Case "br"
                        If pos < tokens.Count AndAlso tokens(pos) = "label" Then
                            pos += 1
                            Return New IRBranchInstruction(ReadLabelName(tokens, pos))
                        End If

                        Dim condType As IRType = ReadType(tokens, pos)
                        Dim cond As IRValue = ReadTypedValue(tokens, pos, condType)
                        SkipToken(tokens, pos, ",")
                        SkipToken(tokens, pos, "label")
                        Dim trueLabel As String = ReadLabelName(tokens, pos)
                        SkipToken(tokens, pos, ",")
                        SkipToken(tokens, pos, "label")
                        Dim falseLabel As String = ReadLabelName(tokens, pos)
                        Return New IRConditionalBranchInstruction(cond, trueLabel, falseLabel)

                    Case "switch"
                        Dim valType As IRType = ReadType(tokens, pos)
                        Dim value As IRValue = ReadTypedValue(tokens, pos, valType)
                        SkipToken(tokens, pos, ",")
                        SkipToken(tokens, pos, "label")
                        Dim defaultLabel As String = ReadLabelName(tokens, pos)
                        SkipToken(tokens, pos, "[")
                        Dim cases As New List(Of (IRValue, String))()

                        While pos < tokens.Count AndAlso tokens(pos) <> "]"
                            If tokens(pos) = "," Then
                                pos += 1
                                Continue While
                            End If

                            Dim caseType As IRType = ReadType(tokens, pos)
                            Dim caseVal As IRValue = ReadTypedValue(tokens, pos, caseType)
                            SkipToken(tokens, pos, ",")
                            SkipToken(tokens, pos, "label")
                            Call cases.Add((caseVal, ReadLabelName(tokens, pos)))
                        End While

                        SkipToken(tokens, pos, "]")
                        Return New IRSwitchInstruction(value, defaultLabel, cases)

                    Case "phi"
                        Dim phiType As IRType = ReadType(tokens, pos)
                        Dim incoming As New List(Of (IRValue, String))()

                        While pos < tokens.Count
                            If tokens(pos) = "," Then
                                pos += 1
                                Continue While
                            End If

                            SkipToken(tokens, pos, "[")
                            Dim val As IRValue = ReadTypedValue(tokens, pos, phiType)
                            SkipToken(tokens, pos, ",")
                            Dim lbl As String = ReadLabelName(tokens, pos)
                            SkipToken(tokens, pos, "]")
                            Call incoming.Add((val, lbl))
                        End While

                        Return New IRPHIInstruction(phiType, incoming)

                    Case "ret"
                        If pos < tokens.Count AndAlso tokens(pos) = "void" Then
                            Return New IRReturnInstruction()
                        End If

                        Dim retType As IRType = ReadType(tokens, pos)
                        Dim retVal As IRValue = ReadTypedValue(tokens, pos, retType)
                        Return New IRReturnInstruction(retVal)

                    Case "neg", "fneg", "not"
                        Dim operandType As IRType = ReadType(tokens, pos)
                        Dim operand As IRValue = ReadTypedValue(tokens, pos, operandType)
                        Return New IRUnaryInstruction(opcode, operand)

                    Case Else
                        Return New IRRawInstruction(body)
                End Select
            Catch
                Return New IRRawInstruction(body)
            End Try
        End Function

        Private Function ReadValue(tokens As List(Of String), ByRef pos As Integer) As IRValue
            Dim token As String = tokens(pos)
            pos += 1
            Return IRValue.Parse(token)
        End Function

        Private Function ReadTypedValue(tokens As List(Of String), ByRef pos As Integer, type As IRType) As IRValue
            Dim token As String = tokens(pos)
            pos += 1

            If token.StartsWith("%"c) Then
                Return New IRRegister(token.Substring(1), type)
            ElseIf token.StartsWith("@"c) Then
                Return New IRGlobalRef(token.Substring(1), type)
            Else
                Return New IRConstant(type, token)
            End If
        End Function

        Private Function ReadLabelName(tokens As List(Of String), ByRef pos As Integer) As String
            Dim token As String = tokens(pos)
            pos += 1
            Return If(token.StartsWith("%"c), token.Substring(1), token)
        End Function

        Private Sub SkipToken(tokens As List(Of String), ByRef pos As Integer, expected As String)
            If pos < tokens.Count AndAlso tokens(pos) = expected Then
                pos += 1
            End If
        End Sub

        Private Function ReadAlign(tokens As List(Of String), ByRef pos As Integer) As Integer
            If pos + 1 < tokens.Count AndAlso tokens(pos) = "align" Then
                Dim value As Integer = Integer.Parse(tokens(pos + 1), CultureInfo.InvariantCulture)
                pos += 2
                Return value
            End If

            Return 0
        End Function
    End Module
End Namespace
