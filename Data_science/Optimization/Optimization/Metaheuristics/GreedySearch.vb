' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\GreedySearch.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective

Namespace Metaheuristics

    ''' <summary>贪心/迭代位点饱和：每步枚举邻域，取 top-k评估并接受最优改进。</summary>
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

End Namespace
