' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\BeamOptions.vb
' /********************************************************************************/

Namespace Metaheuristics

    Public Class BeamOptions(Of T)
        Public Property BeamWidth As Integer = 8
        Public Property MaxDepth As Integer = 3
        Public Property ExpansionLimit As Integer = 32
        Public Property Weights As Double()
        Public Property PreliminaryScorer As Func(Of T, Double)
    End Class

End Namespace
