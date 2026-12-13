' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\SPEA2.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective
Imports std = System.Math

Namespace Metaheuristics

    ''' <summary>SPEA2：强度/原始适应度 + kNN密度 +外部存档截断。</summary>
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

End Namespace
