' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Core\OptimizationResult.vb
' /********************************************************************************/

Namespace Core

    ''' <summary>优化结果。</summary>
    Public Class OptimizationResult(Of T)

        Public Property Algorithm As String
        Public Property Best As EvaluatedSolution(Of T)
        Public Property ParetoFront As New List(Of EvaluatedSolution(Of T))
        Public Property History As New List(Of IterationHistory)

        Public Property Evaluations As Long
        Public Property CacheHits As Long
        Public Property Elapsed As Double
        Public Property Stopped As Boolean

    End Class

End Namespace
