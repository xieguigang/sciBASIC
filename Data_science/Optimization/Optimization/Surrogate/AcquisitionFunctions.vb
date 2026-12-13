' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Surrogate\AcquisitionFunctions.vb
' /********************************************************************************/

Imports std = System.Math

Namespace Surrogate

    ''' <summary>Expected Improvement / UCB。</summary>
    Public Module AcquisitionFunctions

        Public Function ExpectedImprovement(prediction As SurrogatePrediction, best As Double,
                                         Optional xi As Double = 0.01) As Double
            If prediction.Variance <= 0 Then Return (0.0)

            Dim sigma As Double = prediction.StdDev
            Dim improvement As Double = best - prediction.Mean - xi
            Dim z As Double = improvement / sigma
            Dim cdf As Double = 0.5 * (1.0 + erf(z / std.Sqrt(2.0)))
            Dim pdf As Double = std.Exp(-0.5 * z * z) / std.Sqrt(2.0 * std.PI)

            Return improvement * cdf + sigma * pdf
        End Function

        Public Function UpperConfidenceBound(prediction As SurrogatePrediction,
                                             Optional kappa As Double = 2.0) As Double
            Return prediction.Mean + kappa * prediction.StdDev
        End Function

        Private Function erf(x As Double) As Double
            ' Abramowitz-Stegun7.1.26
            Dim sign As Double = If(x < 0, -1.0, 1.0)
            Dim t As Double = 1.0 / (1.0 + 0.3275911 * std.Abs(x))
            Dim y As Double = 1.0 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * std.Exp(-x * x)

            Return sign * y
        End Function

    End Module

End Namespace
