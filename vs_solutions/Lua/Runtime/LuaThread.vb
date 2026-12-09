Imports System.Threading

Namespace Runtime

    ''' <summary>
    ''' A Lua coroutine. Each coroutine owns a dedicated worker thread so that a yield can
    ''' suspend an arbitrary Lua call stack while preserving its local variables and frames.
    ''' </summary>
    Public NotInheritable Class LuaThread
        <ThreadStatic> Private Shared CurrentThreadValue As LuaThread

        Private ReadOnly m_request As New AutoResetEvent(False)
        Private ReadOnly m_response As New AutoResetEvent(False)
        Private ReadOnly m_worker As Thread
        Private ReadOnly m_call As Func(Of LuaState, LuaValue(), LuaValue())

        Private m_args As LuaValue()
        Private m_result As LuaValue()
        Private m_failed As Boolean
        Private m_closed As Boolean
        Private m_status As String

        Public ReadOnly Property State As LuaState
        Public ReadOnly Property FunctionValue As LuaValue

        Public Property StatusValue As String
            Get
                Return m_status
            End Get
            Private Set(value As String)
                m_status = value
            End Set
        End Property

        Public Shared ReadOnly Property Current As LuaThread
            Get
                Return CurrentThreadValue
            End Get
        End Property

        Public Sub New(parent As LuaState, functionValue As LuaValue,
                       Optional invoke As Func(Of LuaState, LuaValue(), LuaValue()) = Nothing)
            If functionValue.Kind <> LuaValueKind.FunctionValue Then
                Throw New ArgumentException("coroutine expects a function", NameOf(functionValue))
            End If

            Me.FunctionValue = functionValue
            Me.State = New LuaState(parent.IO) With {
                .BaseDirectory = parent.BaseDirectory
            }
            Me.State.Globals = parent.Globals
            Me.State.Registry = parent.Registry
            For Each path In parent.SearchPaths
                Me.State.AddSearchPath(path)
            Next
            If parent.ResolveAssembly IsNot Nothing Then Me.State.ResolveAssembly = parent.ResolveAssembly

            m_call = invoke
            StatusValue = "suspended"
            m_worker = New Thread(AddressOf RunLoop)
            m_worker.IsBackground = True
            m_worker.Start()
        End Sub

        Public Function ResumeCoroutine(arguments As LuaValue()) As Boolean
            SyncLock Me
                If StatusValue = "dead" Then
                    m_result = New LuaValue() {LuaValue.FromString("cannot resume dead coroutine")}
                    m_failed = True
                    Return False
                End If

                m_args = If(arguments, Array.Empty(Of LuaValue)())
                StatusValue = "running"
                m_request.Set()
                m_response.WaitOne()

                If StatusValue = "dead" AndAlso m_failed Then Return False
                Return True
            End SyncLock
        End Function

        Public Function Result() As LuaValue()
            Return m_result
        End Function

        ''' <summary>Called by the coroutine.yield native function.</summary>
        Public Function YieldValues(values As LuaValue()) As LuaValue()
            Dim current = CurrentThreadValue
            If current Is Nothing Then Throw LuaError.FromMessage("attempt to yield from outside a coroutine")
            If Not current Is Me Then Throw LuaError.FromMessage("attempt to yield across a coroutine boundary")

            m_result = If(values, Array.Empty(Of LuaValue)())
            m_failed = False
            StatusValue = "suspended"
            m_response.Set()
            m_request.WaitOne()

            If m_closed Then Throw LuaError.FromMessage("coroutine was closed")
            Return m_args
        End Function

        Public Sub [Close]()
            SyncLock Me
                If StatusValue = "dead" Then Return
                m_closed = True
                m_args = Array.Empty(Of LuaValue)()
                m_status = "dead"
                m_request.Set()
            End SyncLock
        End Sub

        Private Sub RunLoop()
            CurrentThreadValue = Me
            State.CurrentThread = Me
            State.IsYieldable = True

            Do
                m_request.WaitOne()
                If m_closed Then Exit Do

                Try
                    Dim result As LuaValue() = Nothing
                    If m_call IsNot Nothing Then
                        result = m_call(State, m_args)
                    Else
                        result = FunctionValue.AsCallable.Invoke(State, m_args)
                    End If
                    m_result = If(result, Array.Empty(Of LuaValue)())
                    m_failed = False
                Catch ex As LuaError
                    m_result = New LuaValue() {ex.Value}
                    m_failed = True
                Catch ex As Exception
                    m_result = New LuaValue() {LuaValue.FromString(ex.Message)}
                    m_failed = True
                End Try

                m_status = "dead"
                m_response.Set()
                Exit Do
            Loop

            CurrentThreadValue = Nothing
        End Sub
    End Class

End Namespace
