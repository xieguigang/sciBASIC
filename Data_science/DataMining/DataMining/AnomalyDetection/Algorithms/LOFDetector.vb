Imports Microsoft.VisualBasic.Math.SIMD
Imports std = System.Math

Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' Local Outlier Factor：基于 k 近邻的可达距离计算局部可达密度 lrd，
    ''' 以邻域平均密度比作为异常分数；LOF 明显大于 1 的点即为局部离群点。
    ''' </summary>
    Public Class LOFDetector
        Inherits AnomalyDetectorBase

        Public Overrides ReadOnly Property Name As String
            Get
                Return "lof"
            End Get
        End Property

        Protected Overrides Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult
            Call AnomalyValidation.Validate(data, options, requireK:=True, kUpperBound:=data.Length - 1)

            Dim neighborhood As New Neighborhood(data, options)
            Dim k As Integer = options.K
            Dim n As Integer = data.Length
            Dim neighbors As Integer()() = New Integer(n - 1)() {}
            Dim kDistance As Double() = New Double(n - 1) {}

            Call SimdParallel.ForRange(n,
                Sub(start As Integer, ends As Integer)
                    For i As Integer = start To ends - 1
                        neighbors(i) = neighborhood.Neighbors(i, k)
                        kDistance(i) = neighborhood.Distance(i, neighbors(i)(k - 1))
                    Next
                End Sub)

            Dim lrd As Double() = New Double(n - 1) {}

            For i As Integer = 0 To n - 1
                Dim reachable As Double = 0.0R

                For Each o As Integer In neighbors(i)
                    reachable += std.Max(kDistance(o), neighborhood.Distance(i, o))
                Next

                lrd(i) = If(reachable > 0.0R, CDbl(k) / reachable, 0.0R)
            Next

            Dim scores As Double() = New Double(n - 1) {}

            For i As Integer = 0 To n - 1
                If lrd(i) <= 0.0R Then
                    scores(i) = 1.0R
                    Continue For
                End If

                Dim sum As Double = 0.0R

                For Each o As Integer In neighbors(i)
                    sum += If(lrd(o) > 0.0R, lrd(o) / lrd(i), 0.0R)
                Next

                scores(i) = sum / k
            Next

            Dim cutoff As Double = AnomalyValidation.ContaminationCutoff(scores, options.Contamination)
            Return New AnomalyResult(Me.Name, scores, cutoff)
        End Function
    End Class

End Namespace
