' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\GreedyOptions.vb
' /********************************************************************************/

Namespace Metaheuristics

    Public Class GreedyOptions(Of T)
        Public Property MaxSteps As Integer = 3
        Public Property TopK As Integer = 8
        Public Property Weights As Double()
        Public Property PreliminaryScorer As Func(Of T, Double)
    End Class

End Namespace
