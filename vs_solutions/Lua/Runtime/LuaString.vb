Imports System.Text

Namespace Runtime

    ''' <summary>
    ''' Lua strings are immutable byte sequences. UTF-8 is only applied at the host boundary
    ''' (Text / ToString), so byte indexing and pattern matching follow Lua semantics.
    ''' </summary>
    Public NotInheritable Class LuaString
        Private ReadOnly m_bytes As Byte()

        Private Sub New(bytes As Byte())
            m_bytes = bytes
        End Sub

        Public Shared Function FromText(text As String) As LuaString
            If text Is Nothing Then Return New LuaString(Array.Empty(Of Byte)())
            Return New LuaString(Encoding.UTF8.GetBytes(text))
        End Function

        Public Shared Function FromBytes(bytes As Byte()) As LuaString
            If bytes Is Nothing Then Return New LuaString(Array.Empty(Of Byte)())
            Return New LuaString(CType(bytes.Clone(), Byte()))
        End Function

        ''' <summary>Internal byte array. Callers must not mutate it.</summary>
        Public ReadOnly Property Data As Byte()
            Get
                Return m_bytes
            End Get
        End Property

        Public ReadOnly Property Length As Integer
            Get
                Return m_bytes.Length
            End Get
        End Property

        Public ReadOnly Property Text As String
            Get
                Return Encoding.UTF8.GetString(m_bytes)
            End Get
        End Property

        Public Function ByteAt(oneBasedIndex As Integer) As Byte
            Return m_bytes(oneBasedIndex - 1)
        End Function

        Public Function SubBytes(oneBasedStart As Integer, length As Integer) As Byte()
            Dim start = oneBasedStart - 1
            If start < 0 Then start = 0
            If start >= m_bytes.Length OrElse length <= 0 Then Return Array.Empty(Of Byte)()
            If start + length > m_bytes.Length Then length = m_bytes.Length - start
            Dim result(length - 1) As Byte
            Array.Copy(m_bytes, start, result, 0, length)
            Return result
        End Function

        Public Shared Function Concat(left As LuaString, right As LuaString) As LuaString
            Dim a = If(left, FromText(""))
            Dim b = If(right, FromText(""))
            Dim bytes(a.Length + b.Length - 1) As Byte
            Array.Copy(a.m_bytes, 0, bytes, 0, a.Length)
            Array.Copy(b.m_bytes, 0, bytes, a.Length, b.Length)
            Return New LuaString(bytes)
        End Function

        Public Overrides Function ToString() As String
            Return Text
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            Dim other = TryCast(obj, LuaString)
            If other Is Nothing Then Return False
            If m_bytes.Length <> other.m_bytes.Length Then Return False
            For i = 0 To m_bytes.Length - 1
                If m_bytes(i) <> other.m_bytes(i) Then Return False
            Next
            Return True
        End Function

        Public Overrides Function GetHashCode() As Integer
            Dim hash As Long = 17
            For Each b In m_bytes
                hash = (hash * 31L + CLng(b)) Mod 2147483647L
            Next
            Return CInt(hash)
        End Function

        Public Shared Operator =(left As LuaString, right As LuaString) As Boolean
            If left Is Nothing Then Return right Is Nothing
            Return left.Equals(right)
        End Operator

        Public Shared Operator <>(left As LuaString, right As LuaString) As Boolean
            Return Not (left = right)
        End Operator
    End Class

End Namespace
