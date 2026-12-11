' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\TabuSearch.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective

Namespace Metaheuristics

    ''' <summary>禁忌搜索：邻域最优移动 +禁忌任期 +藐视准则。</summary>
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

End Namespace
