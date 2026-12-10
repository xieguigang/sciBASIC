' /********************************************************************************/
'  Microsoft.VisualBasic.Optimization
'  Estimation\Advanced.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective
Imports Microsoft.VisualBasic.Optimization.Metaheuristics
Imports std = System.Math

Namespace Estimation

    ''' <summary>可拟合/采样的分布模型（EDA 用）。</summary>
    Public Interface IDistributionModel(Of T)
        Sub Fit(elites As IReadOnlyList(Of T))
        Function Sample(rnd As Random, count As Integer) As IEnumerable(Of T)
    End Interface

    Public Class EDAOptions
        Public Property PopulationSize As Integer = 20
        Public Property EliteCount As Integer = 4
        Public Property MaxIterations As Integer = 20
        Public Property Weights As Double()
    End Class

    ''' <summary>分布估计算法：拟合精英分布 → 采样 → 选择。</summary>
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

Namespace Surrogate

    Public Class SurrogatePrediction
        Public Property Mean As Double
        Public Property Variance As Double

        Public ReadOnly Property StdDev As Double
            Get
                Return std.Sqrt(std.Max(Variance, 0.0))
            End Get
        End Property
    End Class

    Public Interface ISurrogate
        Sub Fit(x As Double()(), y As Double())
        Function Predict(x As Double()) As SurrogatePrediction
    End Interface

    Public Enum KernelKind
        RBF
        Matern52
    End Enum

    ''' <summary>
    ''' 轻量 Gaussian Process：RBF 核、固定长度尺度、Cholesky 求解。
    ''' </summary>
    ''' <remarks>
    ''' 输入/输出标准化；长度尺度取标准化学样本的中位两两距离。
    ''' 超参优化（L-BFGS-B）留作后续，当前固定超参已足以支撑离散候选池 BO。
    ''' </remarks>
    Public Class GaussianProcess : Implements ISurrogate

        Private _x As Double()()
        Private _alpha As Double()
        Private _chol As Double(,)
        Private _meanX As Double()
        Private _stdX As Double()
        Private _lengthScale As Double = 1.0
        Private _meanY As Double
        Private _stdY As Double = 1.0
        Private _kernelKind As KernelKind = KernelKind.RBF
        Private _noise As Double = 1.0E-6
        Private _logLikelihood As Double = Double.NaN

        Public ReadOnly Property Kernel As KernelKind
            Get
                Return _kernelKind
            End Get
        End Property

        Public ReadOnly Property Noise As Double
            Get
                Return _noise
            End Get
        End Property

        Public ReadOnly Property LogMarginalLikelihood As Double
            Get
                Return _logLikelihood
            End Get
        End Property

        Public ReadOnly Property Count As Integer
            Get
                Return If(_x Is Nothing, 0, _x.Length)
            End Get
        End Property

        Public Sub Fit(x As Double()(), y As Double()) Implements ISurrogate.Fit
            If x Is Nothing OrElse y Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If x.Length <> y.Length OrElse x.Length = 0 Then Throw New ArgumentException("GP 训练集为空或长度不一致")

            _meanY = y.Average()
            _stdY = std.Max(std.Sqrt(y.Select(Function(v) (v - _meanY) ^ 2).Average()), 1.0E-9)

            Dim dims As Integer = x(0).Length
            _meanX = New Double(dims - 1) {}
            _stdX = New Double(dims - 1) {}

            _x = New Double(x.Length - 1)() {}

            For d As Integer = 0 To dims - 1
                _meanX(d) = x.Average(Function(row) row(d))
                _stdX(d) = std.Max(std.Sqrt(x.Select(Function(row) (row(d) - _meanX(d)) ^ 2).Average()), 1.0E-9)
            Next

            For i As Integer = 0 To x.Length - 1
                Dim row(dims - 1) As Double

                For d As Integer = 0 To dims - 1
                    row(d) = (x(i)(d) - _meanX(d)) / _stdX(d)
                Next

                _x(i) = row
            Next

            Dim target As Double() = y.Select(Function(v) (v - _meanY) / _stdY).ToArray()
            Dim scales As Double() = {0.1, 0.2, 0.5, 1.0, 2.0, 5.0}
            Dim noises As Double() = {1.0E-6, 1.0E-4, 1.0E-2}
            Dim bestLog As Double = Double.NegativeInfinity

            For Each kind As KernelKind In {KernelKind.RBF, KernelKind.Matern52}
                For Each scale As Double In scales
                    For Each noise As Double In noises
                        Dim k(_x.Length - 1, _x.Length - 1) As Double

                        For i As Integer = 0 To _x.Length - 1
                            For j As Integer = 0 To _x.Length - 1
                                k(i, j) = kernelValue(_x(i), _x(j), kind, scale)
                            Next

                            k(i, i) += noise
                        Next

                        Dim chol As Double(,) = cholesky(k)

                        If chol Is Nothing Then Continue For

                        Dim alpha As Double() = solve(chol, target)
                        Dim logml As Double = logMarginal(target, alpha, chol)

                        If logml > bestLog Then
                            bestLog = logml
                            _kernelKind = kind
                            _lengthScale = scale
                            _noise = noise
                            _chol = chol
                            _alpha = alpha
                            _logLikelihood = logml
                        End If
                    Next
                Next
            Next

            If Double.IsNegativeInfinity(bestLog) Then
                ' 数值失败：退化为常数预测
                _alpha = New Double(_x.Length - 1) {}
                _chol = Nothing
                _logLikelihood = Double.NaN
            End If
        End Sub

        Public Function Predict(x As Double()) As SurrogatePrediction Implements ISurrogate.Predict
            If _x Is Nothing OrElse _x.Length = 0 Then
                Return New SurrogatePrediction With {.Mean = _meanY, .Variance = _stdY * _stdY}
            End If

            Dim row(x.Length - 1) As Double

            For d As Integer = 0 To x.Length - 1
                row(d) = (x(d) - _meanX(d)) / _stdX(d)
            Next

            Dim k(_x.Length - 1) As Double

            For i As Integer = 0 To _x.Length - 1
                k(i) = kernelValue(row, _x(i), _kernelKind, _lengthScale)
            Next

            Dim mean As Double = 0

            For i As Integer = 0 To k.Length - 1
                mean += k(i) * _alpha(i)
            Next

            Dim variance As Double = 1.0

            If _chol IsNot Nothing Then
                Dim z As Double() = solve(_chol, k)
                Dim v As Double = 0

                For i As Integer = 0 To k.Length - 1
                    v += k(i) * z(i)
                Next

                variance = std.Max(1.0 - v, 1.0E-9)
            End If

            Return New SurrogatePrediction With {
                .Mean = _meanY + _stdY * mean,
                .Variance = variance * _stdY * _stdY
            }
        End Function

        Private Function kernelValue(a As Double(), b As Double(), kind As KernelKind, scale As Double) As Double
            Dim sum As Double = 0

            For i As Integer = 0 To a.Length - 1
                Dim d As Double = (a(i) - b(i)) / scale
                sum += d * d
            Next

            If kind = KernelKind.RBF Then Return std.Exp(-0.5 * sum)

            Dim r As Double = std.Sqrt(sum)

            Return (1.0 + std.Sqrt(5.0) * r + 5.0 / 3.0 * sum) * std.Exp(-std.Sqrt(5.0) * r)
        End Function

        Private Shared Function logMarginal(y As Double(), alpha As Double(), l As Double(,)) As Double
            Dim quadratic As Double = 0

            For i As Integer = 0 To y.Length - 1
                quadratic += y(i) * alpha(i)
            Next

            Dim logDet As Double = 0

            For i As Integer = 0 To y.Length - 1
                logDet += std.Log(l(i, i))
            Next

            Return -0.5 * quadratic - logDet - 0.5 * y.Length * std.Log(2.0 * std.PI)
        End Function

        Private Function distance(a As Double(), b As Double()) As Double
            Dim sum As Double = 0

            For i As Integer = 0 To a.Length - 1
                Dim d As Double = a(i) - b(i)
                sum += d * d
            Next

            Return std.Sqrt(sum)
        End Function

        Private Shared Function cholesky(a As Double(,)) As Double(,)
            Dim n As Integer = a.GetLength(0)
            Dim l(n - 1, n - 1) As Double

            For i As Integer = 0 To n - 1
                For j As Integer = 0 To i
                    Dim sum As Double = a(i, j)

                    For k As Integer = 0 To j - 1
                        sum -= l(i, k) * l(j, k)
                    Next

                    If i = j Then
                        If sum <= 0 Then Return Nothing
                        l(i, j) = std.Sqrt(sum)
                    Else
                        l(i, j) = sum / l(j, j)
                    End If
                Next
            Next

            Return l
        End Function

        Private Shared Function solve(l As Double(,), b As Double()) As Double()
            Dim n As Integer = b.Length
            Dim z(n - 1) As Double

            ' L z = b
            For i As Integer = 0 To n - 1
                Dim sum As Double = b(i)

                For j As Integer = 0 To i - 1
                    sum -= l(i, j) * z(j)
                Next

                z(i) = sum / l(i, i)
            Next

            Dim x(n - 1) As Double

            ' Lᵀ x = z
            For i As Integer = n - 1 To 0 Step -1
                Dim sum As Double = z(i)

                For j As Integer = i + 1 To n - 1
                    sum -= l(j, i) * x(j)
                Next

                x(i) = sum / l(i, i)
            Next

            Return x
        End Function

    End Class

    ''' <summary>Expected Improvement / UCB。</summary>
    Public Module AcquisitionFunctions

        Public Function ExpectedImprovement(prediction As SurrogatePrediction, best As Double,
                                           Optional xi As Double = 0.01) As Double
            If prediction.Variance <= 0 Then Return 0.0

            Dim sigma As Double = prediction.StdDev
            Dim improvement As Double = best - prediction.Mean - xi
            Dim z As Double = improvement / sigma
            Dim cdf As Double = 0.5 * (1.0 + erf(z / std.Sqrt(2.0)))
            Dim pdf As Double = std.Exp(-0.5 * z * z) / std.Sqrt(2.0 * std.PI)

            Return improvement * cdf + sigma * pdf
        End Function

        Public Function UpperConfidenceBound(prediction As SurrogatePrediction,
                                              Optional kappa As Double = 2.0) As Double
            Return prediction.Mean + kappa * prediction.StdDev
        End Function

        Private Function erf(x As Double) As Double
            ' Abramowitz-Stegun 7.1.26
            Dim sign As Double = If(x < 0, -1.0, 1.0)
            Dim t As Double = 1.0 / (1.0 + 0.3275911 * std.Abs(x))
            Dim y As Double = 1.0 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * std.Exp(-x * x)

            Return sign * y
        End Function

    End Module

End Namespace

Namespace Bayesian

    Public Class BayesianOptions
        Public Property InitialDesign As Integer = 5
        Public Property BatchSize As Integer = 2
        Public Property MaxIterations As Integer = 10
        Public Property HypervolumeSamples As Integer = 512
        Public Property Weights As Double()
    End Class

    Friend Class Observation(Of T)
        Public Property Solution As T
        Public Property Objectives As Double()
        Public Property Features As Double()
    End Class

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
                Dim max As Double = list.Select(Function(p) p(i)).Max()
                Dim min As Double = list.Select(Function(p) p(i)).Min()

                result(i) = max + If(max - min <= 0, 1.0, (max - min) * 0.1)
            Next

            Return result
        End Function

    End Module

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

    ''' <summary>qEHVI（Monte Carlo 近似）：逐目标 GP + 后验采样 + 超体积改进。</summary>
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
                    Dim target As Double() = observed.Select(Function(x) x.Objectives(m)).ToArray()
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

                    For s As Integer = 1 To 32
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
            Dim u1 As Double = std.Max(rnd.NextDouble(), 1.0E-12)
            Dim u2 As Double = rnd.NextDouble()

            Return std.Sqrt(-2.0 * std.Log(u1)) * std.Cos(2.0 * std.PI * u2)
        End Function

    End Module

    ''' <summary>主动学习：用 GP 方差/多样性选择下一批候选。</summary>
    Public Module ActiveLearning

        Public Function Run(Of T)(ctx As AlgorithmContext(Of T), pool As IEnumerable(Of T),
                                  featurize As Func(Of T, Double()), options As BayesianOptions) As OptimizationResult(Of T)
            Dim observed As List(Of Observation(Of T)) = BayesianCore.observe(ctx, pool, featurize, options.InitialDesign)

            If observed.Count = 0 Then Return ctx.BuildResult("ACTIVE")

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

                Dim scored As New List(Of Tuple(Of T, Double))

                For Each candidate As T In pending
                    Dim pred As Surrogate.SurrogatePrediction = gp.Predict(featurize(candidate))

                    Call scored.Add(New Tuple(Of T, Double)(candidate, pred.StdDev))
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

            Return ctx.BuildResult("ACTIVE")
        End Function

    End Module

End Namespace
