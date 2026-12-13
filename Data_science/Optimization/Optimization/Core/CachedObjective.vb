' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Core\CachedObjective.vb
' /********************************************************************************/

Namespace Core

    ''' <summary>带缓存的求值包装器，按调用方提供的 key去重。</summary>
    Public Class CachedObjective(Of T) : Implements IObjectiveFunction(Of T)

        Private ReadOnly _inner As IObjectiveFunction(Of T)
        Private ReadOnly _key As Func(Of T, String)
        Private ReadOnly _cache As New Dictionary(Of String, Double())
        Private ReadOnly _sync As New Object()

        Private _requests As Long
        Private _hits As Long

        Public ReadOnly Property Requests As Long
            Get
                Return _requests
            End Get
        End Property

        Public ReadOnly Property Hits As Long
            Get
                Return _hits
            End Get
        End Property

        Public ReadOnly Property Misses As Long
            Get
                Return _requests - _hits
            End Get
        End Property

        Public Sub New(inner As IObjectiveFunction(Of T), key As Func(Of T, String))
            If inner Is Nothing Then Throw New ArgumentNullException(NameOf(inner))
            If key Is Nothing Then Throw New ArgumentNullException(NameOf(key))

            _inner = inner
            _key = key
        End Sub

        Public ReadOnly Property Objectives As Integer Implements IObjectiveFunction(Of T).Objectives
            Get
                Return _inner.Objectives
            End Get
        End Property

        Public Function Evaluate(solution As T) As Double() Implements IObjectiveFunction(Of T).Evaluate
            Dim id As String = _key(solution)

            _requests += 1

            SyncLock _sync
                Dim cached As Double() = Nothing

                If _cache.TryGetValue(id, cached) Then
                    _hits += 1
                    Return DirectCast(cached.Clone, Double())
                End If
            End SyncLock

            Dim value As Double() = _inner.Evaluate(solution)
            Dim copy As Double() = DirectCast(value.Clone, Double())

            SyncLock _sync
                _cache(id) = copy
            End SyncLock

            Return DirectCast(copy.Clone, Double())
        End Function

        Public Sub Clear()
            SyncLock _sync
                _cache.Clear()
            End SyncLock
        End Sub

    End Class

End Namespace
