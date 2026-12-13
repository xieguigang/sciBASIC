' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' MultiObjective\Scalarization.vb
' /********************************************************************************/

Imports std = System.Math

Namespace MultiObjective

    ''' <summary>标量化函数（全部最小化）。</summary>
    Public Module Scalarization

        Public Function WeightedSum(objectives As Double(), weights As Double()) As Double
            Dim sum As Double = 0

            For i As Integer = 0 To objectives.Length - 1
                sum += weights(i) * objectives(i)
            Next

            Return sum
        End Function

        Public Function Tchebycheff(objectives As Double(), weights As Double(), ideal As Double()) As Double
            Dim value As Double = Double.NegativeInfinity

            For i As Integer = 0 To objectives.Length - 1
                Dim delta As Double = std.Abs(objectives(i) - ideal(i)) * weights(i)

                If delta > value Then value = delta
            Next

            Return value
        End Function

        Public Function AugmentedTchebycheff(objectives As Double(), weights As Double(),
                                             ideal As Double(), Optional rho As Double = 0.001) As Double
            Dim maxValue As Double = Tchebycheff(objectives, weights, ideal)
            Dim sum As Double = 0

            For i As Integer = 0 To objectives.Length - 1
                sum += std.Abs(objectives(i) - ideal(i))
            Next

            Return maxValue + rho * sum
        End Function

        ''' <summary>惩罚边界交集（PBI）。</summary>
        Public Function PBI(objectives As Double(), weights As Double(), ideal As Double(),
                            Optional theta As Double = 5.0) As Double
            Dim diff(objectives.Length - 1) As Double
            Dim norm As Double = 0

            For i As Integer = 0 To diff.Length - 1
                diff(i) = objectives(i) - ideal(i)
                norm += weights(i) * weights(i)
            Next

            norm = std.Sqrt(norm)

            Dim projection As Double = 0

            For i As Integer = 0 To diff.Length - 1
                projection += diff(i) * weights(i) / norm
            Next

            Dim perpendicular As Double = 0

            For i As Integer = 0 To diff.Length - 1
                Dim value As Double = diff(i) - projection * weights(i) / norm
                perpendicular += value * value
            Next

            Return projection + theta * std.Sqrt(perpendicular)
        End Function

    End Module

End Namespace
