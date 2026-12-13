Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Optimization.Core
Imports Microsoft.VisualBasic.Optimization.MultiObjective
Imports Microsoft.VisualBasic.Optimization.Metaheuristics
Imports Microsoft.VisualBasic.Optimization.Estimation
Imports Microsoft.VisualBasic.Optimization.Surrogate
Imports Microsoft.VisualBasic.Optimization.Bayesian
Imports std = System.Math

Namespace OptimizationSelftest

    Module Program

        Sub Main()
            Environment.ExitCode = run()
        End Sub

        Private Function run() As Integer
            Call DebugAudit.Reset()

            Call testPareto()
            Call testHypervolume()
            Call testAlgorithms()
            Call testEDA()
            Call testSurrogate()
            Call testBayesian()

            Call DebugAudit.SaveReport("results/optimization-audit.json")
            Call Console.WriteLine($"DebugAudit failures={DebugAudit.FailureCount}")

            Return DebugAudit.FailureCount
        End Function

        Private Sub testPareto()
            Dim points As Double()() = {
                New Double() {1.0, 2.0},
                New Double() {2.0, 1.0},
                New Double() {3.0, 3.0}
            }
            Dim fronts As List(Of Integer()) = ParetoSorting.FastNonDominatedSort(points)

            Call DebugAudit.Test(fronts.Count = 2, "ZDT toy: two fronts")
            Call DebugAudit.Test(fronts(0).Length = 2, "ZDT toy: first front has two points")

            Dim weights As List(Of Double()) = WeightVectors.SimplexLattice(2, 4)

            Call DebugAudit.Test(weights.Count = 5, "Simplex lattice count")
            Call DebugAudit.Test(std.Abs(weights(0).Sum() - 1.0) < 1.0E-9, "Simplex lattice normalized")
        End Sub

        Private Sub testHypervolume()
            Dim points As Double()() = {New Double() {0.5, 0.5}}
            Dim reference As Double() = {1.0, 1.0}
            Dim volume As Double = Hypervolume.Compute(points, reference)

            Call DebugAudit.Test(std.Abs(volume - 0.25) < 1.0E-9, "2D hypervolume")
        End Sub

        Private Sub testAlgorithms()
            Dim space As New Zdt1Space()
            Dim objective As New Zdt1Objective()

            Call runOne("MOEAD", space, objective, 300,
                Function(ctx)
                    Dim options As New MOEADOptions With {
                        .Divisions = 4,
                        .NeighborhoodSize = 3,
                        .MaxIterations = 20
                    }
                    Return MOEAD.Run(ctx, options)
                End Function)

            Call runOne("SPEA2", space, objective, 300,
                Function(ctx)
                    Dim options As New SPEA2Options With {
                        .PopulationSize = 16,
                        .ArchiveSize = 16,
                        .MaxIterations = 12
                    }
                    Return SPEA2.Run(ctx, options)
                End Function)

            Call runOne("SMSEMOA", space, objective, 300,
                Function(ctx)
                    Dim options As New SMSEMOAOptions With {
                        .PopulationSize = 12,
                        .MaxIterations = 30
                    }
                    Return SMSEMOA.Run(ctx, options)
                End Function)

            Call runOne("SA", space, objective, 200,
                Function(ctx)
                    Dim options As New SAOptions With {
                        .Iterations = 120,
                        .InitialTemperature = 0.5,
                        .CoolingRate = 0.97
                    }
                    Return SimulatedAnnealing.Run(ctx, options)
                End Function)

            Call runOne("TABU", space, objective, 200,
                Function(ctx)
                    Dim options As New TabuOptions With {
                        .Iterations = 40,
                        .Tenure = 8,
                        .CandidateCount = 12
                    }
                    Return TabuSearch.Run(ctx, options)
                End Function)

            Call runOne("BEAM", space, objective, 200,
                Function(ctx)
                    Dim options As New BeamOptions(Of Double()) With {
                        .BeamWidth = 5,
                        .MaxDepth = 3,
                        .ExpansionLimit = 16
                    }
                    Return BeamSearch.Run(ctx, options)
                End Function)

            Call runOne("SSM", space, objective, 200,
                Function(ctx)
                    Dim options As New GreedyOptions(Of Double()) With {
                        .MaxSteps = 3,
                        .TopK = 8
                    }
                    Return GreedySearch.Run(ctx, options)
                End Function)
        End Sub

        Private Sub runOne(name As String, space As ISearchSpace(Of Double()),
                           objective As IObjectiveFunction(Of Double()), budgetSize As Integer,
                           runner As Func(Of AlgorithmContext(Of Double()), OptimizationResult(Of Double())))
            Dim budget As New EvaluationBudget(budgetSize)
            Dim ctx As New AlgorithmContext(Of Double())(
                space, objective,
                Function(x) String.Join(",", x.Select(Function(v) v.ToString("F5"))),
                budget, seed:=42)

            Dim result As OptimizationResult(Of Double()) = runner(ctx)

            Call Console.WriteLine($"{name}: front={result.ParetoFront.Count}, evals={result.Evaluations}, " &
                                  $"history={result.History.Count}, best={String.Join(",", result.Best.Objectives)}")

            Call DebugAudit.Test(result.ParetoFront.Count > 0, $"{name}: front not empty")
            Call DebugAudit.Test(result.History.Count > 0, $"{name}: history not empty")
            Call DebugAudit.Test(result.Evaluations <= budgetSize, $"{name}: budget not exceeded")
            Call DebugAudit.Test(result.ParetoFront.All(Function(x) x.Objectives.All(Function(v) Not Double.IsNaN(v))),
                                 $"{name}: finite objectives")

            If name = "MOEAD" OrElse name = "SPEA2" OrElse name = "SMSEMOA" Then
                Dim improved As Boolean = result.ParetoFront.Any(Function(x) x.Objectives(1) < 4.0)

                Call DebugAudit.Test(improved, $"{name}: produces improved ZDT1 points")
            End If
        End Sub

        Private Sub testEDA()
            Dim space As New Zdt1Space()
            Dim objective As New Zdt1Objective()
            Dim model As New GaussianModel(30)
            Dim budget As New EvaluationBudget(200)
            Dim ctx As New AlgorithmContext(Of Double())(
                space, objective,
                Function(x) String.Join(",", x.Select(Function(v) v.ToString("F5"))),
                budget, seed:=7)
            Dim options As New EDAOptions With {
                .PopulationSize = 16,
                .EliteCount = 4,
                .MaxIterations = 5
            }
            Dim result = EDA.Run(ctx, model, options)

            Call Console.WriteLine($"EDA: front={result.ParetoFront.Count}, evals={result.Evaluations}")
            Call DebugAudit.Test(result.ParetoFront.Count > 0, "EDA: front not empty")
            Call DebugAudit.Test(result.History.Count = 5, "EDA: five iterations")
        End Sub

        Private Sub testSurrogate()
            Dim x As Double()() = {
                New Double() {0.0},
                New Double() {0.5},
                New Double() {1.0}
            }
            Dim y As Double() = {0.0, 1.0, 0.0}
            Dim gp As New GaussianProcess()

            Call gp.Fit(x, y)

            Dim prediction As SurrogatePrediction = gp.Predict(New Double() {0.25})

            Call DebugAudit.Test(Not Double.IsNaN(prediction.Mean), "GP: finite mean")
            Call DebugAudit.Test(prediction.Variance > 0, "GP: positive variance")
            Call DebugAudit.Test(Not Double.IsNaN(AcquisitionFunctions.ExpectedImprovement(prediction, 1.0)),
                                 "GP: EI finite")
        End Sub

        Private Sub testBayesian()
            Dim space As New Zdt1Space()
            Dim objective As New Zdt1Objective()
            Dim rnd As New Random(42)
            Dim pool As Double()() = Enumerable.Range(0, 60).Select(Function(i) space.Sample(rnd)).ToArray()

            Call runBayesian("PAREGO", space, objective, pool,
                Function(ctx) ParEGO.Run(ctx, pool, Function(x) x, New BayesianOptions With {
                    .InitialDesign = 6,
                    .BatchSize = 2,
                    .MaxIterations = 2
                }))

            Call runBayesian("QEHVI", space, objective, pool,
                Function(ctx) QEHVI.Run(ctx, pool, Function(x) x, New BayesianOptions With {
                    .InitialDesign = 6,
                    .BatchSize = 2,
                    .MaxIterations = 1,
                    .HypervolumeSamples = 256
                }))

            Call runBayesian("ACTIVE", space, objective, pool,
                Function(ctx) ActiveLearning.Run(ctx, pool, Function(x) x, New BayesianOptions With {
                    .InitialDesign = 6,
                    .BatchSize = 2,
                    .MaxIterations = 2
                }))
        End Sub

        Private Sub runBayesian(name As String, space As ISearchSpace(Of Double()),
                                objective As IObjectiveFunction(Of Double()), pool As Double()(),
                                runner As Func(Of AlgorithmContext(Of Double()), OptimizationResult(Of Double())))
            Dim budget As New EvaluationBudget(60)
            Dim ctx As New AlgorithmContext(Of Double())(
                space, objective,
                Function(x) String.Join(",", x.Select(Function(v) v.ToString("F5"))),
                budget, seed:=42)
            Dim result = runner(ctx)

            Call Console.WriteLine($"{name}: front={result.ParetoFront.Count}, evals={result.Evaluations}")

            Call DebugAudit.Test(result.ParetoFront.Count > 0, $"{name}: front not empty")
            Call DebugAudit.Test(result.Evaluations <= 60, $"{name}: budget not exceeded")
        End Sub

    End Module

    ''' <summary>每维独立高斯分布模型（EDA 用）。</summary>
    Public Class GaussianModel : Implements IDistributionModel(Of Double())

        Private ReadOnly _mean As Double()
        Private ReadOnly _std As Double()

        Public Sub New(dimensions As Integer)
            _mean = Enumerable.Repeat(0.5, dimensions).ToArray()
            _std = Enumerable.Repeat(0.2, dimensions).ToArray()
        End Sub

        Public Sub Fit(elites As IReadOnlyList(Of Double())) Implements IDistributionModel(Of Double()).Fit
            For d As Integer = 0 To _mean.Length - 1
                Dim values As Double() = elites.Select(Function(x) x(d)).ToArray()

                _mean(d) = values.Average()
                _std(d) = std.Max(std.Sqrt(values.Select(Function(v) (v - _mean(d)) ^ 2).Average()), 0.05)
            Next
        End Sub

        Public Function Sample(rnd As Random, count As Integer) As IEnumerable(Of Double()) Implements IDistributionModel(Of Double()).Sample
            Dim result As New List(Of Double())()

            For i As Integer = 1 To count
                Dim x(_mean.Length - 1) As Double

                For d As Integer = 0 To x.Length - 1
                    Dim u1 As Double = std.Max(rnd.NextDouble(), 1.0E-12)
                    Dim u2 As Double = rnd.NextDouble()
                    Dim z As Double = std.Sqrt(-2.0 * std.Log(u1)) * std.Cos(2.0 * std.PI * u2)

                    x(d) = std.Max(0.0, std.Min(1.0, _mean(d) + _std(d) * z))
                Next

                Call result.Add(x)
            Next

            Return result
        End Function

    End Class

    ''' <summary>ZDT1（30 维，双目标）。</summary>
    Public Class Zdt1Space : Implements ISearchSpace(Of Double())

        Private Const Dimensions As Integer = 30

        Public Function Sample(rnd As Random) As Double() Implements ISearchSpace(Of Double()).Sample
            Dim x(Dimensions - 1) As Double

            For i As Integer = 0 To x.Length - 1
                x(i) = rnd.NextDouble()
            Next

            Return x
        End Function

        Public Function Mutate(solution As Double(), rnd As Random) As Double() Implements ISearchSpace(Of Double()).Mutate
            Dim y As Double() = DirectCast(solution.Clone, Double())
            Dim count As Integer = 1 + rnd.Next(3)

            For i As Integer = 1 To count
                Dim index As Integer = rnd.Next(y.Length)
                Dim sigma As Double = 0.1 * (rnd.NextDouble() - 0.5)

                y(index) = std.Max(0.0, std.Min(1.0, y(index) + sigma))
            Next

            Return y
        End Function

        Public Function Crossover(a As Double(), b As Double(), rnd As Random) As IEnumerable(Of Double()) Implements ISearchSpace(Of Double()).Crossover
            Dim c1(a.Length - 1) As Double
            Dim c2(a.Length - 1) As Double
            Dim alpha As Double = rnd.NextDouble()

            For i As Integer = 0 To a.Length - 1
                c1(i) = alpha * a(i) + (1 - alpha) * b(i)
                c2(i) = (1 - alpha) * a(i) + alpha * b(i)
            Next

            Return {c1, c2}
        End Function

        Public Function Neighbors(solution As Double(), rnd As Random) As IEnumerable(Of Double()) Implements ISearchSpace(Of Double()).Neighbors
            Dim result As New List(Of Double())

            For i As Integer = 1 To 12
                Call result.Add(Mutate(solution, rnd))
            Next

            Return result
        End Function

        Public Function EnumerateNeighborhood(solution As Double()) As IEnumerable(Of Double()) Implements ISearchSpace(Of Double()).EnumerateNeighborhood
            Dim result As New List(Of Double())

            For i As Integer = 0 To solution.Length - 1
                For delta As Double = -0.1 To 0.1 Step 0.1
                    If delta = 0 Then Continue For

                    Dim y As Double() = DirectCast(solution.Clone, Double())
                    y(i) = std.Max(0.0, std.Min(1.0, y(i) + delta))
                    Call result.Add(y)
                Next
            Next

            Return result
        End Function

    End Class

    Public Class Zdt1Objective : Implements IObjectiveFunction(Of Double())

        Public ReadOnly Property Objectives As Integer Implements IObjectiveFunction(Of Double()).Objectives
            Get
                Return 2
            End Get
        End Property

        Public Function Evaluate(solution As Double()) As Double() Implements IObjectiveFunction(Of Double()).Evaluate
            Dim f1 As Double = solution(0)
            Dim g As Double = 1.0 + 9.0 * solution.Skip(1).Average()
            Dim f2 As Double = g * (1.0 - std.Sqrt(f1 / g))

            Return {f1, f2}
        End Function

    End Class

End Namespace
