' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\BeamSearch.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective

Namespace Metaheuristics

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

End Namespace
