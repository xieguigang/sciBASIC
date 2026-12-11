' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Bayesian\BayesianOptions.vb
' /********************************************************************************/

Namespace Bayesian

    Public Class BayesianOptions
        Public Property InitialDesign As Integer = 5
        Public Property BatchSize As Integer = 2
        Public Property MaxIterations As Integer = 10
        Public Property HypervolumeSamples As Integer = 512
        Public Property Weights As Double()
    End Class

End Namespace
