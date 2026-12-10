Option Strict On

Imports System
Imports System.IO

Namespace Runtime

    ''' <summary>User data representing an open Lua IO file.</summary>
    Public NotInheritable Class LuaFileHandle
        Inherits LuaUserData

        Public Property Reader As TextReader
        Public Property Writer As TextWriter
        Public Property Stream As Stream
        Public Property FilePath As String
        Public Property Mode As String
        Public Property IsClosed As Boolean
        Public Property UserValue As LuaValue

        Public Overrides Function GetMember(name As String) As LuaValue
            Return LuaValue.Nil
        End Function

        Public Overrides Sub SetMember(name As String, value As LuaValue)
        End Sub

        Public Overrides Function DisplayString() As String
            Return "file (" & If(FilePath, "handle") & ")"
        End Function

        Public Overrides Function GetUserValue() As LuaValue
            Return UserValue
        End Function

        Public Overrides Sub SetUserValue(value As LuaValue)
            UserValue = value
        End Sub

        Public Overrides Function RawLength() As Long
            Return 0L
        End Function

        Public Sub EnsureOpen()
            If IsClosed Then Throw LuaError.FromMessage("attempt to use a closed file")
        End Sub
    End Class

End Namespace
