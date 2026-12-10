Option Strict On

Imports System.Collections.Generic
Imports System.Text

Namespace Language

    ''' <summary>
    ''' Recursive-descent Lua 5.4 parser: token stream → <see cref="AST.Chunk"/>.
    ''' Operator precedence (low → high): or, and, comparisons, |, ~, &amp;, &lt;&lt;/&gt;&gt;,
    ''' .. (right associative), +/-, *///%, unary, ^ (right associative), postfix.
    ''' </summary>
    Public NotInheritable Class Parser

        Private ReadOnly _tokens As List(Of Token)
        Private _pos As Integer

        Public Sub New(tokens As List(Of Token))
            _tokens = If(tokens, New List(Of Token)())
            If _tokens.Count = 0 Then
                _tokens.Add(New Token(TokenType.Eof, "", New SourcePosition(1, 1)))
            End If
            _pos = 0
        End Sub

        ''' <summary>Lexes and parses a whole source string in one step.</summary>
        Public Shared Function Parse(source As String, Optional sourceName As String = "[string]") As AST.Chunk
            Dim lexer As New Lexer(source, sourceName)
            Dim parser As New Parser(lexer.Tokenize())
            Return parser.ParseChunk()
        End Function

        ' ---------------- token helpers ----------------

        Private ReadOnly Property Cur As Token
            Get
                Return _tokens(_pos)
            End Get
        End Property

        Private ReadOnly Property Peek As Token
            Get
                If _pos + 1 < _tokens.Count Then Return _tokens(_pos + 1)
                Return _tokens(_tokens.Count - 1)
            End Get
        End Property

        Private Sub Advance()
            If _pos < _tokens.Count - 1 Then _pos += 1
        End Sub

        Private Function At(type As TokenType) As Boolean
            Return Cur.Type = type
        End Function

        Private Function Eat(type As TokenType) As Boolean
            If Cur.Type <> type Then Return False
            Advance()
            Return True
        End Function

        Private Function Expect(type As TokenType) As Token
            If Cur.Type <> type Then
                Throw New ParseException("expected " & type.ToString() & " but found '" & Cur.Text & "'", Cur.Position)
            End If

            Dim token As Token = Cur
            Advance()
            Return token
        End Function

        Private Function ExpectIdentifier() As Token
            If Cur.Type <> TokenType.Identifier Then
                Throw New ParseException("expected identifier but found '" & Cur.Text & "'", Cur.Position)
            End If

            Dim token As Token = Cur
            Advance()
            Return token
        End Function

        Private Shared Function IsBlockEnd(type As TokenType) As Boolean
            Return type = TokenType.Eof OrElse type = TokenType.End OrElse
                   type = TokenType.Else OrElse type = TokenType.Elseif OrElse
                   type = TokenType.Until
        End Function

        Private Shared Function IsExpressionEnd(type As TokenType) As Boolean
            Return type = TokenType.Eof OrElse type = TokenType.Semicolon OrElse
                   type = TokenType.End OrElse type = TokenType.Else OrElse
                   type = TokenType.Elseif OrElse type = TokenType.Until
        End Function

        ' ---------------- chunks and blocks ----------------

        Public Function ParseChunk() As AST.Chunk
            _pos = 0

            Dim body As List(Of AST.Statement) = ParseBlock(True)
            If Not At(TokenType.Eof) Then
                Throw New ParseException("unexpected token '" & Cur.Text & "'", Cur.Position)
            End If

            Dim position As SourcePosition = If(body.Count > 0, body(0).Position, Cur.Position)
            Return New AST.Chunk(body, True, position)
        End Function

        ''' <summary>Parses statements until a block terminator (or EOF) is reached.</summary>
        Private Function ParseBlock(allowImport As Boolean) As List(Of AST.Statement)
            Dim statements As New List(Of AST.Statement)()

            While Not IsBlockEnd(Cur.Type)
                If Eat(TokenType.Semicolon) Then Continue While

                statements.Add(ParseStatement(allowImport))
                Eat(TokenType.Semicolon)
            End While

            Return statements
        End Function

        Private Function ParseBlockNode() As AST.Block
            Dim position As SourcePosition = Cur.Position
            Return New AST.Block(ParseBlock(False), position)
        End Function

        ' ---------------- statements ----------------

        Private Function ParseStatement(allowImport As Boolean) As AST.Statement
            Dim start As Token = Cur

            Select Case start.Type
                Case TokenType.If
                    Return ParseIfStatement()

                Case TokenType.While
                    Advance()
                    Dim whileCondition As AST.Expression = ParseExpression()
                    Expect(TokenType.Do)
                    Dim whileBody As AST.Block = ParseBlockNode()
                    Expect(TokenType.End)
                    Return New AST.WhileStatement(whileCondition, whileBody, start.Position)

                Case TokenType.Do
                    Advance()
                    Dim doBody As AST.Block = ParseBlockNode()
                    Expect(TokenType.End)
                    Return New AST.DoStatement(doBody, start.Position)

                Case TokenType.Repeat
                    Advance()
                    Dim repeatBody As AST.Block = ParseBlockNode()
                    Expect(TokenType.Until)
                    Dim repeatCondition As AST.Expression = ParseExpression()
                    Return New AST.RepeatStatement(repeatBody, repeatCondition, start.Position)

                Case TokenType.For
                    Return ParseForStatement()

                Case TokenType.Function
                    Return ParseFunctionStatement()

                Case TokenType.Local
                    Return ParseLocalStatement()

                Case TokenType.Return
                    Advance()
                    Dim returnValues As New List(Of AST.Expression)()
                    If Not IsExpressionEnd(Cur.Type) Then returnValues = ParseExpressionList()
                    Return New AST.ReturnStatement(returnValues, start.Position)

                Case TokenType.Break
                    Advance()
                    Return New AST.BreakStatement(start.Position)

                Case TokenType.Goto
                    Advance()
                    Dim gotoLabel As Token = ExpectIdentifier()
                    Return New AST.GotoStatement(gotoLabel.Text, start.Position)

                Case TokenType.DoubleColon
                    Advance()
                    Dim labelName As Token = ExpectIdentifier()
                    Expect(TokenType.DoubleColon)
                    Return New AST.LabelStatement(labelName.Text, start.Position)

                Case TokenType.Import
                    If Not allowImport Then
                        Throw New ParseException("import is only allowed at chunk top level", start.Position)
                    End If
                    Return ParseImportStatement()

                Case TokenType.Identifier, TokenType.LeftParen
                    Return ParseAssignmentOrCall()

                Case Else
                    Throw New ParseException("unexpected token '" & start.Text & "'", start.Position)
            End Select
        End Function

        Private Function ParseAssignmentOrCall() As AST.Statement
            Dim first As AST.Expression = ParsePrefixExpression()

            If At(TokenType.Comma) OrElse At(TokenType.Equal) Then
                Dim targets As New List(Of AST.Expression) From {first}
                While Eat(TokenType.Comma)
                    targets.Add(ParsePrefixExpression())
                End While
                Expect(TokenType.Equal)
                Dim values As List(Of AST.Expression) = ParseExpressionList()
                Return New AST.AssignmentStatement(targets, values, first.Position)
            End If

            Dim callExpr As AST.CallExpression = TryCast(first, AST.CallExpression)
            If callExpr IsNot Nothing Then Return New AST.CallStatement(callExpr, first.Position)

            Throw New ParseException("expected assignment or function call", Cur.Position)
        End Function

        Private Function ParseIfStatement() As AST.Statement
            Dim start As Token = Cur
            Advance()

            Dim clauses As New List(Of AST.IfClause)()
            Dim condition As AST.Expression = ParseExpression()
            Expect(TokenType.Then)
            clauses.Add(New AST.IfClause(condition, ParseBlockNode()))

            While Eat(TokenType.Elseif)
                condition = ParseExpression()
                Expect(TokenType.Then)
                clauses.Add(New AST.IfClause(condition, ParseBlockNode()))
            End While

            Dim elseBody As AST.Block = Nothing
            If Eat(TokenType.Else) Then elseBody = ParseBlockNode()

            Expect(TokenType.End)
            Return New AST.IfStatement(clauses, elseBody, start.Position)
        End Function

        Private Function ParseForStatement() As AST.Statement
            Dim start As Token = Cur
            Advance()

            Dim name As Token = ExpectIdentifier()

            If Eat(TokenType.Equal) Then
                Dim beginValue As AST.Expression = ParseExpression()
                Expect(TokenType.Comma)
                Dim finishValue As AST.Expression = ParseExpression()

                Dim stepValue As AST.Expression = New AST.IntegerLiteral(1, finishValue.Position)
                If Eat(TokenType.Comma) Then stepValue = ParseExpression()

                Expect(TokenType.Do)
                Dim body As AST.Block = ParseBlockNode()
                Expect(TokenType.End)
                Return New AST.NumericForStatement(name.Text, beginValue, finishValue, stepValue, body, start.Position)
            End If

            Dim names As New List(Of String) From {name.Text}
            While Eat(TokenType.Comma)
                names.Add(ExpectIdentifier().Text)
            End While
            Expect(TokenType.In)

            Dim iterators As List(Of AST.Expression) = ParseExpressionList()
            Expect(TokenType.Do)
            Dim genericBody As AST.Block = ParseBlockNode()
            Expect(TokenType.End)
            Return New AST.GenericForStatement(names, iterators, genericBody, start.Position)
        End Function

        Private Function ParseFunctionStatement() As AST.Statement
            Dim start As Token = Cur
            Advance()

            Dim name As AST.Expression = New AST.Identifier(ExpectIdentifier().Text, start.Position)
            While Eat(TokenType.Dot)
                Dim member As Token = ExpectIdentifier()
                name = New AST.MemberExpression(name, member.Text, ".", member.Position)
            End While
            If Eat(TokenType.Colon) Then
                Dim member As Token = ExpectIdentifier()
                name = New AST.MemberExpression(name, member.Text, ":", member.Position)
            End If

            Dim parameters As List(Of String) = Nothing
            Dim isVararg As Boolean = False
            Dim body As AST.Block = ParseFunctionBody(parameters, isVararg)
            Return New AST.FunctionStatement(name, parameters, isVararg, body, start.Position)
        End Function

        Private Function ParseLocalStatement() As AST.Statement
            Dim start As Token = Cur
            Advance()

            If Eat(TokenType.Function) Then
                Dim name As Token = ExpectIdentifier()
                Dim parameters As List(Of String) = Nothing
                Dim isVararg As Boolean = False
                Dim body As AST.Block = ParseFunctionBody(parameters, isVararg)
                Return New AST.LocalFunctionStatement(name.Text, parameters, isVararg, body, start.Position)
            End If

            Dim names As New List(Of String)()
            Dim attributes As New List(Of String)()

            While True
                names.Add(ExpectIdentifier().Text)

                Dim attribute As String = ""
                If Eat(TokenType.Less) Then
                    Dim name As Token = ExpectIdentifier()
                    If name.Text <> "const" AndAlso name.Text <> "close" Then
                        Throw New ParseException("invalid local attribute '<" & name.Text & ">'", name.Position)
                    End If
                    Expect(TokenType.Greater)
                    attribute = name.Text
                End If
                attributes.Add(attribute)

                If Not Eat(TokenType.Comma) Then Exit While
            End While

            Dim values As New List(Of AST.Expression)()
            If Eat(TokenType.Equal) Then values = ParseExpressionList()

            Return New AST.LocalStatement(names, values, attributes, start.Position)
        End Function

        Private Function ParseImportStatement() As AST.Statement
            Dim start As Token = Cur
            Advance()

            Dim name As New StringBuilder()
            name.Append(ExpectIdentifier().Text)
            While Eat(TokenType.Dot)
                name.Append("."c)
                name.Append(ExpectIdentifier().Text)
            End While

            Dim importName As String = name.ToString()
            Dim [alias] As String = Nothing
            If Eat(TokenType.As) Then [alias] = ExpectIdentifier().Text

            Expect(TokenType.From)
            If Not At(TokenType.StringLiteral) Then
                Throw New ParseException("expected assembly specifier string after 'from'", Cur.Position)
            End If
            Dim specifierToken As Token = Cur
            Advance()

            Dim specifier As String
            If specifierToken.StringValue IsNot Nothing Then
                specifier = Encoding.UTF8.GetString(specifierToken.StringValue)
            Else
                specifier = specifierToken.Text.Trim(""""c, "'"c)
            End If

            If String.IsNullOrEmpty([alias]) Then
                Dim dot As Integer = importName.LastIndexOf("."c)
                [alias] = If(dot >= 0, importName.Substring(dot + 1), importName)
            End If

            Return New AST.ImportStatement(importName, [alias], specifier, start.Position)
        End Function

        ' ---------------- expressions ----------------

        Private Function ParseExpression() As AST.Expression
            Return ParseOr()
        End Function

        Private Function ParseExpressionList() As List(Of AST.Expression)
            Dim values As New List(Of AST.Expression) From {ParseExpression()}
            While Eat(TokenType.Comma)
                values.Add(ParseExpression())
            End While
            Return values
        End Function

        Private Function ParseOr() As AST.Expression
            Dim left As AST.Expression = ParseAnd()
            While At(TokenType.Or)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseAnd(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseAnd() As AST.Expression
            Dim left As AST.Expression = ParseComparison()
            While At(TokenType.And)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseComparison(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseComparison() As AST.Expression
            Dim left As AST.Expression = ParseBitOr()
            While At(TokenType.Less) OrElse At(TokenType.Greater) OrElse At(TokenType.LessEqual) OrElse
                  At(TokenType.GreaterEqual) OrElse At(TokenType.TildeEqual) OrElse At(TokenType.EqualEqual)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseBitOr(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseBitOr() As AST.Expression
            Dim left As AST.Expression = ParseBitXor()
            While At(TokenType.Pipe)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseBitXor(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseBitXor() As AST.Expression
            Dim left As AST.Expression = ParseBitAnd()
            While At(TokenType.Tilde)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseBitAnd(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseBitAnd() As AST.Expression
            Dim left As AST.Expression = ParseShift()
            While At(TokenType.Ampersand)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseShift(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseShift() As AST.Expression
            Dim left As AST.Expression = ParseConcat()
            While At(TokenType.ShiftLeft) OrElse At(TokenType.ShiftRight)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseConcat(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseConcat() As AST.Expression
            Dim left As AST.Expression = ParseAdditive()
            If At(TokenType.Concat) Then
                Dim op As Token = Cur
                Advance()
                Return New AST.BinaryExpression(op.Text, left, ParseConcat(), op.Position)
            End If
            Return left
        End Function

        Private Function ParseAdditive() As AST.Expression
            Dim left As AST.Expression = ParseMultiplicative()
            While At(TokenType.Plus) OrElse At(TokenType.Minus)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseMultiplicative(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseMultiplicative() As AST.Expression
            Dim left As AST.Expression = ParseUnary()
            While At(TokenType.Star) OrElse At(TokenType.Slash) OrElse
                  At(TokenType.DoubleSlash) OrElse At(TokenType.Percent)
                Dim op As Token = Cur
                Advance()
                left = New AST.BinaryExpression(op.Text, left, ParseUnary(), op.Position)
            End While
            Return left
        End Function

        Private Function ParseUnary() As AST.Expression
            If At(TokenType.Not) OrElse At(TokenType.Minus) OrElse At(TokenType.Hash) OrElse At(TokenType.Tilde) Then
                Dim op As Token = Cur
                Advance()
                Return New AST.UnaryExpression(op.Text, ParseUnary(), op.Position)
            End If
            Return ParsePower()
        End Function

        Private Function ParsePower() As AST.Expression
            Dim left As AST.Expression = ParsePostfix(ParsePrimary())
            If At(TokenType.Caret) Then
                Dim op As Token = Cur
                Advance()
                Return New AST.BinaryExpression(op.Text, left, ParseUnary(), op.Position)
            End If
            Return left
        End Function

        Private Function ParsePrimary() As AST.Expression
            Dim token As Token = Cur

            Select Case token.Type
                Case TokenType.IntegerLiteral
                    Advance()
                    Return New AST.IntegerLiteral(token.IntegerValue, token.Position)

                Case TokenType.FloatLiteral
                    Advance()
                    Return New AST.FloatLiteral(token.NumberValue, token.Position)

                Case TokenType.StringLiteral
                    Advance()
                    Dim stringBytes As Byte() = If(token.StringValue, New Byte() {})
                    Return New AST.StringLiteral(stringBytes, token.Position)

                Case TokenType.Nil
                    Advance()
                    Return New AST.NilLiteral(token.Position)

                Case TokenType.True
                    Advance()
                    Return New AST.BooleanLiteral(True, token.Position)

                Case TokenType.False
                    Advance()
                    Return New AST.BooleanLiteral(False, token.Position)

                Case TokenType.Vararg, TokenType.Dots
                    Advance()
                    Return New AST.VarargExpression(token.Position)

                Case TokenType.Identifier
                    Advance()
                    Return New AST.Identifier(token.Text, token.Position)

                Case TokenType.LeftParen
                    Advance()
                    Dim parenValue As AST.Expression = ParseExpression()
                    Expect(TokenType.RightParen)
                    Return New AST.ParenthesizedExpression(parenValue, token.Position)

                Case TokenType.LeftBrace
                    Return ParseTableConstructor()

                Case TokenType.Function
                    Advance()
                    Dim parameters As List(Of String) = Nothing
                    Dim isVararg As Boolean = False
                    Dim body As AST.Block = ParseFunctionBody(parameters, isVararg)
                    Return New AST.FunctionExpression(parameters, isVararg, body, token.Position)

                Case Else
                    Throw New ParseException("unexpected token '" & token.Text & "' in expression", token.Position)
            End Select
        End Function

        ''' <summary>Parses a prefix expression: a name or a parenthesised expression.</summary>
        Private Function ParsePrefixExpression() As AST.Expression
            Dim token As Token = Cur
            Dim expression As AST.Expression

            If token.Type = TokenType.Identifier Then
                Advance()
                expression = New AST.Identifier(token.Text, token.Position)
            ElseIf token.Type = TokenType.LeftParen Then
                Advance()
                Dim value As AST.Expression = ParseExpression()
                Expect(TokenType.RightParen)
                expression = New AST.ParenthesizedExpression(value, token.Position)
            Else
                Throw New ParseException("expected identifier or '(' but found '" & token.Text & "'", token.Position)
            End If

            Return ParsePostfix(expression)
        End Function

        Private Function ParsePostfix(expression As AST.Expression) As AST.Expression
            Dim result As AST.Expression = expression

            While True
                Select Case Cur.Type
                    Case TokenType.Dot
                        Advance()
                        Dim member As Token = ExpectIdentifier()
                        result = New AST.MemberExpression(result, member.Text, ".", member.Position)

                    Case TokenType.LeftBracket
                        Advance()
                        Dim key As AST.Expression = ParseExpression()
                        Expect(TokenType.RightBracket)
                        result = New AST.IndexExpression(result, key, key.Position)

                    Case TokenType.Colon
                        Advance()
                        Dim member As Token = ExpectIdentifier()
                        Dim methodArgs As List(Of AST.Expression) = ParseCallArguments()
                        result = New AST.CallExpression(result, methodArgs, member.Text, member.Position)

                    Case TokenType.LeftParen, TokenType.StringLiteral, TokenType.LeftBrace
                        Dim args As List(Of AST.Expression) = ParseCallArguments()
                        result = New AST.CallExpression(result, args, Nothing, result.Position)

                    Case Else
                        Exit While
                End Select
            End While

            Return result
        End Function

        Private Function ParseCallArguments() As List(Of AST.Expression)
            If At(TokenType.LeftParen) Then
                Advance()
                Dim args As New List(Of AST.Expression)()
                If Not At(TokenType.RightParen) Then args = ParseExpressionList()
                Expect(TokenType.RightParen)
                Return args
            End If

            If At(TokenType.StringLiteral) OrElse At(TokenType.LeftBrace) Then
                Return New List(Of AST.Expression) From {ParsePrimary()}
            End If

            Throw New ParseException("expected function call arguments", Cur.Position)
        End Function

        Private Function ParseTableConstructor() As AST.Expression
            Dim start As Token = Cur
            Advance()

            Dim fields As New List(Of AST.TableField)()
            While Not At(TokenType.RightBrace)
                If At(TokenType.Eof) Then
                    Throw New ParseException("unfinished table constructor", start.Position)
                End If

                fields.Add(ParseTableField())

                If At(TokenType.Comma) OrElse At(TokenType.Semicolon) Then
                    Advance()
                ElseIf Not At(TokenType.RightBrace) Then
                    Throw New ParseException("expected ',' or ';' in table constructor", Cur.Position)
                End If
            End While

            Expect(TokenType.RightBrace)
            Return New AST.TableConstructor(fields, start.Position)
        End Function

        Private Function ParseTableField() As AST.TableField
            If At(TokenType.LeftBracket) Then
                Advance()
                Dim key As AST.Expression = ParseExpression()
                Expect(TokenType.RightBracket)
                Expect(TokenType.Equal)
                Return New AST.TableField(AST.TableFieldKind.Keyed, ParseExpression(), key)
            End If

            If At(TokenType.Identifier) AndAlso Peek.Type = TokenType.Equal Then
                Dim name As String = Cur.Text
                Advance()
                Advance()
                Dim value As AST.Expression = ParseExpression()
                Dim key As New AST.StringLiteral(Encoding.UTF8.GetBytes(name), value.Position)
                Return New AST.TableField(AST.TableFieldKind.Record, value, key)
            End If

            Dim positional As AST.Expression = ParseExpression()
            Return New AST.TableField(AST.TableFieldKind.Positional, positional)
        End Function

        Private Function ParseFunctionBody(ByRef parameters As List(Of String), ByRef isVararg As Boolean) As AST.Block
            Expect(TokenType.LeftParen)

            parameters = New List(Of String)()
            isVararg = False

            If At(TokenType.Vararg) OrElse At(TokenType.Dots) Then
                isVararg = True
                Advance()
            ElseIf At(TokenType.Identifier) Then
                parameters.Add(ExpectIdentifier().Text)
                While Eat(TokenType.Comma)
                    If At(TokenType.Vararg) OrElse At(TokenType.Dots) Then
                        isVararg = True
                        Advance()
                        Exit While
                    End If
                    parameters.Add(ExpectIdentifier().Text)
                End While
            End If

            Expect(TokenType.RightParen)

            Dim body As AST.Block = ParseBlockNode()
            Expect(TokenType.End)
            Return body
        End Function

    End Class

End Namespace
