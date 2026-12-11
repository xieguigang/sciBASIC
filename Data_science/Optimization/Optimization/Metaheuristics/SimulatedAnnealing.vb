' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\SimulatedAnnealing.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective
Imports std = System.Math

Namespace Metaheuristics

    ''' <summary>模拟退火（多目标用固定/随机权重标量化 + Pareto存档）。</summary>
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

                If delta <= 0 OrElse ctx.Random.NextDouble() < std.Exp(-delta / std.Max(temperature, 0.000000000001)) Then
                    current = neighbor
                End If

                temperature *= options.CoolingRate
                Call ctx.Record(iteration, ctx.Archive.Front())
            Next

            Return ctx.BuildResult("SA")
        End Function

    End Module

End Namespace
