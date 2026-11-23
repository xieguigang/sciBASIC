Imports System.Runtime.CompilerServices

Namespace AnomalyDetection

    ''' <summary>
    ''' 异常检测便捷扩展方法。
    ''' </summary>
    <HideModuleName>
    Public Module Extensions

        ''' <summary>
        ''' 对样本矩阵执行异常检测。
        ''' </summary>
        <Extension>
        Public Function DetectAnomalies(data As Double()(), method As AnomalyMethod,
                                        Optional options As AnomalyOptions = Nothing) As AnomalyResult
            Return AnomalyDetector.Detect(data, method, options)
        End Function

        ''' <summary>
        ''' 对 NumericTable 执行异常检测。
        ''' </summary>
        <Extension>
        Public Function DetectAnomalies(table As Microsoft.VisualBasic.Data.NumericTable, method As AnomalyMethod,
                                        Optional options As AnomalyOptions = Nothing) As AnomalyResult
            Return AnomalyDetector.Detect(table, method, options)
        End Function

        ''' <summary>
        ''' 按名称对样本矩阵执行异常检测。
        ''' </summary>
        <Extension>
        Public Function DetectAnomalies(data As Double()(), algorithm As String,
                                        Optional options As AnomalyOptions = Nothing) As AnomalyResult
            Return AnomalyDetector.Detect(data, AnomalyDetector.Parse(algorithm), options)
        End Function

        ''' <summary>
        ''' 把检测结果写回 NumericTable 的标签列。
        ''' </summary>
        <Extension>
        Public Function WithAnomalyLabels(table As Microsoft.VisualBasic.Data.NumericTable, result As AnomalyResult,
                                          Optional scoreLabel As String = "anomaly_score",
                                          Optional flagLabel As String = "is_anomaly") As Microsoft.VisualBasic.Data.NumericTable
            Return result.ApplyTo(table, scoreLabel, flagLabel)
        End Function
    End Module

End Namespace
