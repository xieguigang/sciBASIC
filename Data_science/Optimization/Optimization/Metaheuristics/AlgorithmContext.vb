' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\AlgorithmContext.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective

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

        ''' <summary>每记录一代后触发；StepwiseOptimizer用它暂停/恢复后台迭代。</summary>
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

End Namespace
