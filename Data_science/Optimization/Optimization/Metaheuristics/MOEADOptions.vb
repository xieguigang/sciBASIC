' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\MOEADOptions.vb
' /********************************************************************************/

Namespace Metaheuristics

    Public Class MOEADOptions
        Public Property PopulationSize As Integer = 15
        Public Property Divisions As Integer = 4
        Public Property NeighborhoodSize As Integer = 3
        Public Property MaxIterations As Integer = 50
        Public Property CrossoverRate As Double = 0.5
        Public Property Rho As Double = 0.001
    End Class

End Namespace
