Imports System.Collections.Generic
Imports System.IO

Namespace Runtime

    ''' <summary>The shared state of one interpreter instance.</summary>
    Public NotInheritable Class LuaState
        Public Property Globals As LuaTable
        Public Property Registry As LuaTable
        Public ReadOnly Property SearchPaths As List(Of String)
        Public ReadOnly Property CallStack As List(Of LuaCallFrame)
        Public Property IO As LuaIO
        Public Property BaseDirectory As String
        Public Property CurrentThread As LuaThread
        Public Property IsYieldable As Boolean

        ''' <summary>Host callback used by package.loadlib and CLR assembly resolution.</summary>
        Public Property ResolveAssembly As Func(Of String, Object)

        ''' <summary>
        ''' The shared metatable of every string value (<c>__index = string</c>), installed by the
        ''' string library. Lua keeps the same slot in its registry, which is what makes the
        ''' <c>s:upper()</c> method syntax work.
        ''' </summary>
        Public Property StringMetatable As LuaTable

        Public Sub New(Optional io As LuaIO = Nothing)
            Me.Globals = New LuaTable()
            Me.Registry = New LuaTable()
            Me.SearchPaths = New List(Of String)()
            Me.CallStack = New List(Of LuaCallFrame)()
            Me.IO = If(io, LuaIO.Default())
            Me.BaseDirectory = AppContext.BaseDirectory
        End Sub

        Public Sub AddSearchPath(path As String)
            If Not String.IsNullOrEmpty(path) AndAlso Not SearchPaths.Contains(path) Then
                SearchPaths.Add(path)
            End If
        End Sub

        Public Sub PushFrame(name As String, source As String, Optional line As Integer = 0)
            CallStack.Add(New LuaCallFrame(name, source, line))
        End Sub

        Public Sub PopFrame()
            If CallStack.Count > 0 Then CallStack.RemoveAt(CallStack.Count - 1)
        End Sub
    End Class

End Namespace
