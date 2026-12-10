' /********************************************************************************/
'  Microsoft.VisualBasic.Optimization
'  Metaheuristics\Metaheuristics.vb
' /********************************************************************************/

Imports System.Linq
Imports System.Threading
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective
Imports std = System.Math

Namespace Metaheuristics

    ''' <summary>算法共享的上下文：搜索空间、缓存目标、预算、存档、历史。</summary>
    Public Class AlgorithmContext(Of T)

        Public ReadOnly Property Space As ISearchSpace(Of T)
        Public ReadOnly Property Objective As CachedObjective(Of T)
        Public ReadOnly Property Key As Func(Of T, String)
        Public ReadOnly Property Budget As EvaluationBudget
        Public ReadOnly Property Random As Random
        Public ReadOnly Property Archive As ParetoArchive(Of T)
        Public ReadOnly Property History As New List(Of IterationHistory)

        ''' <summary>每记录一代后触发；StepwiseOptimizer 用它暂停/恢复后台迭代。</summary>
        Public Property OnIteration As Action(Of IterationHistory)

        Public Sub New(space As ISearchSpace(Of T), objective As IObjectiveFunction(Of T),
                       key As Func(Of T, String), Optional budget As EvaluationBudget = Nothing,
                       Optional seed As Integer = 42)
            Me.Space = space
            Me.Objective = New CachedObjective(Of T)(objective, key)
            Me.Key = key
            Me.Budget = If(budget, New EvaluationBudget())
            Me.Random = New Random(seed)
            Me.Archive = New ParetoArchive(Of T)(key)
        End Sub

        Public Function Evaluate(solution As T) As EvaluatedSolution(Of T)
            If Not Budget.TryConsume() Then Return Nothing

            Dim values As Double() = Objective.Evaluate(solution)

            Dim item As New EvaluatedSolution(Of T) With {
                .Solution = solution,
                .Objectives = values
            }

            Call Archive.Add(item)

            Return item
        End Function

        Public Function EvaluateAll(items As IEnumerable(Of T)) As List(Of EvaluatedSolution(Of T))
            Dim result As New List(Of EvaluatedSolution(Of T))

            For Each solution As T In items
                Dim item As EvaluatedSolution(Of T) = Evaluate(solution)

                If item Is Nothing Then Exit For

                result.Add(item)
            Next

            Return result
        End Function

        Public Sub Record(iteration As Integer, front As EvaluatedSolution(Of T)(),
                          Optional hypervolume As Double = Double.NaN)
            Dim best As Double() = New Double(Objective.Objectives - 1) {}

            For i As Integer = 0 To best.Length - 1
                If front.Length = 0 Then
                    best(i) = Double.NaN
                Else
                    best(i) = front.Select(Function(x) x.Objectives(i)).Min()
                End If
            Next

            Dim item As New IterationHistory With {
                .Iteration = iteration,
                .FrontSize = front.Length,
                .Best = best,
                .FrontHypervolume = hypervolume,
                .Evaluations = Budget.Evaluations,
                .CacheHits = Objective.Hits,
                .Elapsed = Budget.Elapsed
            }

            Call History.Add(item)
            Call OnIteration?.Invoke(item)
        End Sub

        Public Function BuildResult(algorithm As String) As OptimizationResult(Of T)
            Dim front As EvaluatedSolution(Of T)() = Archive.Front()

            Dim best As EvaluatedSolution(Of T) = front _
                .OrderBy(Function(x) x.Objectives.Sum()) _
                .FirstOrDefault()

            Return New OptimizationResult(Of T) With {
                .Algorithm = algorithm,
                .Best = best,
                .ParetoFront = front.ToList(),
                .History = History.ToList(),
                .Evaluations = Budget.Evaluations,
                .CacheHits = Objective.Hits,
                .Elapsed = Budget.Elapsed,
                .Stopped = Budget.Stopped
            }
        End Function

    End Class

    Public Class MOEADOptions
        Public Property PopulationSize As Integer = 15
        Public Property Divisions As Integer = 4
        Public Property NeighborhoodSize As Integer = 3
        Public Property MaxIterations As Integer = 50
        Public Property CrossoverRate As Double = 0.5
        Public Property Rho As Double = 0.001
    End Class

    ''' <summary>MOEA/D：分解为加权 Tchebycheff 子问题，邻域更新。</summary>
    Public Module MOEAD

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), options As MOEADOptions) As OptimizationResult(Of T)
            Dim m As Integer = ctx.Objective.Objectives
            Dim weights As List(Of Double()) = WeightVectors.SimplexLattice(m, options.Divisions)
            Dim size As Integer = std.Min(options.PopulationSize, weights.Count)

            If size <= 0 Then Throw New ArgumentException("MOEA/D 的权重向量为空")

            Dim population(size - 1) As EvaluatedSolution(Of T)
            Dim ideal(m - 1) As Double

            For i As Integer = 0 To m - 1
                ideal(i) = Double.MaxValue
            Next

            For i As Integer = 0 To size - 1
                population(i) = ctx.Evaluate(ctx.Space.Sample(ctx.Random))
                Call updateIdeal(ideal, population(i).Objectives)
            Next

            Dim neighborhoods As Integer()() = New Integer(size - 1)() {}
            Dim neighborCount As Integer = std.Max(2, std.Min(options.NeighborhoodSize, size))

            For i As Integer = 0 To size - 1
                neighborhoods(i) = Enumerable.Range(0, size) _
                    .OrderBy(Function(j) distance(weights(i), weights(j))) _
                    .Take(neighborCount) _
                    .ToArray()
            Next

            For iteration As Integer = 1 To options.MaxIterations
                If ctx.Budget.Stopped Then Exit For

                For i As Integer = 0 To size - 1
                    Dim a As Integer = neighborhoods(i)(ctx.Random.Next(neighborhoods(i).Length))
                    Dim b As Integer = neighborhoods(i)(ctx.Random.Next(neighborhoods(i).Length))
                    Dim child As T

                    If ctx.Random.NextDouble() < options.CrossoverRate Then
                        Dim children As T() = ctx.Space.Crossover(population(a).Solution, population(b).Solution, ctx.Random).ToArray()

                        If children.Length = 0 Then
                            child = ctx.Space.Mutate(population(i).Solution, ctx.Random)
                        Else
                            child = ctx.Space.Mutate(children(ctx.Random.Next(children.Length)), ctx.Random)
                        End If
                    Else
                        child = ctx.Space.Mutate(population(i).Solution, ctx.Random)
                    End If

                    Dim candidate As EvaluatedSolution(Of T) = ctx.Evaluate(child)

                    If candidate Is Nothing Then Exit For

                    Call updateIdeal(ideal, candidate.Objectives)

                    For Each j As Integer In neighborhoods(i)
                        Dim current As Double = Scalarization.AugmentedTchebycheff(population(j).Objectives, weights(j), ideal, options.Rho)
                        Dim nextValue As Double = Scalarization.AugmentedTchebycheff(candidate.Objectives, weights(j), ideal, options.Rho)

                        If nextValue < current Then population(j) = candidate
                    Next
                Next

                Call ctx.Record(iteration, ctx.Archive.Front())
            Next

            Return ctx.BuildResult("MOEAD")
        End Function

        Private Sub updateIdeal(ideal As Double(), objectives As Double())
            For i As Integer = 0 To ideal.Length - 1
                If objectives(i) < ideal(i) Then ideal(i) = objectives(i)
            Next
        End Sub

        Private Function distance(a As Double(), b As Double()) As Double
            Dim sum As Double = 0

            For i As Integer = 0 To a.Length - 1
                Dim d As Double = a(i) - b(i)
                sum += d * d
            Next

            Return sum
        End Function

    End Module

    Public Class SPEA2Options
        Public Property PopulationSize As Integer = 20
        Public Property ArchiveSize As Integer = 20
        Public Property MaxIterations As Integer = 50
        Public Property KNeighbors As Integer = 1
    End Class

    ''' <summary>SPEA2：强度/原始适应度 + kNN 密度 + 外部存档截断。</summary>
    Public Module SPEA2

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), options As SPEA2Options) As OptimizationResult(Of T)
            Dim population As List(Of EvaluatedSolution(Of T)) = ctx.EvaluateAll(
                Enumerable.Range(0, options.PopulationSize).Select(Function(i) ctx.Space.Sample(ctx.Random)))

            For iteration As Integer = 1 To options.MaxIterations
                If ctx.Budget.Stopped Then Exit For

                Dim combined As List(Of EvaluatedSolution(Of T)) = population _
                    .Concat(ctx.Archive.Front()) _
                    .GroupBy(Function(x) ctx.Key(x.Solution)) _
                    .Select(Function(g) g.First()) _
                    .ToList()

                Dim archive As List(Of EvaluatedSolution(Of T)) = selectArchive(combined, options, ctx)

                Call ctx.Record(iteration, archive.ToArray())

                Dim offspring As New List(Of EvaluatedSolution(Of T))

                For i As Integer = 1 To options.PopulationSize
                    Dim a As EvaluatedSolution(Of T) = tournament(archive, ctx.Random)
                    Dim b As EvaluatedSolution(Of T) = tournament(archive, ctx.Random)
                    Dim child As T = ctx.Space.Mutate(a.Solution, ctx.Random)

                    If ctx.Random.NextDouble() < 0.5 Then
                        Dim children As T() = ctx.Space.Crossover(a.Solution, b.Solution, ctx.Random).ToArray()

                        If children.Length > 0 Then child = children(ctx.Random.Next(children.Length))
                    End If

                    Dim item As EvaluatedSolution(Of T) = ctx.Evaluate(child)

                    If item Is Nothing Then Exit For

                    Call offspring.Add(item)
                Next

                population = offspring
            Next

            Return ctx.BuildResult("SPEA2")
        End Function

        Private Function selectArchive(Of T)(combined As List(Of EvaluatedSolution(Of T)),
                                              options As SPEA2Options,
                                              ctx As AlgorithmContext(Of T)) As List(Of EvaluatedSolution(Of T))
            Dim n As Integer = combined.Count
            Dim strength(n - 1) As Integer
            Dim raw(n - 1) As Double
            Dim density(n - 1) As Double

            For i As Integer = 0 To n - 1
                For j As Integer = 0 To n - 1
                    If i <> j AndAlso combined(i).Objectives.Dominates(combined(j).Objectives) Then
                        strength(i) += 1
                    End If
                Next
            Next

            For i As Integer = 0 To n - 1
                For j As Integer = 0 To n - 1
                    If i <> j AndAlso combined(j).Objectives.Dominates(combined(i).Objectives) Then
                        raw(i) += strength(j)
                    End If
                Next
            Next

            For i As Integer = 0 To n - 1
                Dim distances As Double() = Enumerable.Range(0, n) _
                    .Where(Function(j) j <> i) _
                    .Select(Function(j) euclidean(combined(i).Objectives, combined(j).Objectives)) _
                    .OrderBy(Function(d) d) _
                    .ToArray()

                Dim k As Integer = std.Min(options.KNeighbors, distances.Length - 1)
                density(i) = 1.0 / (distances(k) + 2.0)
            Next

            Dim ranked As Integer() = Enumerable.Range(0, n) _
                .OrderBy(Function(i) raw(i) + density(i)) _
                .ToArray()

            Dim result As List(Of EvaluatedSolution(Of T)) = ranked _
                .Take(options.ArchiveSize) _
                .Select(Function(i) combined(i)) _
                .ToList()

            While result.Count > options.ArchiveSize
                Dim removeIndex As Integer = 0
                Dim minDistance As Double = Double.MaxValue

                For i As Integer = 0 To result.Count - 1
                    Dim nearest As Double = Double.MaxValue

                    For j As Integer = 0 To result.Count - 1
                        If i = j Then Continue For

                        Dim d As Double = euclidean(result(i).Objectives, result(j).Objectives)

                        If d < nearest Then nearest = d
                    Next

                    If nearest < minDistance Then
                        minDistance = nearest
                        removeIndex = i
                    End If
                Next

                Call result.RemoveAt(removeIndex)
            End While

            For Each item As EvaluatedSolution(Of T) In result
                Call ctx.Archive.Add(item)
            Next

            Return result
        End Function

        Private Function tournament(Of T)(items As List(Of EvaluatedSolution(Of T)), rnd As Random) As EvaluatedSolution(Of T)
            Dim a As EvaluatedSolution(Of T) = items(rnd.Next(items.Count))
            Dim b As EvaluatedSolution(Of T) = items(rnd.Next(items.Count))

            If a.Objectives.Dominates(b.Objectives) Then Return a
            If b.Objectives.Dominates(a.Objectives) Then Return b

            Return If(rnd.NextDouble() < 0.5, a, b)
        End Function

        Private Function euclidean(a As Double(), b As Double()) As Double
            Dim sum As Double = 0

            For i As Integer = 0 To a.Length - 1
                Dim d As Double = a(i) - b(i)
                sum += d * d
            Next

            Return std.Sqrt(sum)
        End Function

    End Module

    Public Class SMSEMOAOptions
        Public Property PopulationSize As Integer = 20
        Public Property MaxIterations As Integer = 100
        Public Property HypervolumeSamples As Integer = 1024
        Public Property ReferencePoint As Double()
    End Class

    ''' <summary>SMS-EMOA：稳态 (μ+1)，按超体积贡献淘汰。</summary>
    Public Module SMSEMOA

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), options As SMSEMOAOptions) As OptimizationResult(Of T)
            Dim population As List(Of EvaluatedSolution(Of T)) = ctx.EvaluateAll(
                Enumerable.Range(0, options.PopulationSize).Select(Function(i) ctx.Space.Sample(ctx.Random)))

            For iteration As Integer = 1 To options.MaxIterations
                If ctx.Budget.Stopped Then Exit For

                Dim parent As EvaluatedSolution(Of T) = population(ctx.Random.Next(population.Count))
                Dim child As T = ctx.Space.Mutate(parent.Solution, ctx.Random)

                If ctx.Random.NextDouble() < 0.5 Then
                    Dim other As EvaluatedSolution(Of T) = population(ctx.Random.Next(population.Count))
                    Dim children As T() = ctx.Space.Crossover(parent.Solution, other.Solution, ctx.Random).ToArray()

                    If children.Length > 0 Then child = children(ctx.Random.Next(children.Length))
                End If

                Dim candidate As EvaluatedSolution(Of T) = ctx.Evaluate(child)

                If candidate Is Nothing Then Exit For

                population.Add(candidate)
                population = selectNext(population, options, ctx)
                Call ctx.Record(iteration, population.ToArray())
            Next

            Return ctx.BuildResult("SMSEMOA")
        End Function

        Private Function selectNext(Of T)(population As List(Of EvaluatedSolution(Of T)),
                                          options As SMSEMOAOptions,
                                          ctx As AlgorithmContext(Of T)) As List(Of EvaluatedSolution(Of T))
            Dim objectives As Double()() = population.Select(Function(x) x.Objectives).ToArray()
            Dim fronts As List(Of Integer()) = ParetoSorting.FastNonDominatedSort(objectives)
            Dim worstFront As Integer() = fronts(fronts.Count - 1)
            Dim reference As Double() = If(options.ReferencePoint, referenceOf(objectives))
            Dim points As Double()() = worstFront.Select(Function(i) objectives(i)).ToArray()
            Dim contributions(worstFront.Length - 1) As Double

            For i As Integer = 0 To worstFront.Length - 1
                contributions(i) = Hypervolume.Contribution(points, i, reference,
                    options.HypervolumeSamples, ctx.Random.Next())
            Next

            Dim remove As Integer = Array.IndexOf(contributions, contributions.Min())

            Call population.RemoveAt(worstFront(remove))

            Return population
        End Function

        Private Function referenceOf(points As Double()()) As Double()
            Dim m As Integer = points(0).Length
            Dim reference(m - 1) As Double

            For i As Integer = 0 To m - 1
                Dim max As Double = points.Select(Function(p) p(i)).Max()
                Dim min As Double = points.Select(Function(p) p(i)).Min()
                Dim margin As Double = If(max - min <= 0, 1.0, (max - min) * 0.1)

                reference(i) = max + margin
            Next

            Return reference
        End Function

    End Module

    Public Class SAOptions
        Public Property Iterations As Integer = 200
        Public Property InitialTemperature As Double = 1.0
        Public Property CoolingRate As Double = 0.995
        Public Property Weights As Double()
    End Class

    ''' <summary>模拟退火（多目标用固定/随机权重标量化 + Pareto 存档）。</summary>
    Public Module SimulatedAnnealing

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), options As SAOptions) As OptimizationResult(Of T)
            Dim weights As Double() = options.Weights

            If weights Is Nothing Then
                weights = Enumerable.Repeat(1.0 / ctx.Objective.Objectives, ctx.Objective.Objectives).ToArray()
            End If

            Dim current As EvaluatedSolution(Of T) = ctx.Evaluate(ctx.Space.Sample(ctx.Random))

            If current Is Nothing Then Return ctx.BuildResult("SA")

            Dim temperature As Double = options.InitialTemperature

            For iteration As Integer = 1 To options.Iterations
                If ctx.Budget.Stopped Then Exit For

                Dim neighbor As EvaluatedSolution(Of T) = ctx.Evaluate(ctx.Space.Mutate(current.Solution, ctx.Random))

                If neighbor Is Nothing Then Exit For

                Dim delta As Double = Scalarization.WeightedSum(neighbor.Objectives, weights) -
                                      Scalarization.WeightedSum(current.Objectives, weights)

                If delta <= 0 OrElse ctx.Random.NextDouble() < std.Exp(-delta / std.Max(temperature, 1.0E-12)) Then
                    current = neighbor
                End If

                temperature *= options.CoolingRate
                Call ctx.Record(iteration, ctx.Archive.Front())
            Next

            Return ctx.BuildResult("SA")
        End Function

    End Module

    Public Class TabuOptions
        Public Property Iterations As Integer = 100
        Public Property Tenure As Integer = 10
        Public Property CandidateCount As Integer = 20
        Public Property Weights As Double()
    End Class

    ''' <summary>禁忌搜索：邻域最优移动 + 禁忌任期 + 藐视准则。</summary>
    Public Module TabuSearch

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), options As TabuOptions) As OptimizationResult(Of T)
            Dim weights As Double() = options.Weights

            If weights Is Nothing Then
                weights = Enumerable.Repeat(1.0 / ctx.Objective.Objectives, ctx.Objective.Objectives).ToArray()
            End If

            Dim current As EvaluatedSolution(Of T) = ctx.Evaluate(ctx.Space.Sample(ctx.Random))

            If current Is Nothing Then Return ctx.BuildResult("TABU")

            Dim best As EvaluatedSolution(Of T) = current
            Dim tabu As New Queue(Of String)

            For iteration As Integer = 1 To options.Iterations
                If ctx.Budget.Stopped Then Exit For

                Dim candidates As List(Of EvaluatedSolution(Of T)) = ctx.EvaluateAll(
                    ctx.Space.Neighbors(current.Solution, ctx.Random).Take(options.CandidateCount))

                If candidates.Count = 0 Then Exit For

                Dim choice As EvaluatedSolution(Of T) = Nothing
                Dim choiceValue As Double = Double.MaxValue

                For Each candidate As EvaluatedSolution(Of T) In candidates
                    Dim id As String = ctx.Key(candidate.Solution)
                    Dim value As Double = Scalarization.WeightedSum(candidate.Objectives, weights)
                    Dim aspiration As Boolean = Scalarization.WeightedSum(best.Objectives, weights) > value

                    If tabu.Contains(id) AndAlso Not aspiration Then Continue For

                    If value < choiceValue Then
                        choiceValue = value
                        choice = candidate
                    End If
                Next

                If choice Is Nothing Then
                    choice = candidates.OrderBy(Function(x) Scalarization.WeightedSum(x.Objectives, weights)).First()
                End If

                current = choice

                If Scalarization.WeightedSum(current.Objectives, weights) <
                   Scalarization.WeightedSum(best.Objectives, weights) Then
                    best = current
                End If

                Call tabu.Enqueue(ctx.Key(choice.Solution))

                While tabu.Count > options.Tenure
                    Call tabu.Dequeue()
                End While

                Call ctx.Record(iteration, ctx.Archive.Front())
            Next

            Return ctx.BuildResult("TABU")
        End Function

    End Module

    Public Class BeamOptions(Of T)
        Public Property BeamWidth As Integer = 8
        Public Property MaxDepth As Integer = 3
        Public Property ExpansionLimit As Integer = 32
        Public Property Weights As Double()
        Public Property PreliminaryScorer As Func(Of T, Double)
    End Class

    ''' <summary>Beam search：逐突变深度扩展，代理/标量剪枝。</summary>
    Public Module BeamSearch

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), options As BeamOptions(Of T)) As OptimizationResult(Of T)
            Dim weights As Double() = options.Weights

            If weights Is Nothing Then
                weights = Enumerable.Repeat(1.0 / ctx.Objective.Objectives, ctx.Objective.Objectives).ToArray()
            End If

            Dim root As EvaluatedSolution(Of T) = ctx.Evaluate(ctx.Space.Sample(ctx.Random))

            If root Is Nothing Then Return ctx.BuildResult("BEAM")

            Dim beam As New List(Of EvaluatedSolution(Of T)) From {root}

            For depth As Integer = 1 To options.MaxDepth
                If ctx.Budget.Stopped Then Exit For

                Dim candidates As New List(Of T)

                For Each item As EvaluatedSolution(Of T) In beam
                    For Each neighbor As T In ctx.Space.Neighbors(item.Solution, ctx.Random)
                        Call candidates.Add(neighbor)
                    Next
                Next

                If options.PreliminaryScorer IsNot Nothing Then
                    candidates = candidates _
                        .OrderBy(Function(x) options.PreliminaryScorer(x)) _
                        .Take(options.ExpansionLimit) _
                        .ToList()
                Else
                    candidates = candidates.Take(options.ExpansionLimit).ToList()
                End If

                Dim evaluated As List(Of EvaluatedSolution(Of T)) = ctx.EvaluateAll(candidates)

                If evaluated.Count = 0 Then Exit For

                beam = evaluated _
                    .OrderBy(Function(x) Scalarization.WeightedSum(x.Objectives, weights)) _
                    .Take(options.BeamWidth) _
                    .ToList()

                Call ctx.Record(depth, ctx.Archive.Front())
            Next

            Return ctx.BuildResult("BEAM")
        End Function

    End Module

    Public Class GreedyOptions(Of T)
        Public Property MaxSteps As Integer = 3
        Public Property TopK As Integer = 8
        Public Property Weights As Double()
        Public Property PreliminaryScorer As Func(Of T, Double)
    End Class

    ''' <summary>贪心/迭代位点饱和：每步枚举邻域，取 top-k 评估并接受最优改进。</summary>
    Public Module GreedySearch

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), options As GreedyOptions(Of T)) As OptimizationResult(Of T)
            Dim weights As Double() = options.Weights

            If weights Is Nothing Then
                weights = Enumerable.Repeat(1.0 / ctx.Objective.Objectives, ctx.Objective.Objectives).ToArray()
            End If

            Dim current As EvaluatedSolution(Of T) = ctx.Evaluate(ctx.Space.Sample(ctx.Random))

            If current Is Nothing Then Return ctx.BuildResult("SSM")

            For iteration As Integer = 1 To options.MaxSteps
                If ctx.Budget.Stopped Then Exit For

                Dim neighbors As List(Of T) = ctx.Space.EnumerateNeighborhood(current.Solution).ToList()

                If options.PreliminaryScorer IsNot Nothing Then
                    neighbors = neighbors _
                        .OrderBy(Function(x) options.PreliminaryScorer(x)) _
                        .Take(options.TopK) _
                        .ToList()
                Else
                    neighbors = neighbors.Take(options.TopK).ToList()
                End If

                Dim evaluated As List(Of EvaluatedSolution(Of T)) = ctx.EvaluateAll(neighbors)

                If evaluated.Count = 0 Then Exit For

                Dim best As EvaluatedSolution(Of T) = evaluated _
                    .OrderBy(Function(x) Scalarization.WeightedSum(x.Objectives, weights)) _
                    .First()

                If Scalarization.WeightedSum(best.Objectives, weights) >=
                   Scalarization.WeightedSum(current.Objectives, weights) Then
                    Exit For
                End If

                current = best
                Call ctx.Record(iteration, ctx.Archive.Front())
            Next

            Return ctx.BuildResult("SSM")
        End Function

    End Module

    ''' <summary>
    ''' 用暂停/恢复信号把任意“按代 Record”的算法包装为逐代可推进的优化器。
    ''' </summary>
    ''' <remarks>
    ''' 调用顺序必须是 <c>Step()</c> 后跟 <c>Result()</c>：Step 在算法记录下一代后暂停，
    ''' Result 读取当前存档并恢复后台线程，从而避免读写竞争。
    ''' </remarks>
    Public Class StepwiseOptimizer(Of T) : Implements IIterativeOptimizer(Of T)

        Private ReadOnly _ctx As AlgorithmContext(Of T)
        Private ReadOnly _name As String
        Private ReadOnly _worker As Thread
        Private ReadOnly _paused As New SemaphoreSlim(0)
        Private ReadOnly _resume As New SemaphoreSlim(0)

        Private _started As Boolean
        Private _done As Boolean
        Private _exception As Exception

        Public Sub New(ctx As AlgorithmContext(Of T), name As String, run As Action)
            _ctx = ctx
            _name = name

            _ctx.OnIteration = Sub(item)
                                    _paused.Release()
                                    _resume.Wait()
                                End Sub

            _worker = New Thread(
                Sub()
                    Try
                        Call run()
                    Catch ex As Exception
                        _exception = ex
                    Finally
                        _done = True
                        _paused.Release()
                    End Try
                End Sub) With {.IsBackground = True}
        End Sub

        Public ReadOnly Property Done As Boolean Implements IIterativeOptimizer(Of T).Done
            Get
                Return _done
            End Get
        End Property

        Public Function AdvanceOne() As Boolean Implements IIterativeOptimizer(Of T).AdvanceOne
            If _exception IsNot Nothing Then Throw _exception

            If Not _started Then
                _started = True
                _worker.Start()
            End If

            If _done Then Return False

            _paused.Wait()

            If _exception IsNot Nothing Then Throw _exception
            If _done Then Return False

            Return True
        End Function

        Public Function Result() As OptimizationResult(Of T) Implements IIterativeOptimizer(Of T).Result
            Dim snapshot As OptimizationResult(Of T) = _ctx.BuildResult(_name)

            If Not _done Then _resume.Release()

            Return snapshot
        End Function

    End Class

End Namespace
