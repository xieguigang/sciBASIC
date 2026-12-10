Imports System.Collections.Generic
Imports System.Globalization
Imports System.Runtime.CompilerServices

Namespace Runtime

    ''' <summary>
    ''' Lua table with raw hash/array storage, metatable and weak-key/weak-value support.
    ''' Metamethod dispatch is performed by the interpreter so that every operation follows
    ''' the same rules regardless of which library triggered it.
    ''' </summary>
    Public NotInheritable Class LuaTable
        Private NotInheritable Class WeakKeyEntry
            Public Property Reference As WeakReference
            Public Property Value As LuaValue
        End Class

        Private ReadOnly m_values As New Dictionary(Of LuaValue, LuaValue)()
        Private ReadOnly m_weakValues As New Dictionary(Of LuaValue, WeakReference)()
        Private ReadOnly m_weakKeys As New List(Of WeakKeyEntry)()

        Public Property Metatable As LuaTable
        Public Property WeakKeys As Boolean
        Public Property WeakValues As Boolean

        Public Sub New(Optional metatable As LuaTable = Nothing)
            Me.Metatable = metatable
        End Sub

        Public ReadOnly Property Count As Integer
            Get
                Call CollectDeadKeys()
                Dim n = m_values.Count
                For Each pair In m_weakValues
                    If pair.Value.IsAlive Then n += 1
                Next
                Return n + m_weakKeys.Count
            End Get
        End Property

        Private Shared Function NormalizeKey(key As LuaValue) As LuaValue
            If key.Kind = LuaValueKind.Float AndAlso Not Double.IsNaN(key.AsDouble) AndAlso
               key.AsDouble = Math.Truncate(key.AsDouble) AndAlso
               key.AsDouble >= Long.MinValue AndAlso key.AsDouble <= Long.MaxValue Then
                Return LuaValue.FromInteger(CLng(key.AsDouble))
            End If
            Return key
        End Function

        Private Shared Function TryGetReference(value As LuaValue, ByRef target As Object) As Boolean
            Select Case value.Kind
                Case LuaValueKind.TableValue
                    target = value.AsTable
                Case LuaValueKind.FunctionValue
                    target = value.AsCallable
                Case LuaValueKind.ThreadValue
                    target = value.AsThread
                Case LuaValueKind.UserDataValue
                    target = value.AsUserData
                Case Else
                    target = Nothing
                    Return False
            End Select
            Return target IsNot Nothing
        End Function

        Public Function RawGet(key As LuaValue) As LuaValue
            key = NormalizeKey(key)

            Dim value As LuaValue = Nothing
            If m_values.TryGetValue(key, value) Then Return value

            Dim weak As WeakReference = Nothing
            If WeakValues AndAlso m_weakValues.TryGetValue(key, weak) Then
                If weak.IsAlive AndAlso TypeOf weak.Target Is Object Then
                    Return LuaValue.FromObject(weak.Target)
                End If
                m_weakValues.Remove(key)
                Return LuaValue.Nil
            End If

            If WeakKeys Then
                Dim target As Object = Nothing
                If TryGetReference(key, target) Then
                    Call CollectDeadKeys()
                    For Each entry In m_weakKeys
                        If entry.Reference.IsAlive AndAlso Object.ReferenceEquals(entry.Reference.Target, target) Then
                            Return entry.Value
                        End If
                    Next
                End If
            End If

            Return LuaValue.Nil
        End Function

        Public Sub RawSet(key As LuaValue, value As LuaValue)
            key = NormalizeKey(key)

            If WeakKeys Then
                Call RemoveWeakKey(key)
                Dim target As Object = Nothing
                If value.IsNil Then Return
                If TryGetReference(key, target) Then
                    m_weakKeys.Add(New WeakKeyEntry With {
                        .Reference = New WeakReference(target),
                        .Value = value
                    })
                    m_values.Remove(key)
                    m_weakValues.Remove(key)
                    Return
                End If
            End If

            m_weakValues.Remove(key)

            If WeakValues AndAlso Not value.IsNil Then
                Dim target As Object = Nothing
                If TryGetReference(value, target) Then
                    m_weakValues(key) = New WeakReference(target)
                    m_values.Remove(key)
                    Return
                End If
            End If

            If value.IsNil Then
                m_values.Remove(key)
            Else
                m_values(key) = value
            End If
        End Sub

        Private Sub RemoveWeakKey(key As LuaValue)
            Dim target As Object = Nothing
            If Not TryGetReference(key, target) Then Return
            For i = m_weakKeys.Count - 1 To 0 Step -1
                Dim entry = m_weakKeys(i)
                If Not entry.Reference.IsAlive OrElse Object.ReferenceEquals(entry.Reference.Target, target) Then
                    m_weakKeys.RemoveAt(i)
                End If
            Next
        End Sub

        Private Sub CollectDeadKeys()
            For i = m_weakKeys.Count - 1 To 0 Step -1
                If Not m_weakKeys(i).Reference.IsAlive Then m_weakKeys.RemoveAt(i)
            Next
        End Sub

        ''' <summary>The Lua length operator: any valid border of the sequence.</summary>
        Public Function Length() As Long
            Dim low As Long = 0
            Dim high As Long = 1
            While high <= Integer.MaxValue AndAlso Not RawGet(LuaValue.FromInteger(high)).IsNil
                low = high
                high *= 2
            End While
            If high > Integer.MaxValue Then high = Integer.MaxValue

            While high - low > 1
                Dim middle = low + (high - low) \ 2
                If RawGet(LuaValue.FromInteger(middle)).IsNil Then
                    high = middle
                Else
                    low = middle
                End If
            End While
            Return low
        End Function

        Public Function Keys() As List(Of LuaValue)
            Call CollectDeadKeys()
            Dim result As New List(Of LuaValue)(m_values.Keys)
            For Each key In m_weakValues.Keys
                If m_weakValues(key).IsAlive Then result.Add(key)
            Next
            For Each entry In m_weakKeys
                If entry.Reference.IsAlive Then result.Add(LuaValue.FromObject(entry.Reference.Target))
            Next
            Return result
        End Function

        Public Function Values() As List(Of LuaValue)
            Call CollectDeadKeys()
            Dim result As New List(Of LuaValue)(m_values.Values)
            For Each pair In m_weakValues
                If pair.Value.IsAlive Then result.Add(LuaValue.FromObject(pair.Value.Target))
            Next
            For Each entry In m_weakKeys
                If entry.Reference.IsAlive Then result.Add(entry.Value)
            Next
            Return result
        End Function

        Public Function Pairs() As List(Of KeyValuePair(Of LuaValue, LuaValue))
            Call CollectDeadKeys()
            Dim result As New List(Of KeyValuePair(Of LuaValue, LuaValue))()
            For Each pair In m_values
                result.Add(pair)
            Next
            For Each pair In m_weakValues
                If pair.Value.IsAlive Then
                    result.Add(New KeyValuePair(Of LuaValue, LuaValue)(pair.Key, LuaValue.FromObject(pair.Value.Target)))
                End If
            Next
            For Each entry In m_weakKeys
                If entry.Reference.IsAlive Then
                    result.Add(New KeyValuePair(Of LuaValue, LuaValue)(LuaValue.FromObject(entry.Reference.Target), entry.Value))
                End If
            Next
            Return result
        End Function

        Public Sub Clear()
            m_values.Clear()
            m_weakValues.Clear()
            m_weakKeys.Clear()
        End Sub

        Public Overrides Function ToString() As String
            Return "table: " & System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Me).ToString("X", CultureInfo.InvariantCulture)
        End Function
    End Class

End Namespace
