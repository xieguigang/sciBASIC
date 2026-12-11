' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\SMSEMOAOptions.vb
' /********************************************************************************/

Namespace Metaheuristics

    Public Class SMSEMOAOptions
        Public Property PopulationSize As Integer = 20
        Public Property MaxIterations As Integer = 100
        Public Property HypervolumeSamples As Integer = 1024
        Public Property ReferencePoint As Double()
    End Class

End Namespace
