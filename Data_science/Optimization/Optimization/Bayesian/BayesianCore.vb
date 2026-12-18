' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Bayesian\BayesianCore.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.Metaheuristics
Imports Microsoft.VisualBasic.Optimization.MultiObjective

Namespace Bayesian

    Friend Module BayesianCore

        Public Function observe(Of T)(ctx As AlgorithmContext(Of T), pool As IEnumerable(Of T),
                                     featurize As Func(Of T, Double()), initial As Integer) As List(Of Observation(Of T))
            Dim candidates As List(Of T) = pool _
                .GroupBy(Function(x) ctx.Key(x)) _
                .Select(Function(g) g.First()) _
                .ToList()

            Dim result As New List(Of Observation(Of T))
            Dim random As New List(Of T)(candidates)
            Dim rnd As New Random(42)

            For i As Integer = 1 To initial
                If random.Count = 0 Then Exit For

                Dim index As Integer = rnd.Next(random.Count)
                Dim solution As T = random(index)
                Dim item As EvaluatedSolution(Of T) = ctx.Evaluate(solution)

                If item Is Nothing Then Exit For

                Call result.Add(New Observation(Of T) With {
                    .Solution = solution,
                    .Objectives = item.Objectives,
                    .Features = featurize(solution)
                })
                Call random.RemoveAt(index)
            Next

            Return result
        End Function

        Public Function remaining(Of T)(ctx As AlgorithmContext(Of T), pool As IEnumerable(Of T),
                                        observed As IReadOnlyList(Of Observation(Of T))) As List(Of T)
            Dim seen As New HashSet(Of String)(observed.Select(Function(x) ctx.Key(x.Solution)), StringComparer.Ordinal)

            Return pool _
                .GroupBy(Function(x) ctx.Key(x)) _
                .Select(Function(g) g.First()) _
                .Where(Function(x) Not seen.Contains(ctx.Key(x))) _
                .ToList()
        End Function

        Public Function scalarize(objectives As Double()(), weights As Double(), ideal As Double()) As Double()
            Dim result(objectives.Length - 1) As Double

            For i As Integer = 0 To result.Length - 1
                result(i) = Scalarization.AugmentedTchebycheff(objectives(i), weights, ideal)
            Next

            Return result
        End Function

        Public Function reference(points As IEnumerable(Of Double())) As Double()
            Dim list As Double()() = points.ToArray()
            Dim m As Integer = list(0).Length
            Dim result(m - 1) As Double

            For i As Integer = 0 To m - 1
                Dim offset As Integer = i
                Dim max As Double = list.Select(Function(p) p(offset)).Max()
                Dim min As Double = list.Select(Function(p) p(offset)).Min()

                result(i) = max + If(max - min <= 0, 1.0, (max - min) * 0.1)
            Next

            Return result
        End Function

    End Module

End Namespace
