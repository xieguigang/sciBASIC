' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Surrogate\SurrogatePrediction.vb
' /********************************************************************************/

Imports std = System.Math

Namespace Surrogate

    Public Class SurrogatePrediction
        Public Property Mean As Double
        Public Property Variance As Double

        Public ReadOnly Property StdDev As Double
            Get
                Return std.Sqrt(std.Max(Variance, 0.0))
            End Get
        End Property
    End Class

End Namespace
