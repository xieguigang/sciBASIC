' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Estimation\EDAOptions.vb
' /********************************************************************************/

Namespace Estimation

    Public Class EDAOptions
        Public Property PopulationSize As Integer = 20
        Public Property EliteCount As Integer = 4
        Public Property MaxIterations As Integer = 20
        Public Property Weights As Double()
    End Class

End Namespace
