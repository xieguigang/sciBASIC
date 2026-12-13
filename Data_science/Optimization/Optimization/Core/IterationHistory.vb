' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Core\IterationHistory.vb
' /********************************************************************************/

Namespace Core

    ''' <summary>一次迭代的摘要。</summary>
    Public Class IterationHistory

        Public Property Iteration As Integer
        Public Property FrontSize As Integer

        ''' <summary>前沿中各目标的最优值（最小化）。</summary>
        Public Property Best As Double() = New Double() {}

        Public Property FrontHypervolume As Double = Double.NaN
        Public Property Evaluations As Long
        Public Property CacheHits As Long
        Public Property Elapsed As Double

    End Class

End Namespace
