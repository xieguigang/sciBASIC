' /********************************************************************************/
'  Microsoft.VisualBasic.Optimization
'  Core\OptimizationCore.vb
' /********************************************************************************/

Imports System.Diagnostics

Namespace Core

    ''' <summary>离散/连续解的搜索空间抽象。</summary>
    Public Interface ISearchSpace(Of T)

        Function Sample(rnd As Random) As T

        Function Mutate(solution As T, rnd As Random) As T

        Function Crossover(a As T, b As T, rnd As Random) As IEnumerable(Of T)

        ''' <summary>随机邻域（SA/Tabu 用）。</summary>
        Function Neighbors(solution As T, rnd As Random) As IEnumerable(Of T)

        ''' <summary>完整邻域枚举（Beam/SSM 用）；实现方可以限制上限。</summary>
        Function EnumerateNeighborhood(solution As T) As IEnumerable(Of T)

    End Interface

    ''' <summary>目标向量求值接口；全部按最小化处理。</summary>
    Public Interface IObjectiveFunction(Of T)

        ReadOnly Property Objectives As Integer

        Function Evaluate(solution As T) As Double()

    End Interface

    ''' <summary>可逐代推进的优化器。</summary>
    Public Interface IIterativeOptimizer(Of T)

        ReadOnly Property Done As Boolean

        ''' <summary>推进一代；返回 False 表示已完成。</summary>
        Function AdvanceOne() As Boolean

        ''' <summary>读取当前结果；调用后允许后台继续推进。</summary>
        Function Result() As OptimizationResult(Of T)

    End Interface

    ''' <summary>一次已评估的解。</summary>
    Public Class EvaluatedSolution(Of T)

        Public Property Solution As T
        Public Property Objectives As Double()
        Public Property Rank As Integer = -1
        Public Property Crowding As Double = Double.NaN
        Public Property HypervolumeContribution As Double = Double.NaN

    End Class

    ''' <summary>一次迭代的摘要。</summary>
    Public Class IterationHistory

        Public Property Iteration As Integer
        Public Property FrontSize As Integer

        ''' <summary>前沿中各目标的最优值（最小化）。</summary>
        Public Property Best As Double() = New Double() {}

        Public Property FrontHypervolume As Double = Double.NaN
        Public Property Evaluations As Long
        Public Property CacheHits As Long
        Public Property Elapsed As Double

    End Class

    ''' <summary>优化结果。</summary>
    Public Class OptimizationResult(Of T)

        Public Property Algorithm As String
        Public Property Best As EvaluatedSolution(Of T)
        Public Property ParetoFront As New List(Of EvaluatedSolution(Of T))
        Public Property History As New List(Of IterationHistory)

        Public Property Evaluations As Long
        Public Property CacheHits As Long
        Public Property Elapsed As Double
        Public Property Stopped As Boolean

    End Class

    ''' <summary>评估预算/停止控制。</summary>
    Public Class EvaluationBudget

        Private ReadOnly _watch As Stopwatch = Stopwatch.StartNew()
        Private _stopped As Boolean

        Public Property MaxEvaluations As Integer

        Public ReadOnly Property Evaluations As Long
            Get
                Return _count
            End Get
        End Property

        Public ReadOnly Property Elapsed As Double
            Get
                Return _watch.Elapsed.TotalSeconds
            End Get
        End Property

        Public ReadOnly Property Stopped As Boolean
            Get
                Return _stopped
            End Get
        End Property

        Public Sub New(Optional maxEvaluations As Integer = Integer.MaxValue)
            Me.MaxEvaluations = maxEvaluations
        End Sub

        Public Function TryConsume() As Boolean
            If _stopped OrElse Evaluations >= MaxEvaluations Then Return False

            _count += 1

            Return True
        End Function

        Public Sub RequestStop()
            _stopped = True
        End Sub

        Private _count As Long

    End Class

    ''' <summary>带缓存的求值包装器，按调用方提供的 key 去重。</summary>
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
