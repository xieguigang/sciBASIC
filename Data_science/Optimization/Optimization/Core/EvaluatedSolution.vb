' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Core\EvaluatedSolution.vb
' /********************************************************************************/

Namespace Core

    ''' <summary>一次已评估的解。</summary>
    Public Class EvaluatedSolution(Of T)

        Public Property Solution As T
        Public Property Objectives As Double()
        Public Property Rank As Integer = -1
        Public Property Crowding As Double = Double.NaN
        Public Property HypervolumeContribution As Double = Double.NaN

    End Class

End Namespace
