' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\SMSEMOA.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective
Imports std = System.Math

Namespace Metaheuristics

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

End Namespace
