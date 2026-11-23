Imports Microsoft.VisualBasic.Math.SIMD

Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' KNN 异常检测：以样本到第 k 个近邻的距离（或其 k 近邻平均距离）为异常分数，
    ''' 离群点周围密度低，因此距离更大。阈值由期望异常比例的分位数给出。
    ''' </summary>
    Public Class KNNDetector
        Inherits AnomalyDetectorBase

        Public Overrides ReadOnly Property Name As String
            Get
                Return "knn"
            End Get
        End Property

        Protected Overrides Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult
            Call AnomalyValidation.Validate(data, options, requireK:=True, kUpperBound:=data.Length - 1)

            Dim neighborhood As New Neighborhood(data, options)
            Dim scores As Double() = New Double(data.Length - 1) {}

            Call SimdParallel.ForRange(data.Length,
                Sub(start As Integer, ends As Integer)
                    For i As Integer = start To ends - 1
                        Dim distances As Double() = neighborhood.NeighborDistances(i, options.K)

                        If options.UseMeanKNNDistance Then
                            scores(i) = distances.Average()
                        Else
                            scores(i) = distances(distances.Length - 1)
                        End If
                    Next
                End Sub)

            Dim cutoff As Double = AnomalyValidation.ContaminationCutoff(scores, options.Contamination)
            Return New AnomalyResult(Me.Name, scores, cutoff)
        End Function
    End Class

End Namespace
