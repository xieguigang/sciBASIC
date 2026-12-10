Option Strict On
Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Language

Namespace Runtime

    ''' <summary>Metatable dispatch for indexing, operators, comparison and calls.</summary>
    Public NotInheritable Class Metamethods
        Private Shared ReadOnly UserdataMetatables As New ConditionalWeakTable(Of LuaUserData, LuaTable)()

        Private Sub New()
        End Sub

        Public Shared Function GetMetatable(value As LuaValue) As LuaTable
            Select Case value.Kind
                Case LuaValueKind.TableValue
                    Return value.AsTable.Metatable
                Case LuaValueKind.UserDataValue
                    Dim table As LuaTable = Nothing
                    If value.AsUserData IsNot Nothing AndAlso UserdataMetatables.TryGetValue(value.AsUserData, table) Then Return table
                    Return Nothing
                Case Else
                    Return Nothing
            End Select
        End Function

        Public Shared Sub SetMetatable(value As LuaValue, metatable As LuaTable)
            If value.Kind = LuaValueKind.TableValue Then
                value.AsTable.Metatable = metatable
            ElseIf value.Kind = LuaValueKind.UserDataValue AndAlso value.AsUserData IsNot Nothing Then
                UserdataMetatables.Remove(value.AsUserData)
                If metatable IsNot Nothing Then UserdataMetatables.Add(value.AsUserData, metatable)
            End If
        End Sub

        Private Shared Function RawField(value As LuaValue, key As LuaValue, ByRef handled As Boolean) As LuaValue
            handled = False
            If value.Kind = LuaValueKind.TableValue Then
                handled = True
                Return value.AsTable.RawGet(key)
            End If
            Return LuaValue.Nil
        End Function

        Public Shared Function GetField(state As LuaState, target As LuaValue, key As LuaValue,
                                       Optional position As SourcePosition = Nothing) As LuaValue
            Return GetFieldCore(state, target, key, New HashSet(Of LuaTable)(), position)
        End Function

        Private Shared Function GetFieldCore(state As LuaState, target As LuaValue, key As LuaValue,
                                             visited As HashSet(Of LuaTable),
                                             position As SourcePosition) As LuaValue
            Dim handled As Boolean
            Dim raw = RawField(target, key, handled)
            If handled AndAlso Not raw.IsNil Then Return raw

            ' strings share one metatable (__index = string), which is what gives the
            ' `s:upper()` / `s:sub(1, 3)` method syntax of standard Lua
            If target.Kind = LuaValueKind.Str AndAlso state IsNot Nothing AndAlso state.StringMetatable IsNot Nothing Then
                Dim stringIndex = state.StringMetatable.RawGet(LuaValue.FromString("__index"))

                If stringIndex.Kind = LuaValueKind.TableValue AndAlso visited.Add(stringIndex.AsTable) Then
                    Return GetFieldCore(state, stringIndex, key, visited, position)
                End If
            End If

            Dim metatable = GetMetatable(target)
            If metatable IsNot Nothing Then
                Dim indexer = metatable.RawGet(LuaValue.FromString("__index"))
                If Not indexer.IsNil Then
                    If indexer.Kind = LuaValueKind.FunctionValue Then
                        Return First(Evaluator.InvokeCallable(state, indexer, New LuaValue() {target, key}, position))
                    End If
                    If indexer.Kind = LuaValueKind.TableValue Then
                        If visited.Add(indexer.AsTable) Then
                            Return GetFieldCore(state, LuaValue.FromTable(indexer.AsTable), key, visited, position)
                        End If
                    End If
                End If
            End If

            If target.Kind = LuaValueKind.UserDataValue AndAlso target.AsUserData IsNot Nothing Then
                Return target.AsUserData.GetMember(If(key.IsString, key.AsString.Text, key.ToString()))
            End If
            Return LuaValue.Nil
        End Function

        Public Shared Sub SetField(state As LuaState, target As LuaValue, key As LuaValue, value As LuaValue,
                                   Optional position As SourcePosition = Nothing)
            RuntimeHelpers.CheckKey(key, position)
            Dim handled As Boolean
            Dim raw = RawField(target, key, handled)
            If handled AndAlso Not raw.IsNil Then
                target.AsTable.RawSet(key, value)
                Return
            End If

            Dim metatable = GetMetatable(target)
            If metatable IsNot Nothing Then
                Dim setter = metatable.RawGet(LuaValue.FromString("__newindex"))
                If Not setter.IsNil Then
                    If setter.Kind = LuaValueKind.FunctionValue Then
                        InvokeMetamethod(state, setter, New LuaValue() {target, key, value}, position)
                        Return
                    End If
                    If setter.Kind = LuaValueKind.TableValue Then
                        SetFieldCore(state, setter, key, value, New HashSet(Of LuaTable)(), position)
                        Return
                    End If
                End If
            End If

            If target.Kind = LuaValueKind.TableValue Then
                target.AsTable.RawSet(key, value)
            ElseIf target.Kind = LuaValueKind.UserDataValue AndAlso target.AsUserData IsNot Nothing Then
                target.AsUserData.SetMember(If(key.IsString, key.AsString.Text, key.ToString()), value)
            Else
                Throw RuntimeHelpers.ErrorAt("attempt to index a " & RuntimeHelpers.TypeName(target) & " value", position)
            End If
        End Sub

        Private Shared Sub SetFieldCore(state As LuaState, target As LuaValue, key As LuaValue, value As LuaValue,
                                        visited As HashSet(Of LuaTable), position As SourcePosition)
            Dim table = target.AsTable
            If Not table.RawGet(key).IsNil Then
                table.RawSet(key, value)
                Return
            End If
            Dim setter = If(table.Metatable, New LuaTable()).RawGet(LuaValue.FromString("__newindex"))
            If setter.Kind = LuaValueKind.TableValue AndAlso visited.Add(setter.AsTable) Then
                SetFieldCore(state, setter, key, value, visited, position)
                Return
            End If
            table.RawSet(key, value)
        End Sub

        Public Shared Function GetMetaField(value As LuaValue, name As String) As LuaValue
            Dim metatable = GetMetatable(value)
            If metatable Is Nothing Then Return LuaValue.Nil
            Return metatable.RawGet(LuaValue.FromString(name))
        End Function

        Public Shared Function InvokeMetamethod(state As LuaState, handler As LuaValue, arguments As LuaValue(),
                                    Optional position As SourcePosition = Nothing) As LuaValue()
            ' Direct calls to metamethods must not re-enter the same metamethod lookup.
            If handler.Kind = LuaValueKind.FunctionValue Then
                Return Evaluator.InvokeCallable(state, handler, arguments, position)
            End If
            Return Evaluator.InvokeCallable(state, handler, arguments, position, True)
        End Function

        Public Shared Function TryBinary(state As LuaState, name As String, left As LuaValue, right As LuaValue,
                                         Optional position As SourcePosition = Nothing) As LuaValue()
            Dim first = GetMetaField(left, name)
            If first.IsNil Then first = GetMetaField(right, name)
            If first.IsNil Then Return Nothing
            Return InvokeMetamethod(state, first, New LuaValue() {left, right}, position)
        End Function

        Public Shared Function TryUnary(state As LuaState, name As String, value As LuaValue,
                                        Optional position As SourcePosition = Nothing) As LuaValue()
            Dim handler = GetMetaField(value, name)
            If handler.IsNil Then Return Nothing
            Return InvokeMetamethod(state, handler, New LuaValue() {value}, position)
        End Function

        Public Shared Function TryCompare(state As LuaState, name As String, left As LuaValue, right As LuaValue,
                                          Optional position As SourcePosition = Nothing) As Boolean?
            If name = "__eq" Then
                If Not (left.Kind = LuaValueKind.TableValue OrElse left.Kind = LuaValueKind.UserDataValue) Then Return Nothing
                If Not (right.Kind = LuaValueKind.TableValue OrElse right.Kind = LuaValueKind.UserDataValue) Then Return Nothing
                If LuaValue.SameValue(left, right) Then Return True
                Dim leftEq = GetMetaField(left, "__eq")
                Dim rightEq = GetMetaField(right, "__eq")
                If leftEq.IsNil OrElse rightEq.IsNil Then Return False
                If Not LuaValue.SameValue(leftEq, rightEq) Then Return False
            End If

            Dim handler = GetMetaField(left, name)
            If handler.IsNil Then handler = GetMetaField(right, name)
            If handler.IsNil AndAlso name = "__le" Then
                Dim leftLess = GetMetaField(left, "__lt")
                Dim rightLess = GetMetaField(right, "__lt")
                If Not leftLess.IsNil AndAlso Not rightLess.IsNil Then
                    Dim inverse = TryCompare(state, "__lt", right, left, position)
                    If inverse IsNot Nothing Then Return Not inverse.Value
                End If
                Return Nothing
            End If
            If handler.IsNil Then Return Nothing

            Dim result = InvokeMetamethod(state, handler, New LuaValue() {left, right}, position)
            Dim value = First(result)
            Return RuntimeHelpers.Truthy(value)
        End Function

        Public Shared Function CallTostring(state As LuaState, value As LuaValue) As LuaValue
            Dim handler = GetMetaField(value, "__tostring")
            If handler.IsNil Then Return Nothing
            Return First(InvokeMetamethod(state, handler, New LuaValue() {value}, Nothing))
        End Function

        Public Shared Function CallPairs(state As LuaState, table As LuaValue) As LuaValue()
            Dim handler = GetMetaField(table, "__pairs")
            If handler.IsNil Then Return Nothing
            Return InvokeMetamethod(state, handler, New LuaValue() {table}, Nothing)
        End Function

        Public Shared Function First(values As LuaValue()) As LuaValue
            If values Is Nothing OrElse values.Length = 0 Then Return LuaValue.Nil
            Return values(0)
        End Function
    End Class

End Namespace
