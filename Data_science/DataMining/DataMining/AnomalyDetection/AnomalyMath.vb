Imports std = System.Math

Namespace AnomalyDetection

    ''' <summary>
    ''' 算法共享的小工具：标准化与多维偏差聚合。
    ''' </summary>
    Friend Module AnomalyMath

        ''' <summary>
        ''' 复用 <see cref="Standardizer"/> 做逐特征 z-score 标准化。
        ''' </summary>
        Friend Function Standardize(data As Double()(), enabled As Boolean) As Double()()
            If Not enabled Then Return data

            Dim normalizer As New Standardizer()
            Call normalizer.Fit(data)

            Dim result As Double()() = New Double(data.Length - 1)() {}

            For i As Integer = 0 To data.Length - 1
                result(i) = normalizer.Transform(data(i))
            Next

            Return result
        End Function

        ''' <summary>
        ''' 把多维标准化偏差压缩为单个标量。
        ''' </summary>
        Friend Function Aggregate(z As Double(), mode As ScoreAggregation) As Double
            If z Is Nothing OrElse z.Length = 0 Then Return 0.0R

            Select Case mode
                Case ScoreAggregation.L2Norm
                    Dim total As Double = 0.0R

                    For Each value As Double In z
                        total += value * value
                    Next

                    Return std.Sqrt(total)

                Case ScoreAggregation.MeanAbsolute
                    Dim total As Double = 0.0R

                    For Each value As Double In z
                        total += std.Abs(value)
                    Next

                    Return total / z.Length

                Case Else
                    Dim maximum As Double = 0.0R

                    For Each value As Double In z
                        maximum = std.Max(maximum, std.Abs(value))
                    Next

                    Return maximum
            End Select
        End Function

        ''' <summary>
        ''' 调和数 H(n) 的渐近近似（Isolation Forest 路径长度归一化用）。
        ''' </summary>
        Friend Function Harmonic(number As Integer) As Double
            If number <= 0 Then Return 0.0R
            Return std.Log(number) + 0.5772156649015329R
        End Function

        ''' <summary>
        ''' Isolation Forest 中样本数为 n 时的平均路径长度 c(n)。
        ''' </summary>
        Friend Function ExpectedPathLength(number As Integer) As Double
            If number <= 1 Then Return 0.0R
            If number = 2 Then Return 1.0R
            Return 2.0R * Harmonic(number - 1) - 2.0R * (number - 1) / number
        End Function
    End Module

End Namespace
