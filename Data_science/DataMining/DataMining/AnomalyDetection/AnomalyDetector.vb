Imports Microsoft.VisualBasic.DataMining.AnomalyDetection.Algorithms

Namespace AnomalyDetection

    ''' <summary>
    ''' 异常检测统一入口：通过枚举或名称选择算法，返回同一种 <see cref="AnomalyResult"/>。
    ''' 静态分派风格参照 <c>Evaluation.Metric.GetMetric</c>。
    ''' </summary>
    Public NotInheritable Class AnomalyDetector

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 对样本矩阵执行指定算法的检测。
        ''' </summary>
        Public Shared Function Detect(data As Double()(), method As AnomalyMethod,
                                      Optional options As AnomalyOptions = Nothing) As AnomalyResult
            Return GetDetector(method).Detect(data, options)
        End Function

        ''' <summary>
        ''' 对 NumericTable 执行指定算法的检测。
        ''' </summary>
        Public Shared Function Detect(table As Microsoft.VisualBasic.Data.NumericTable, method As AnomalyMethod,
                                      Optional options As AnomalyOptions = Nothing) As AnomalyResult
            Return GetDetector(method).Detect(table, options)
        End Function

        ''' <summary>
        ''' 根据枚举构造检测器实例。
        ''' </summary>
        Public Shared Function GetDetector(method As AnomalyMethod) As IAnomalyDetector
            Select Case method
                Case AnomalyMethod.ThreeSigma
                    Return New ThreeSigmaDetector()
                Case AnomalyMethod.ZScore
                    Return New ZScoreDetector()
                Case AnomalyMethod.KNN
                    Return New KNNDetector()
                Case AnomalyMethod.LOF
                    Return New LOFDetector()
                Case AnomalyMethod.COF
                    Return New COFDetector()
                Case AnomalyMethod.SOS
                    Return New SOSDetector()
                Case AnomalyMethod.IsolationForest
                    Return New IsolationForestDetector()
                Case AnomalyMethod.PCA
                    Return New PCADetector()
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(method), method, "unknown anomaly detection method!")
            End Select
        End Function

        ''' <summary>
        ''' 从名称解析算法，兼容 ``3sigma`` / ``zscore`` / ``knn`` / ``lof`` / ``cof`` /
        ''' ``sos`` / ``iforest`` / ``pca`` 等常见写法（忽略大小写和分隔符）。
        ''' </summary>
        Public Shared Function Parse(name As String) As AnomalyMethod
            If String.IsNullOrWhiteSpace(name) Then Throw New ArgumentNullException(NameOf(name))

            Dim token As String = name.Trim().ToLowerInvariant()

            Select Case token
                Case "3sigma", "sigma3", "threesigma"
                    Return AnomalyMethod.ThreeSigma
                Case "zscore", "z-score", "z_score"
                    Return AnomalyMethod.ZScore
                Case "knn", "k-nearest", "knearest"
                    Return AnomalyMethod.KNN
                Case "lof", "localoutlierfactor"
                    Return AnomalyMethod.LOF
                Case "cof", "connectivitybasedoutlierfactor"
                    Return AnomalyMethod.COF
                Case "sos", "stochasticoutlierselection"
                    Return AnomalyMethod.SOS
                Case "iforest", "isolationforest", "isolation-forest"
                    Return AnomalyMethod.IsolationForest
                Case "pca", "principalcomponentanalysis"
                    Return AnomalyMethod.PCA
                Case Else
                    Dim parsed As AnomalyMethod

                    If [Enum].TryParse(name, True, parsed) Then Return parsed
                    Throw New ArgumentException($"unknown anomaly detection method: '{name}'!", NameOf(name))
            End Select
        End Function

        ''' <summary>
        ''' 列出所有支持的算法名称（按枚举顺序）。
        ''' </summary>
        Public Shared Iterator Function Methods() As IEnumerable(Of AnomalyMethod)
            For Each method As AnomalyMethod In [Enum].GetValues(GetType(AnomalyMethod))
                Yield method
            Next
        End Function
    End Class

End Namespace
