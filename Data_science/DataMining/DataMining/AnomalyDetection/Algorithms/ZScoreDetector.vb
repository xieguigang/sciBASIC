Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' z-score 异常检测：复用 <see cref="Standardizer"/> 做逐特征标准化，
    ''' 每维偏差取绝对值后按 <see cref="AnomalyOptions.ScoreAggregation"/> 聚合为异常分数，
    ''' 超过 <see cref="AnomalyOptions.ZThreshold"/>（默认 3）判为异常。
    ''' </summary>
    Public Class ZScoreDetector
        Inherits AnomalyDetectorBase

        Public Overrides ReadOnly Property Name As String
            Get
                Return "zscore"
            End Get
        End Property

        Protected Overrides Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult
            Dim standardized As Double()() = AnomalyMath.Standardize(data, enabled:=True)
            Dim scores As Double() = New Double(data.Length - 1) {}

            For i As Integer = 0 To data.Length - 1
                scores(i) = AnomalyMath.Aggregate(standardized(i), options.ScoreAggregation)
            Next

            Return New AnomalyResult(Me.Name, scores, options.ZThreshold)
        End Function
    End Class

End Namespace
