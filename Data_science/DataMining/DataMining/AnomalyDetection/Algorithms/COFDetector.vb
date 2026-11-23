Imports Microsoft.VisualBasic.Math.SIMD
Imports std = System.Math

Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' Connectivity-Based Outlier Factor：沿「链式邻域」累计可达距离，
    ''' 以自身链长与邻居平均链长之比作为异常分数。
    ''' </summary>
    Public Class COFDetector
        Inherits AnomalyDetectorBase

        Public Overrides ReadOnly Property Name As String
            Get
                Return "cof"
            End Get
        End Property

        Protected Overrides Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult
            Call AnomalyValidation.Validate(data, options, requireK:=True, kUpperBound:=data.Length - 1)

            Dim neighborhood As New Neighborhood(data, options)
            Dim n As Integer = data.Length
            Dim k As Integer = options.K
            Dim chainDistance As Double() = New Double(n - 1) {}

            For i As Integer = 0 To n - 1
                Dim chain As New List(Of Integer)() From {i}
                Dim visited As New HashSet(Of Integer)() From {i}
                Dim total As Double = 0.0R
                Dim steps As Integer = 0

                For iteration As Integer = 1 To k
                    Dim best As Integer = -1
                    Dim bestDistance As Double = Double.PositiveInfinity

                    For j As Integer = 0 To n - 1
                        If visited.Contains(j) Then Continue For

                        Dim minimum As Double = Double.PositiveInfinity

                        For Each member As Integer In chain
                            minimum = std.Min(minimum, neighborhood.Distance(j, member))
                        Next

                        If minimum < bestDistance Then
                            bestDistance = minimum
                            best = j
                        End If
                    Next

                    If best < 0 OrElse Double.IsPositiveInfinity(bestDistance) Then Exit For

                    total += bestDistance
                    steps += 1
                    chain.Add(best)
                    visited.Add(best)
                Next

                chainDistance(i) = If(steps > 0, total / steps, 0.0R)
            Next

            Dim scores As Double() = New Double(n - 1) {}

            For i As Integer = 0 To n - 1
                Dim neighbors As Integer() = neighborhood.Neighbors(i, k)
                Dim average As Double = 0.0R

                For Each o As Integer In neighbors
                    average += chainDistance(o)
                Next

                average /= k
                scores(i) = If(average > 0.0R, chainDistance(i) / average, 1.0R)
            Next

            Dim cutoff As Double = AnomalyValidation.ContaminationCutoff(scores, options.Contamination)
            Return New AnomalyResult(Me.Name, scores, cutoff)
        End Function
    End Class

End Namespace
