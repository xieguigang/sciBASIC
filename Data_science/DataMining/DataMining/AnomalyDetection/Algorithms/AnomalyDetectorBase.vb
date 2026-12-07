Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' 所有异常检测器的公共基类：负责默认参数、输入校验与 NumericTable 适配，
    ''' 派生类只需实现 <see cref="DetectCore(Double()(), AnomalyOptions)"/>。
    ''' </summary>
    Public MustInherit Class AnomalyDetectorBase
        Implements IAnomalyDetector

        ''' <summary>算法名称。</summary>
        Public MustOverride ReadOnly Property Name As String Implements IAnomalyDetector.Name

        ''' <summary>子类实现的具体检测逻辑。</summary>
        Protected MustOverride Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult

        ''' <summary>
        ''' 对样本矩阵执行检测；options 为 Nothing 时使用默认参数。
        ''' </summary>
        Public Function Detect(data As Double()(), Optional options As AnomalyOptions = Nothing) As AnomalyResult Implements IAnomalyDetector.Detect
            Dim effective As AnomalyOptions = If(options, New AnomalyOptions())
            Call AnomalyValidation.Validate(data, effective)
            Return DetectCore(data, effective)
        End Function

        ''' <summary>
        ''' 对 NumericTable 执行检测，并保留行名。
        ''' </summary>
        Public Function Detect(table As Microsoft.VisualBasic.Data.NumericTable,
                               Optional options As AnomalyOptions = Nothing) As AnomalyResult Implements IAnomalyDetector.Detect
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))

            Dim result As AnomalyResult = Detect(table.features, options)
            result.RowNames = table.rowNames
            Return result
        End Function
    End Class

End Namespace
