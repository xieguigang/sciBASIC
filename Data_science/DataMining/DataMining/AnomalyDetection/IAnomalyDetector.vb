Namespace AnomalyDetection

    ''' <summary>
    ''' 异常检测器公共契约。所有实现都接受行主序的样本矩阵或
    ''' <see cref="Microsoft.VisualBasic.Data.NumericTable"/>，并返回 <see cref="AnomalyResult"/>。
    ''' </summary>
    Public Interface IAnomalyDetector

        ''' <summary>算法名称。</summary>
        ReadOnly Property Name As String

        ''' <summary>对样本矩阵执行检测。</summary>
        Function Detect(data As Double()(), Optional options As AnomalyOptions = Nothing) As AnomalyResult

        ''' <summary>对 NumericTable 执行检测（等价于对其 features 调用 <see cref="Detect(Double()(), AnomalyOptions)"/>）。</summary>
        Function Detect(table As Microsoft.VisualBasic.Data.NumericTable, Optional options As AnomalyOptions = Nothing) As AnomalyResult
    End Interface

End Namespace
