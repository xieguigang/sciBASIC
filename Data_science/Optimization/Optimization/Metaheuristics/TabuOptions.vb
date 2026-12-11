' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\TabuOptions.vb
' /********************************************************************************/

Namespace Metaheuristics

    Public Class TabuOptions
        Public Property Iterations As Integer = 100
        Public Property Tenure As Integer = 10
        Public Property CandidateCount As Integer = 20
        Public Property Weights As Double()
    End Class

End Namespace
