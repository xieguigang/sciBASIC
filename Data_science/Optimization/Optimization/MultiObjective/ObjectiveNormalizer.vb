' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' MultiObjective\ObjectiveNormalizer.vb
' /********************************************************************************/

Imports System.Linq

Namespace MultiObjective

    ''' <summary>目标归一化。</summary>
    Public Class ObjectiveNormalizer

        Public Property Minimum As Double()
        Public Property Maximum As Double()

        Public Sub Fit(points As IEnumerable(Of Double()))
            Dim list As Double()() = points.ToArray()

            Minimum = New Double(list(0).Length - 1) {}
            Maximum = New Double(list(0).Length - 1) {}

            For i As Integer = 0 To Minimum.Length - 1
                Minimum(i) = list.Select(Function(p) p(i)).Min()
                Maximum(i) = list.Select(Function(p) p(i)).Max()
            Next
        End Sub

        Public Function Normalize(point As Double()) As Double()
            Dim result(point.Length - 1) As Double

            For i As Integer = 0 To point.Length - 1
                Dim range As Double = Maximum(i) - Minimum(i)

                result(i) = If(range <= 0, 0.0, (point(i) - Minimum(i)) / range)
            Next

            Return result
        End Function

    End Class

End Namespace
