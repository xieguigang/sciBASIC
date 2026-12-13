' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\SPEA2Options.vb
' /********************************************************************************/

Namespace Metaheuristics

    Public Class SPEA2Options
        Public Property PopulationSize As Integer = 20
        Public Property ArchiveSize As Integer = 20
        Public Property MaxIterations As Integer = 50
        Public Property KNeighbors As Integer = 1
    End Class

End Namespace
