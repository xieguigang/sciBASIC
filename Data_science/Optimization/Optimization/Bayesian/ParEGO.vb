' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Bayesian\ParEGO.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.Metaheuristics
Imports Microsoft.VisualBasic.Optimization.MultiObjective

Namespace Bayesian

    ''' <summary>ParEGO：随机权重标量化 + GP + EI。</summary>
    Public Module ParEGO

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), pool As IEnumerable(Of T),
                                 featurize As Func(Of T, Double()), options As BayesianOptions) As OptimizationResult(Of T)
            Dim observed As List(Of Observation(Of T)) = BayesianCore.observe(ctx, pool, featurize, options.InitialDesign)

            If observed.Count = 0 Then Return ctx.BuildResult("PAREGO")

            For iteration As Integer = 1 To options.MaxIterations
                If ctx.Budget.Stopped Then Exit For

                Dim pending As List(Of T) = BayesianCore.remaining(ctx, pool, observed)

                If pending.Count = 0 Then Exit For

                Dim weights As Double() = If(options.Weights,
                    WeightVectors.Random(ctx.Objective.Objectives, 1, ctx.Random)(0))
                Dim ideal(ctx.Objective.Objectives - 1) As Double

                For i As Integer = 0 To ideal.Length - 1
                    ideal(i) = observed.Select(Function(x) x.Objectives(i)).Min()
                Next

                Dim target As Double() = BayesianCore.scalarize(
                    observed.Select(Function(x) x.Objectives).ToArray(), weights, ideal)

                Dim gp As New Surrogate.GaussianProcess()
                Call gp.Fit(observed.Select(Function(x) x.Features).ToArray(), target)

                Dim best As Double = target.Min()
                Dim scored As New List(Of Tuple(Of T, Double))

                For Each candidate As T In pending
                    Dim pred As Surrogate.SurrogatePrediction = gp.Predict(featurize(candidate))

                    Call scored.Add(New Tuple(Of T, Double)(candidate,
                        Surrogate.AcquisitionFunctions.ExpectedImprovement(pred, best)))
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

            Return ctx.BuildResult("PAREGO")
        End Function

    End Module

End Namespace
