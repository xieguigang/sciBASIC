Option Strict On
Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Language
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Runtime.Interop
Imports Microsoft.VisualBasic.ApplicationServices.VM.Lua.Runtime.Libs

Namespace Runtime

    ''' <summary>Entry point for loading and running Lua 5.4 chunks.</summary>
    Public NotInheritable Class Interpreter
        Private ReadOnly m_state As LuaState

        Public Sub New(Optional io As LuaIO = Nothing)
            m_state = New LuaState(io)
            m_state.AddSearchPath(System.IO.Path.Combine(m_state.BaseDirectory, "?.lua"))
            m_state.AddSearchPath(System.IO.Path.Combine(m_state.BaseDirectory, "?", "init.lua"))

            BaseLib.Install(m_state)
            CoroutineLib.Install(m_state)
            StringLib.Install(m_state)
            TableLib.Install(m_state)
            MathLib.Install(m_state)
            Utf8Lib.Install(m_state)
            IOLib.Install(m_state)
            OSLib.Install(m_state)
            PackageLib.Install(m_state)
            DebugLib.Install(m_state)

            LuaInterop.Install(Me)
        End Sub

        Public ReadOnly Property State As LuaState
            Get
                Return m_state
            End Get
        End Property

        Public Function Load(source As String, Optional chunkName As String = "[string]") As LuaValue
            Dim chunk = Parse(source, chunkName)
            Return LuaValue.FromCallable(New LuaClosure(chunk, m_state.Globals, chunkName))
        End Function

        Public Function Evaluate(source As String, Optional chunkName As String = "[string]") As LuaValue()
            Dim chunk = Parse(source, chunkName)
            Return Evaluator.RunChunk(chunk, m_state, m_state.Globals, Array.Empty(Of LuaValue)(), chunkName)
        End Function

        Public Sub Run(source As String, Optional chunkName As String = "[string]")
            Call Evaluate(source, chunkName)
        End Sub

        Public Function DoFile(path As String) As LuaValue()
            Dim fullPath = path
            If Not System.IO.Path.IsPathRooted(fullPath) Then fullPath = System.IO.Path.Combine(m_state.BaseDirectory, path)
            Dim source = File.ReadAllText(fullPath)
            Return Evaluate(source, "@" & path)
        End Function

        Public Sub SetGlobal(name As String, value As LuaValue)
            m_state.Globals.RawSet(LuaValue.FromString(name), value)
        End Sub

        Public Function GetGlobal(name As String) As LuaValue
            Return m_state.Globals.RawGet(LuaValue.FromString(name))
        End Function

        Public Sub Register(name As String, value As Object)
            SetGlobal(name, LuaInterop.Wrap(m_state, value))
        End Sub

        Private Shared Function Parse(source As String, chunkName As String) As AST.Chunk
            Try
                Return Parser.Parse(source, chunkName)
            Catch ex As LuaError
                Throw
            Catch ex As Exception
                Dim errorValue = LuaValue.FromString("syntax error: " & ex.Message)
                Dim luaError As New LuaError(errorValue, ex.Message, ex)
                luaError.Traceback = ex.ToString()
                Throw luaError
            End Try
        End Function
    End Class

End Namespace
