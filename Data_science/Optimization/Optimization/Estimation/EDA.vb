' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Estimation\EDA.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.Metaheuristics
Imports Microsoft.VisualBasic.Optimization.MultiObjective

Namespace Estimation

    ''' <summary>分布估计算法：拟合精英分布 →采样 →选择。</summary>
    Public Module EDA

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), model As IDistributionModel(Of T),
                                 options As EDAOptions) As OptimizationResult(Of T)
            Dim weights As Double() = options.Weights

            If weights Is Nothing Then
                weights = Enumerable.Repeat(1.0 / ctx.Objective.Objectives, ctx.Objective.Objectives).ToArray()
            End If

            Dim population As List(Of EvaluatedSolution(Of T)) = ctx.EvaluateAll(
                model.Sample(ctx.Random, options.PopulationSize))

            If population.Count = 0 Then Return ctx.BuildResult("EDA")

            For iteration As Integer = 1 To options.MaxIterations
                If ctx.Budget.Stopped Then Exit For

                Dim elites As List(Of T) = population _
                    .OrderBy(Function(x) Scalarization.WeightedSum(x.Objectives, weights)) _
                    .Take(options.EliteCount) _
                    .Select(Function(x) x.Solution) _
                    .ToList()

                Call model.Fit(elites)

                Dim offspring As List(Of EvaluatedSolution(Of T)) = ctx.EvaluateAll(
                    model.Sample(ctx.Random, options.PopulationSize))

                If offspring.Count = 0 Then Exit For

                population = population _
                    .Concat(offspring) _
                    .OrderBy(Function(x) Scalarization.WeightedSum(x.Objectives, weights)) _
                    .Take(options.PopulationSize) _
                    .ToList()

                Call ctx.Record(iteration, ctx.Archive.Front())
            Next

            Return ctx.BuildResult("EDA")
        End Function

    End Module

End Namespace
