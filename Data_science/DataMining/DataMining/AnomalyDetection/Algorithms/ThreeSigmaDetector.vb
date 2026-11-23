Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' 3σ 分布检测：先把每个样本的多维标准化偏差压缩为一个标量，
    ''' 再对该标量序列求 μ、σ，以 (s - μ) / σ 为异常分数，超过 Sigma 倍标准差判为异常。
    ''' 与逐特征阈值的 z-score 检测形成互补。
    ''' </summary>
    Public Class ThreeSigmaDetector
        Inherits AnomalyDetectorBase

        Public Overrides ReadOnly Property Name As String
            Get
                Return "3sigma"
            End Get
        End Property

        Protected Overrides Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult
            Dim standardized As Double()() = AnomalyMath.Standardize(data, enabled:=True)
            Dim deviations As Double() = New Double(data.Length - 1) {}

            For i As Integer = 0 To data.Length - 1
                deviations(i) = AnomalyMath.Aggregate(standardized(i), options.ScoreAggregation)
            Next

            Dim mean As Double = deviations.Average()
            Dim sigma As Double = AnomalyValidation.StdDev(deviations)
            Dim scores As Double() = New Double(data.Length - 1) {}

            For i As Integer = 0 to scores.Length - 1
                scores(i) = If(sigma > 0.0R, (deviations(i) - mean) / sigma, 0.0R)
            Next

            Return New AnomalyResult(Me.Name, scores, options.Sigma)
        End Function
    End Class

End Namespace
