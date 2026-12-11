' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\SAOptions.vb
' /********************************************************************************/

Namespace Metaheuristics

    Public Class SAOptions
        Public Property Iterations As Integer = 200
        Public Property InitialTemperature As Double = 1.0
        Public Property CoolingRate As Double = 0.995
        Public Property Weights As Double()
    End Class

End Namespace
