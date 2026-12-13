' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Bayesian\Observation.vb
' /********************************************************************************/

Namespace Bayesian

    Friend Class Observation(Of T)
        Public Property Solution As T
        Public Property Objectives As Double()
        Public Property Features As Double()
    End Class

End Namespace
