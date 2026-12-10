Option Strict On
Imports System.Globalization
Imports System.Numerics
Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.AST
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Language
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Runtime.Interop

Namespace Runtime

    ''' <summary>Direct AST evaluator used by both chunks and Lua closures.</summary>
    Public NotInheritable Class Evaluator
        Private Shared ReadOnly FrameScopes As New ConditionalWeakTable(Of LuaCallFrame, EvalScope)()
        Private Shared ReadOnly LocalAttributes As New ConditionalWeakTable(Of LuaUpvalue, LocalInfo)()

        Private Sub New()
        End Sub

        Public NotInheritable Class LocalInfo
            Public Property IsConst As Boolean
            Public Property IsClose As Boolean
            Public Property Name As String
        End Class

        Public NotInheritable Class EvalScope
            Public ReadOnly Property Parent As EvalScope
            Public ReadOnly Property Cells As Dictionary(Of String, LuaUpvalue)
            Public ReadOnly Property Names As List(Of String)
            Public ReadOnly Property CloseCells As List(Of LuaUpvalue)
            Public Property EnvironmentCell As LuaUpvalue

            Public Sub New(Optional parent As EvalScope = Nothing, Optional environmentCell As LuaUpvalue = Nothing)
                Me.Parent = parent
                Me.Cells = New Dictionary(Of String, LuaUpvalue)()
                Me.Names = New List(Of String)()
                Me.CloseCells = New List(Of LuaUpvalue)()
                Me.EnvironmentCell = If(environmentCell, If(parent IsNot Nothing, parent.EnvironmentCell, Nothing))
            End Sub

            Public Function FindCell(name As String) As LuaUpvalue
                Dim scope As EvalScope = Me
                While scope IsNot Nothing
                    Dim cell As LuaUpvalue = Nothing
                    If scope.Cells.TryGetValue(name, cell) Then Return cell
                    scope = scope.Parent
                End While
                Return Nothing
            End Function

            Public Function DeclareLocal(name As String, value As LuaValue,
                                    Optional isConst As Boolean = False,
                                    Optional isClose As Boolean = False) As LuaUpvalue
                Dim cell As New LuaUpvalue(value)
                LocalAttributes.Remove(cell)
                LocalAttributes.Add(cell, New LocalInfo With {
                    .IsConst = isConst,
                    .IsClose = isClose,
                    .Name = name
                })
                If Not Cells.ContainsKey(name) Then Names.Add(name)
                Cells(name) = cell
                If isClose Then CloseCells.Add(cell)
                Return cell
            End Function
        End Class

        Public NotInheritable Class EvalSignal
            Public Property Kind As String
            Public Property Label As String
            Public Property Values As LuaValue()

            Public Shared Function BreakSignal() As EvalSignal
                Return New EvalSignal With {.Kind = "break"}
            End Function

            Public Shared Function GotoSignal(labelName As String) As EvalSignal
                Return New EvalSignal With {.Kind = "goto", .Label = labelName}
            End Function

            Public Shared Function ReturnSignal(values As LuaValue()) As EvalSignal
                Return New EvalSignal With {.Kind = "return", .Values = values}
            End Function
        End Class

        Public NotInheritable Class EvalContext
            Public Property ChunkName As String
            Public Sub New(chunkName As String)
                Me.ChunkName = chunkName
            End Sub
        End Class

        Public Shared Sub RegisterFrame(frame As LuaCallFrame, scope As EvalScope)
            If frame Is Nothing OrElse scope Is Nothing Then Return
            FrameScopes.Remove(frame)
            FrameScopes.Add(frame, scope)
        End Sub

        Public Shared Function TryGetFrameScope(frame As LuaCallFrame, ByRef scope As EvalScope) As Boolean
            If frame Is Nothing Then
                scope = Nothing
                Return False
            End If
            Return FrameScopes.TryGetValue(frame, scope)
        End Function

        Public Shared Function GetLocalInfo(cell As LuaUpvalue) As LocalInfo
            If cell Is Nothing Then Return Nothing
            Dim info As LocalInfo = Nothing
            If LocalAttributes.TryGetValue(cell, info) Then Return info
            Return Nothing
        End Function

        Public Shared Function RunChunk(chunk As Chunk, state As LuaState, environment As LuaTable,
                                        arguments As LuaValue(), chunkName As String) As LuaValue()
            Dim envCell As New LuaUpvalue(LuaValue.FromTable(environment))
            Dim closure As New LuaClosure(chunk, environment, chunkName)
            closure.EnvironmentCell = envCell
            Return InvokeCallable(state, LuaValue.FromCallable(closure), If(arguments, Array.Empty(Of LuaValue)()), chunk.Position)
        End Function

        Public Shared Function InvokeClosure(closure As LuaClosure, state As LuaState,
                                             arguments As LuaValue()) As LuaValue()
            Dim scope As New EvalScope(Nothing, closure.EnvironmentCell)
            If scope.EnvironmentCell Is Nothing Then scope.EnvironmentCell = New LuaUpvalue(state.Globals)
            For Each pair In closure.Captured
                scope.Cells(pair.Key) = pair.Value
            Next

            Dim args = If(arguments, Array.Empty(Of LuaValue)())
            Dim index = 0
            For Each parameter In closure.Parameters
                scope.DeclareLocal(parameter, If(index < args.Length, args(index), LuaValue.Nil))
                index += 1
            Next
            If closure.IsVararg Then
                Dim varargValues = RuntimeHelpers.SelectArguments(args, index + 1)
                scope.DeclareLocal("...", LuaValue.FromTable(RuntimeHelpers.NewTable(state, varargValues)))
                VarargStorage(scope) = varargValues
            Else
                VarargStorage(scope) = Array.Empty(Of LuaValue)()
            End If

            Dim frame = If(state.CallStack.Count > 0, state.CallStack(state.CallStack.Count - 1), Nothing)
            If frame IsNot Nothing Then RegisterFrame(frame, scope)

            Dim context As New EvalContext(closure.Name)
            Dim signal = ExecuteStatements(closure.Body.Statements, scope, state, context, True)
            If signal IsNot Nothing AndAlso signal.Kind = "return" Then Return signal.Values
            Return Array.Empty(Of LuaValue)()
        End Function

        Private Shared ReadOnly Varargs As New ConditionalWeakTable(Of EvalScope, LuaValue())()

        Private Shared Property VarargStorage(scope As EvalScope) As LuaValue()
            Get
                Dim values As LuaValue() = Nothing
                If scope IsNot Nothing AndAlso Varargs.TryGetValue(scope, values) Then Return values
                If scope IsNot Nothing AndAlso scope.Parent IsNot Nothing Then Return VarargStorage(scope.Parent)
                Return Array.Empty(Of LuaValue)()
            End Get
            Set(value As LuaValue())
                If scope Is Nothing Then Return
                Varargs.Remove(scope)
                If value IsNot Nothing Then Varargs.Add(scope, value)
            End Set
        End Property

        Public Shared Function InvokeCallable(state As LuaState, value As LuaValue, arguments As LuaValue(),
                                              Optional position As SourcePosition = Nothing,
                                              Optional skipMeta As Boolean = False) As LuaValue()
            Dim args = If(arguments, Array.Empty(Of LuaValue)())
            Dim callee = value
            Dim previousSkip = skipMeta

            If Not skipMeta AndAlso value.Kind <> LuaValueKind.FunctionValue Then
                Dim callHandler = Metamethods.GetMetaField(value, "__call")
                If Not callHandler.IsNil Then
                    Dim extended(args.Length) As LuaValue
                    extended(0) = value
                    Array.Copy(args, 0, extended, 1, args.Length)
                    args = extended
                    callee = callHandler
                    skipMeta = True
                End If
            End If

            Dim frameName As String = RuntimeHelpers.TypeName(value)
            If value.Kind = LuaValueKind.FunctionValue Then frameName = value.AsCallable.ToString()
            Dim sourceName = If(position Is Nothing, If(state.CallStack.Count > 0, state.CallStack(state.CallStack.Count - 1).SourceName, "?"), position.SourceName)
            Dim line = If(position Is Nothing, 0, position.Line)
            state.PushFrame(frameName, sourceName, line)

            Try
                Dim result As LuaValue() = Nothing
                If callee.Kind = LuaValueKind.FunctionValue AndAlso callee.AsCallable IsNot Nothing Then
                    result = callee.AsCallable.Invoke(state, args)
                ElseIf callee.Kind = LuaValueKind.UserDataValue AndAlso callee.AsUserData IsNot Nothing Then
                    If Not callee.AsUserData.TryInvoke(state, args, result) Then
                        Throw RuntimeHelpers.ErrorAt("attempt to call a " & RuntimeHelpers.TypeName(callee) & " value", position)
                    End If
                Else
                    Throw RuntimeHelpers.ErrorAt("attempt to call a " & RuntimeHelpers.TypeName(callee) & " value", position)
                End If
                Return If(result, Array.Empty(Of LuaValue)())
            Catch ex As LuaError
                If String.IsNullOrEmpty(ex.Traceback) Then ex.Traceback = BuildTraceback(state)
                Throw
            Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
                Dim errorValue = LuaValue.FromString(ex.Message)
                Dim luaError As New LuaError(errorValue, ex.Message, ex)
                luaError.Traceback = BuildTraceback(state)
                Throw luaError
            Finally
                state.PopFrame()
                skipMeta = previousSkip
            End Try
        End Function

        Public Shared Function BuildTraceback(state As LuaState) As String
            If state Is Nothing OrElse state.CallStack.Count = 0 Then Return ""
            Dim lines As New List(Of String)()
            For i = state.CallStack.Count - 1 To 0 Step -1
                Dim frame = state.CallStack(i)
                lines.Add("  " & frame.ToString())
            Next
            Return "stack traceback:" & Environment.NewLine & String.Join(Environment.NewLine, lines.ToArray())
        End Function

        Private Shared Sub SetLine(state As LuaState, node As AstNode)
            If node Is Nothing OrElse node.Position Is Nothing OrElse state.CallStack.Count = 0 Then Return
            state.CallStack(state.CallStack.Count - 1).CurrentLine = node.Position.Line
        End Sub

        Private Shared Function ExecuteStatements(statements As List(Of Statement), scope As EvalScope,
                                                 state As LuaState, context As EvalContext,
                                                 Optional shouldCloseScope As Boolean = True) As EvalSignal
            Dim labels As New Dictionary(Of String, Integer)()
            If statements IsNot Nothing Then
                For i = 0 To statements.Count - 1
                    Dim label = TryCast(statements(i), LabelStatement)
                    If label IsNot Nothing AndAlso Not labels.ContainsKey(label.Name) Then labels(label.Name) = i
                Next
            End If

            Try
                Dim index = 0
                While statements IsNot Nothing AndAlso index < statements.Count
                    Dim statement = statements(index)
                    If TypeOf statement Is LabelStatement Then
                        index += 1
                        Continue While
                    End If

                    SetLine(state, statement)
                    Dim signal = ExecuteStatement(statement, scope, state, context)
                    If signal Is Nothing Then
                        index += 1
                        Continue While
                    End If
                    If signal.Kind = "goto" AndAlso signal.Label IsNot Nothing AndAlso labels.ContainsKey(signal.Label) Then
                        index = labels(signal.Label) + 1
                        Continue While
                    End If
                    Return signal
                End While
                Return Nothing
            Finally
                If shouldCloseScope Then CloseScope(scope, state)
            End Try
        End Function

        Private Shared Sub CloseScope(scope As EvalScope, state As LuaState)
            If scope Is Nothing Then Return
            For i = scope.CloseCells.Count - 1 To 0 Step -1
                Dim cell = scope.CloseCells(i)
                Dim value = cell.Value
                If value.IsNil Then Continue For
                Dim closeHandler = Metamethods.GetMetaField(value, "__close")
                If Not closeHandler.IsNil Then
                    Try
                        InvokeCallable(state, closeHandler, New LuaValue() {value, LuaValue.Nil}, Nothing)
                    Catch ex As LuaError
                        ' A pending error takes precedence; __close errors only surface when no error is active.
                    End Try
                End If
            Next
        End Sub

        Private Shared Function ExecuteStatement(statement As Statement, scope As EvalScope,
                                                 state As LuaState, context As EvalContext) As EvalSignal
            If TypeOf statement Is LocalStatement Then
                ExecuteLocal(DirectCast(statement, LocalStatement), scope, state, context)
                Return Nothing
            End If
            If TypeOf statement Is AssignmentStatement Then
                ExecuteAssignment(DirectCast(statement, AssignmentStatement), scope, state, context)
                Return Nothing
            End If
            If TypeOf statement Is CallStatement Then
                Dim callStatement = DirectCast(statement, CallStatement)
                EvaluateCall(callStatement.Expression, scope, state, context)
                Return Nothing
            End If
            If TypeOf statement Is DoStatement Then
                Dim child As New EvalScope(scope, scope.EnvironmentCell)
                Return ExecuteStatements(DirectCast(statement, DoStatement).Body.Statements, child, state, context)
            End If
            If TypeOf statement Is IfStatement Then Return ExecuteIf(DirectCast(statement, IfStatement), scope, state, context)
            If TypeOf statement Is WhileStatement Then Return ExecuteWhile(DirectCast(statement, WhileStatement), scope, state, context)
            If TypeOf statement Is RepeatStatement Then Return ExecuteRepeat(DirectCast(statement, RepeatStatement), scope, state, context)
            If TypeOf statement Is NumericForStatement Then Return ExecuteNumericFor(DirectCast(statement, NumericForStatement), scope, state, context)
            If TypeOf statement Is GenericForStatement Then Return ExecuteGenericFor(DirectCast(statement, GenericForStatement), scope, state, context)
            If TypeOf statement Is FunctionStatement Then
                ExecuteFunction(DirectCast(statement, FunctionStatement), scope, state, context)
                Return Nothing
            End If
            If TypeOf statement Is LocalFunctionStatement Then
                ExecuteLocalFunction(DirectCast(statement, LocalFunctionStatement), scope, state, context)
                Return Nothing
            End If
            If TypeOf statement Is ReturnStatement Then
                Dim values = EvaluateExpressions(DirectCast(statement, ReturnStatement).Values, scope, state, context, True)
                Return EvalSignal.ReturnSignal(values)
            End If
            If TypeOf statement Is BreakStatement Then Return EvalSignal.BreakSignal()
            If TypeOf statement Is GotoStatement Then Return EvalSignal.GotoSignal(DirectCast(statement, GotoStatement).Label)
            If TypeOf statement Is ImportStatement Then
                ExecuteImport(DirectCast(statement, ImportStatement), scope, state)
                Return Nothing
            End If
            Return Nothing
        End Function

        Private Shared Sub ExecuteImport(statement As ImportStatement, scope As EvalScope, state As LuaState)
            Dim value = LuaInterop.ImportName(state, statement.Name, statement.Specifier, statement.AliasName)
            Dim env = GetEnvironment(scope, state)
            env.RawSet(LuaValue.FromString(statement.AliasName), value)
        End Sub

        Private Shared Sub ExecuteLocal(statement As LocalStatement, scope As EvalScope,
                                        state As LuaState, context As EvalContext)
            Dim values = EvaluateExpressions(statement.Values, scope, state, context, True)
            For i = 0 To statement.Names.Count - 1
                Dim attribute = If(i < statement.Attributes.Count, statement.Attributes(i), "")
                Dim initial = If(i < values.Length, values(i), LuaValue.Nil)
                scope.DeclareLocal(statement.Names(i), initial, attribute = "const", attribute = "close")
            Next
        End Sub

        Private Shared Sub ExecuteAssignment(statement As AssignmentStatement, scope As EvalScope,
                                             state As LuaState, context As EvalContext)
            Dim values = EvaluateExpressions(statement.Values, scope, state, context, True)
            For i = 0 To statement.Targets.Count - 1
                Dim value = If(i < values.Length, values(i), LuaValue.Nil)
                AssignTo(statement.Targets(i), value, scope, state, context, statement.Position)
            Next
        End Sub

        Private Shared Sub AssignTo(target As Expression, value As LuaValue, scope As EvalScope,
                                    state As LuaState, context As EvalContext, position As SourcePosition)
            If TypeOf target Is Identifier Then
                Dim name = DirectCast(target, Identifier).Name
                Dim cell = scope.FindCell(name)
                If cell IsNot Nothing Then
                    Dim info = GetLocalInfo(cell)
                    If info IsNot Nothing AndAlso info.IsConst Then Throw RuntimeHelpers.ErrorAt("attempt to assign to const variable '" & name & "'", position)
                    cell.Value = value
                Else
                    Metamethods.SetField(state, LuaValue.FromTable(GetEnvironment(scope, state)), LuaValue.FromString(name), value, position)
                End If
                Return
            End If
            If TypeOf target Is IndexExpression Then
                Dim index = DirectCast(target, IndexExpression)
                Dim tableValue = EvaluateExpression(index.Target, scope, state, context)
                Dim key = EvaluateExpression(index.Key, scope, state, context)
                Metamethods.SetField(state, tableValue, key, value, position)
                Return
            End If
            If TypeOf target Is MemberExpression Then
                Dim member = DirectCast(target, MemberExpression)
                Dim tableValue = EvaluateExpression(member.Target, scope, state, context)
                Metamethods.SetField(state, tableValue, LuaValue.FromString(member.Name), value, position)
                Return
            End If
            Throw RuntimeHelpers.ErrorAt("invalid assignment target", position)
        End Sub

        Private Shared Function ExecuteIf(statement As IfStatement, scope As EvalScope,
                                          state As LuaState, context As EvalContext) As EvalSignal
            For Each clause In statement.Clauses
                Dim condition = EvaluateExpression(clause.Condition, scope, state, context)
                If RuntimeHelpers.Truthy(condition) Then
                    Dim child As New EvalScope(scope, scope.EnvironmentCell)
                    Return ExecuteStatements(clause.Body.Statements, child, state, context)
                End If
            Next
            If statement.ElseBody IsNot Nothing Then
                Dim child As New EvalScope(scope, scope.EnvironmentCell)
                Return ExecuteStatements(statement.ElseBody.Statements, child, state, context)
            End If
            Return Nothing
        End Function

        Private Shared Function ExecuteWhile(statement As WhileStatement, scope As EvalScope,
                                             state As LuaState, context As EvalContext) As EvalSignal
            While RuntimeHelpers.Truthy(EvaluateExpression(statement.Condition, scope, state, context))
                Dim child As New EvalScope(scope, scope.EnvironmentCell)
                Dim signal = ExecuteStatements(statement.Body.Statements, child, state, context)
                If signal IsNot Nothing Then
                    If signal.Kind = "break" Then Exit While
                    Return signal
                End If
            End While
            Return Nothing
        End Function

        Private Shared Function ExecuteRepeat(statement As RepeatStatement, scope As EvalScope,
                                              state As LuaState, context As EvalContext) As EvalSignal
            Dim guard As Integer = 0
            Do
                Dim child As New EvalScope(scope, scope.EnvironmentCell)
                Dim signal = ExecuteStatements(statement.Body.Statements, child, state, context, False)
                If signal IsNot Nothing Then
                    CloseScope(child, state)
                    If signal.Kind = "break" Then Exit Do
                    Return signal
                End If
                Dim condition = EvaluateExpression(statement.Condition, child, state, context)
                CloseScope(child, state)
                If RuntimeHelpers.Truthy(condition) Then Exit Do
                guard += 1
            Loop While guard < Integer.MaxValue
            Return Nothing
        End Function

        Private Shared Function ExecuteNumericFor(statement As NumericForStatement, scope As EvalScope,
                                                  state As LuaState, context As EvalContext) As EvalSignal
            Dim startValue = EvaluateExpression(statement.Start, scope, state, context)
            Dim finishValue = EvaluateExpression(statement.Finish, scope, state, context)
            Dim stepValue = EvaluateExpression(statement.StepValue, scope, state, context)
            If Not startValue.IsNumber Then Throw RuntimeHelpers.ErrorAt("'for' initial value must be a number", statement.Position)
            If Not finishValue.IsNumber Then Throw RuntimeHelpers.ErrorAt("'for' limit must be a number", statement.Position)
            If Not stepValue.IsNumber Then Throw RuntimeHelpers.ErrorAt("'for' step must be a number", statement.Position)
            If stepValue.AsDouble = 0.0 Then Throw RuntimeHelpers.ErrorAt("'for' step is zero", statement.Position)

            Dim currentValue = startValue
            Dim ascending = stepValue.AsDouble > 0.0
            Dim guard As Long = 0
            While If(ascending, currentValue.AsDouble <= finishValue.AsDouble, currentValue.AsDouble >= finishValue.AsDouble)
                Dim iterationScope As New EvalScope(scope, scope.EnvironmentCell)
                iterationScope.DeclareLocal(statement.Name, currentValue)
                Dim signal = ExecuteStatements(statement.Body.Statements, New EvalScope(iterationScope, scope.EnvironmentCell), state, context)
                CloseScope(iterationScope, state)
                If signal IsNot Nothing Then
                    If signal.Kind = "break" Then Exit While
                    Return signal
                End If
                If currentValue.Kind = LuaValueKind.Int AndAlso stepValue.Kind = LuaValueKind.Int Then
                    Dim sum As BigInteger = BigInteger.Parse(currentValue.AsInteger.ToString(CultureInfo.InvariantCulture)) + BigInteger.Parse(stepValue.AsInteger.ToString(CultureInfo.InvariantCulture))
                    If sum > Long.MaxValue OrElse sum < Long.MinValue Then Exit While
                End If
                currentValue = RuntimeHelpers.Binary(state, "+", currentValue, stepValue, statement.Position)
                guard += 1
                If guard = Long.MaxValue Then Exit While
            End While
            Return Nothing
        End Function

        Private Shared Function ExecuteGenericFor(statement As GenericForStatement, scope As EvalScope,
                                                  state As LuaState, context As EvalContext) As EvalSignal
            Dim iteratorValues = EvaluateExpressions(statement.Iterators, scope, state, context, True)
            Dim iterator = If(iteratorValues.Length > 0, iteratorValues(0), LuaValue.Nil)
            Dim stateValue = If(iteratorValues.Length > 1, iteratorValues(1), LuaValue.Nil)
            Dim control = If(iteratorValues.Length > 2, iteratorValues(2), LuaValue.Nil)
            Dim guard As Long = 0
            While True
                Dim results = InvokeCallable(state, iterator, New LuaValue() {stateValue, control}, statement.Position)
                Dim first = Metamethods.First(results)
                If first.IsNil Then Exit While
                control = first
                Dim iterationScope As New EvalScope(scope, scope.EnvironmentCell)
                For i = 0 To statement.Names.Count - 1
                    iterationScope.DeclareLocal(statement.Names(i), If(i < results.Length, results(i), LuaValue.Nil))
                Next
                Dim signal = ExecuteStatements(statement.Body.Statements, New EvalScope(iterationScope, scope.EnvironmentCell), state, context)
                CloseScope(iterationScope, state)
                If signal IsNot Nothing Then
                    If signal.Kind = "break" Then Exit While
                    Return signal
                End If
                guard += 1
                If guard = Long.MaxValue Then Exit While
            End While
            Return Nothing
        End Function

        Private Shared Sub ExecuteFunction(statement As FunctionStatement, scope As EvalScope,
                                           state As LuaState, context As EvalContext)
            Dim parameters = New List(Of String)(statement.Parameters)
            Dim nameExpression = statement.Name
            Dim isMethod = False
            If TypeOf nameExpression Is MemberExpression AndAlso DirectCast(nameExpression, MemberExpression).Separator = ":" Then
                isMethod = True
                parameters.Insert(0, "self")
            End If
            Dim closureName As String = If(TypeOf statement.Name Is Identifier, DirectCast(statement.Name, Identifier).Name, "function")
            Dim closure = MakeClosure(statement.Body, parameters, statement.IsVararg, scope, state, closureName, statement.Position)
            Dim functionValue = LuaValue.FromCallable(closure)

            If TypeOf nameExpression Is Identifier Then
                AssignTo(nameExpression, functionValue, scope, state, context, statement.Position)
                Return
            End If
            If TypeOf nameExpression Is MemberExpression Then
                Dim member = DirectCast(nameExpression, MemberExpression)
                Dim target = EvaluateExpression(member.Target, scope, state, context)
                Metamethods.SetField(state, target, LuaValue.FromString(member.Name), functionValue, statement.Position)
                Return
            End If
            If TypeOf nameExpression Is IndexExpression Then
                AssignTo(nameExpression, functionValue, scope, state, context, statement.Position)
                Return
            End If
            Throw RuntimeHelpers.ErrorAt("invalid function name", statement.Position)
        End Sub

        Private Shared Sub ExecuteLocalFunction(statement As LocalFunctionStatement, scope As EvalScope,
                                                state As LuaState, context As EvalContext)
            Dim cell = scope.DeclareLocal(statement.Name, LuaValue.Nil)
            Dim closure = MakeClosure(statement.Body, statement.Parameters, statement.IsVararg, scope, state,
                                      statement.Name, statement.Position)
            cell.Value = LuaValue.FromCallable(closure)
        End Sub

        Private Shared Function MakeClosure(body As Block, parameters As List(Of String), isVararg As Boolean,
                                            scope As EvalScope, state As LuaState, name As String,
                                            position As SourcePosition) As LuaClosure
            Dim captured As New Dictionary(Of String, LuaUpvalue)()
            Dim current = scope
            While current IsNot Nothing
                For Each pair In current.Cells
                    If Not captured.ContainsKey(pair.Key) Then captured(pair.Key) = pair.Value
                Next
                current = current.Parent
            End While
            Dim envCell = scope.EnvironmentCell
            If envCell Is Nothing Then envCell = New LuaUpvalue(state.Globals)
            Return New LuaClosure(body, parameters, isVararg, captured, envCell, name, position)
        End Function

        Private Shared Function GetEnvironment(scope As EvalScope, state As LuaState) As LuaTable
            If scope IsNot Nothing AndAlso scope.EnvironmentCell IsNot Nothing Then
                Dim value = scope.EnvironmentCell.Value
                If value.Kind = LuaValueKind.TableValue Then Return value.AsTable
            End If
            Return state.Globals
        End Function

        Public Shared Function EvaluateExpression(expression As Expression, scope As EvalScope,
                                                  state As LuaState, context As EvalContext) As LuaValue
            If expression Is Nothing Then Return LuaValue.Nil
            SetLine(state, expression)

            If TypeOf expression Is NilLiteral Then Return LuaValue.Nil
            If TypeOf expression Is BooleanLiteral Then Return LuaValue.FromBoolean(DirectCast(expression, BooleanLiteral).Value)
            If TypeOf expression Is IntegerLiteral Then Return LuaValue.FromInteger(DirectCast(expression, IntegerLiteral).Value)
            If TypeOf expression Is FloatLiteral Then Return LuaValue.FromNumber(DirectCast(expression, FloatLiteral).Value)
            If TypeOf expression Is StringLiteral Then Return LuaValue.FromString(DirectCast(expression, StringLiteral).Value)
            If TypeOf expression Is VarargExpression Then Return Metamethods.First(VarargStorage(scope))
            If TypeOf expression Is Identifier Then Return EvaluateIdentifier(DirectCast(expression, Identifier), scope, state)
            If TypeOf expression Is ParenthesizedExpression Then
                Return Metamethods.First(EvaluateExpression(DirectCast(expression, ParenthesizedExpression).Value, scope, state, context))
            End If
            If TypeOf expression Is FunctionExpression Then
                Dim func = DirectCast(expression, FunctionExpression)
                Return LuaValue.FromCallable(MakeClosure(func.Body, func.Parameters, func.IsVararg, scope, state, "function", func.Position))
            End If
            If TypeOf expression Is TableConstructor Then Return EvaluateTable(DirectCast(expression, TableConstructor), scope, state, context)
            If TypeOf expression Is BinaryExpression Then Return EvaluateBinary(DirectCast(expression, BinaryExpression), scope, state, context)
            If TypeOf expression Is UnaryExpression Then Return EvaluateUnary(DirectCast(expression, UnaryExpression), scope, state, context)
            If TypeOf expression Is MemberExpression Then
                Dim member = DirectCast(expression, MemberExpression)
                Return Metamethods.GetField(state, EvaluateExpression(member.Target, scope, state, context),
                                            LuaValue.FromString(member.Name), member.Position)
            End If
            If TypeOf expression Is IndexExpression Then
                Dim index = DirectCast(expression, IndexExpression)
                Return Metamethods.GetField(state, EvaluateExpression(index.Target, scope, state, context),
                                            EvaluateExpression(index.Key, scope, state, context), index.Position)
            End If
            If TypeOf expression Is CallExpression Then
                Return Metamethods.First(EvaluateCall(DirectCast(expression, CallExpression), scope, state, context))
            End If
            Return LuaValue.Nil
        End Function

        Private Shared Function EvaluateIdentifier(identifier As Identifier, scope As EvalScope, state As LuaState) As LuaValue
            Dim cell = scope.FindCell(identifier.Name)
            If cell IsNot Nothing Then Return cell.Value
            Return Metamethods.GetField(state, LuaValue.FromTable(GetEnvironment(scope, state)),
                                        LuaValue.FromString(identifier.Name), identifier.Position)
        End Function

        Public Shared Function EvaluateExpressions(expressions As List(Of Expression), scope As EvalScope,
                                                   state As LuaState, context As EvalContext,
                                                   Optional expandLast As Boolean = False) As LuaValue()
            If expressions Is Nothing OrElse expressions.Count = 0 Then Return Array.Empty(Of LuaValue)()
            Dim result As New List(Of LuaValue)()
            For i = 0 To expressions.Count - 1
                Dim expression = expressions(i)
                Dim isLast = i = expressions.Count - 1
                If expandLast AndAlso isLast Then
                    If TypeOf expression Is CallExpression Then
                        result.AddRange(EvaluateCall(DirectCast(expression, CallExpression), scope, state, context))
                        Continue For
                    End If
                    If TypeOf expression Is VarargExpression Then
                        result.AddRange(VarargStorage(scope))
                        Continue For
                    End If
                End If
                result.Add(EvaluateExpression(expression, scope, state, context))
            Next
            Return result.ToArray()
        End Function

        Private Shared Function EvaluateTable(constructor As TableConstructor, scope As EvalScope,
                                              state As LuaState, context As EvalContext) As LuaValue
            Dim table As New LuaTable()
            Dim arrayIndex As Long = 1
            For i = 0 To constructor.Fields.Count - 1
                Dim field = constructor.Fields(i)
                If field.Kind = TableFieldKind.Positional Then
                    Dim isLast = i = constructor.Fields.Count - 1
                    If isLast AndAlso TypeOf field.Value Is CallExpression Then
                        For Each item In EvaluateCall(DirectCast(field.Value, CallExpression), scope, state, context)
                            table.RawSet(LuaValue.FromInteger(arrayIndex), item)
                            arrayIndex += 1
                        Next
                    ElseIf isLast AndAlso TypeOf field.Value Is VarargExpression Then
                        For Each item In VarargStorage(scope)
                            table.RawSet(LuaValue.FromInteger(arrayIndex), item)
                            arrayIndex += 1
                        Next
                    Else
                        table.RawSet(LuaValue.FromInteger(arrayIndex), EvaluateExpression(field.Value, scope, state, context))
                        arrayIndex += 1
                    End If
                Else
                    Dim key = EvaluateExpression(field.Key, scope, state, context)
                    table.RawSet(RuntimeHelpers.CheckKey(key, constructor.Position), EvaluateExpression(field.Value, scope, state, context))
                End If
            Next
            Return LuaValue.FromTable(table)
        End Function

        Private Shared Function EvaluateBinary(expression As BinaryExpression, scope As EvalScope,
                                               state As LuaState, context As EvalContext) As LuaValue
            Dim op = expression.Op
            If op = "and" Then
                Dim left = EvaluateExpression(expression.Left, scope, state, context)
                If Not RuntimeHelpers.Truthy(left) Then Return left
                Return EvaluateExpression(expression.Right, scope, state, context)
            End If
            If op = "or" Then
                Dim left = EvaluateExpression(expression.Left, scope, state, context)
                If RuntimeHelpers.Truthy(left) Then Return left
                Return EvaluateExpression(expression.Right, scope, state, context)
            End If

            Dim leftValue = EvaluateExpression(expression.Left, scope, state, context)
            Dim rightValue = EvaluateExpression(expression.Right, scope, state, context)
            If op = "==" OrElse op = "~=" OrElse op = "<" OrElse op = "<=" OrElse op = ">" OrElse op = ">=" Then
                Dim result = RuntimeHelpers.Compare(state, op, leftValue, rightValue, expression.Position)
                Return LuaValue.FromBoolean(result.Value)
            End If
            Return RuntimeHelpers.Binary(state, op, leftValue, rightValue, expression.Position)
        End Function

        Private Shared Function EvaluateUnary(expression As UnaryExpression, scope As EvalScope,
                                              state As LuaState, context As EvalContext) As LuaValue
            Dim value = EvaluateExpression(expression.Operand, scope, state, context)
            Select Case expression.Op
                Case "not"
                    Return LuaValue.FromBoolean(Not RuntimeHelpers.Truthy(value))
                Case "-"
                    Return RuntimeHelpers.UnaryMinus(state, value, expression.Position)
                Case "~"
                    Return RuntimeHelpers.BitNot(state, value, expression.Position)
                Case "#"
                    Return RuntimeHelpers.Length(state, value, expression.Position)
                Case Else
                    Throw RuntimeHelpers.ErrorAt("unsupported unary operator '" & expression.Op & "'", expression.Position)
            End Select
        End Function

        Public Shared Function EvaluateCall(callExpression As CallExpression, scope As EvalScope,
                                            state As LuaState, context As EvalContext) As LuaValue()
            Dim callee As LuaValue
            If callExpression.MethodName IsNot Nothing Then
                Dim receiver = EvaluateExpression(callExpression.Callee, scope, state, context)
                callee = Metamethods.GetField(state, receiver, LuaValue.FromString(callExpression.MethodName), callExpression.Position)
                Dim args As New List(Of LuaValue) From {receiver}
                args.AddRange(EvaluateExpressions(callExpression.Arguments, scope, state, context, True))
                Return InvokeCallable(state, callee, args.ToArray(), callExpression.Position)
            End If
            callee = EvaluateExpression(callExpression.Callee, scope, state, context)
            Return InvokeCallable(state, callee, EvaluateExpressions(callExpression.Arguments, scope, state, context, True), callExpression.Position)
        End Function
    End Class

End Namespace
