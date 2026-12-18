' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Bayesian\QEHVI.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.Metaheuristics
Imports Microsoft.VisualBasic.Optimization.MultiObjective
Imports std = System.Math

Namespace Bayesian

    ''' <summary>qEHVI（Monte Carlo近似）：逐目标 GP +后验采样 +超体积改进。</summary>
    Public Module QEHVI

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), pool As IEnumerable(Of T),
                                 featurize As Func(Of T, Double()), options As BayesianOptions) As OptimizationResult(Of T)
            Dim observed As List(Of Observation(Of T)) = BayesianCore.observe(ctx, pool, featurize, options.InitialDesign)

            If observed.Count = 0 Then Return ctx.BuildResult("QEHVI")

            For iteration As Integer = 1 To options.MaxIterations
                If ctx.Budget.Stopped Then Exit For

                Dim pending As List(Of T) = BayesianCore.remaining(ctx, pool, observed)

                If pending.Count = 0 Then Exit For

                Dim models(ctx.Objective.Objectives - 1) As Surrogate.GaussianProcess

                For m As Integer = 0 To models.Length - 1
                    Dim offset = m
                    Dim target As Double() = observed.Select(Function(x) x.Objectives(offset)).ToArray()
                    Dim gp As New Surrogate.GaussianProcess()

                    Call gp.Fit(observed.Select(Function(x) x.Features).ToArray(), target)
                    models(m) = gp
                Next

                Dim front As Double()() = observed.Select(Function(x) x.Objectives).ToArray()
                Dim refPoint As Double() = BayesianCore.reference(front)
                Dim currentVolume As Double = Hypervolume.Compute(front, refPoint, options.HypervolumeSamples, 42)
                Dim scored As New List(Of Tuple(Of T, Double))

                For Each candidate As T In pending
                    Dim features As Double() = featurize(candidate)
                    Dim expected As Double = 0

                    For s As Integer = 1 To (32)
                        Dim point(ctx.Objective.Objectives - 1) As Double

                        For m As Integer = 0 To point.Length - 1
                            Dim pred As Surrogate.SurrogatePrediction = models(m).Predict(features)
                            point(m) = pred.Mean + pred.StdDev * nextGaussian(ctx.Random)
                        Next

                        Dim combined As New List(Of Double())(front)
                        Call combined.Add(point)

                        Dim volume As Double = Hypervolume.Compute(combined.ToArray(), refPoint,
                            options.HypervolumeSamples, s)
                        expected += std.Max(0.0, volume - currentVolume)
                    Next

                    Call scored.Add(New Tuple(Of T, Double)(candidate, expected / 32.0))
                Next

                For Each item As Tuple(Of T, Double) In scored _
                    .OrderByDescending(Function(x) x.Item2) _
                    .Take(options.BatchSize)

                    Dim evaluated As EvaluatedSolution(Of T) = ctx.Evaluate(item.Item1)

                    If evaluated Is Nothing Then Exit For

                    Call observed.Add(New Observation(Of T) With {
                        .Solution = item.Item1,
                        .Objectives = evaluated.Objectives,
                        .Features = featurize(item.Item1)
                    })
                Next

                Call ctx.Record(iteration, ctx.Archive.Front())
            Next

            Return ctx.BuildResult("QEHVI")
        End Function

        Private Function nextGaussian(rnd As Random) As Double
            Dim u1 As Double = std.Max(rnd.NextDouble(), 0.000000000001)
            Dim u2 As Double = rnd.NextDouble()

            Return std.Sqrt(-2.0 * std.Log(u1)) * std.Cos(2.0 * std.PI * u2)
        End Function

    End Module

End Namespace
