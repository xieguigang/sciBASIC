' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\MOEAD.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Terminal.ProgressBar.Tqdm
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective
Imports std = System.Math

Namespace Metaheuristics

    ''' <summary>MOEA/D：分解为加权 Tchebycheff子问题，邻域更新。</summary>
    Public Module MOEAD

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), options As MOEADOptions) As OptimizationResult(Of T)
            Dim m As Integer = ctx.Objective.Objectives
            Dim weights As List(Of Double()) = WeightVectors.SimplexLattice(m, options.Divisions)
            Dim size As Integer = std.Min(options.PopulationSize, weights.Count)

            If size <= 0 Then Throw New ArgumentException("MOEA/D的权重向量为空")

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
            Dim offset As Integer

            For i As Integer = 0 To size - 1
                offset = i
                neighborhoods(i) = Enumerable.Range(0, size) _
                    .OrderBy(Function(j) distance(weights(offset), weights(j))) _
                    .Take(neighborCount) _
                    .ToArray()
            Next

            For Each iteration As Integer In TqdmWrapper.Range(1, options.MaxIterations)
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

End Namespace
