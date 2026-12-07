Imports Microsoft.VisualBasic.DataMining.HDBSCAN.Distance
Imports std = System.Math

Namespace AnomalyDetection

    ''' <summary>
    ''' 异常检测算法枚举。
    ''' </summary>
    Public Enum AnomalyMethod
        ''' <summary>样本级 3σ 分布检测。</summary>
        ThreeSigma
        ''' <summary>逐特征 z-score 检测。</summary>
        ZScore
        ''' <summary>k 近邻距离检测。</summary>
        KNN
        ''' <summary>局部离群因子 (Local Outlier Factor)。</summary>
        LOF
        ''' <summary>连通性离群因子 (Connectivity-Based Outlier Factor)。</summary>
        COF
        ''' <summary>随机离群选择 (Stochastic Outlier Selection)。</summary>
        SOS
        ''' <summary>孤立森林 (Isolation Forest)。</summary>
        IsolationForest
        ''' <summary>主成分分析重构误差检测。</summary>
        PCA
    End Enum

    ''' <summary>
    ''' z-score 聚合方式：把每个样本的多维标准化偏差压缩成一个标量分数。
    ''' </summary>
    Public Enum ScoreAggregation
        ''' <summary>各维绝对值的最大值（默认）。</summary>
        MaxAbsolute
        ''' <summary>各维标准化偏差的 L2 范数。</summary>
        L2Norm
        ''' <summary>各维绝对值的平均值。</summary>
        MeanAbsolute
    End Enum

    ''' <summary>
    ''' 8 类异常检测算法共享的参数对象。风格参照 <c>HdbscanParameters(Of T)</c>：
    ''' 每个算法只读取自己关心的字段，其余字段保持默认值即可。
    ''' </summary>
    Public Class AnomalyOptions

        ''' <summary>近邻数量（KNN / LOF / COF / SOS），默认 5。</summary>
        Public Property K As Integer = 5

        ''' <summary>3σ 检测的 sigma 倍数，默认 3。</summary>
        Public Property Sigma As Double = 3.0R

        ''' <summary>z-score 检测的阈值，默认 3。</summary>
        Public Property ZThreshold As Double = 3.0R

        ''' <summary>期望异常比例，用于把分数转换为 0/1 标签，默认 0.05；取值范围 [0, 0.5]。</summary>
        Public Property Contamination As Double = 0.05R

        ''' <summary>可插拔的距离函数，默认欧氏距离，可复用 HDBSCAN 提供的 5 种度量。</summary>
        Public Property DistanceFunction As IDistanceCalculator(Of Double()) = New EuclideanDistance()

        ''' <summary>是否物化距离矩阵；默认否，按需计算以节省内存。</summary>
        Public Property CacheDistances As Boolean = False

        ''' <summary>允许物化距离矩阵的最大样本数（防止 n×n 矩阵 OOM），默认 8000。</summary>
        Public Property MaxCachedPoints As Integer = 8000

        ''' <summary>随机种子（SOS / Isolation Forest），固定种子可保证结果可重复。</summary>
        Public Property Seed As Integer = 12345

        ''' <summary>Isolation Forest 的树数量，默认 100。</summary>
        Public Property NumberOfTrees As Integer = 100

        ''' <summary>每棵树的子采样大小 ψ；小于等于 0 时自动取 min(256, n)。</summary>
        Public Property SubSampleSize As Integer = 256

        ''' <summary>SOS 的随机子空间抽样次数；小于等于 0 时自动取 10。</summary>
        Public Property Trials As Integer = 10

        ''' <summary>PCA 保留的主成分数；小于等于 0 时按 <see cref="ExplainedVariance"/> 自动选择。</summary>
        Public Property PCAComponents As Integer = 0

        ''' <summary>PCA 累计解释方差阈值（0, 1]，默认 0.95。</summary>
        Public Property ExplainedVariance As Double = 0.95R

        ''' <summary>多维标准化偏差的聚合方式（3σ / z-score）。</summary>
        Public Property ScoreAggregation As ScoreAggregation = ScoreAggregation.MaxAbsolute

        ''' <summary>KNN 分数使用 k 个近邻的平均值而非第 k 距离。</summary>
        Public Property UseMeanKNNDistance As Boolean = False

        ''' <summary>是否先做 z-score 标准化（PCA 需要；3σ / z-score 自身已包含标准化步骤）。</summary>
        Public Property Standardize As Boolean = True

        ''' <summary>最大并行度；大于 1 且数据规模足够时使用 SIMD 并行循环。</summary>
        Public Property MaxDegreeOfParallelism As Integer = 1
    End Class

    ''' <summary>
    ''' 算法公共参数校验与阈值工具。
    ''' </summary>
    Friend Module AnomalyValidation

        ''' <summary>
        ''' 校验样本矩阵；要求非空、行等宽、参数对象合法。
        ''' </summary>
        Friend Sub Validate(data As Double()(), options As AnomalyOptions,
                           Optional requireK As Boolean = False,
                           Optional kUpperBound As Integer = 0)
            If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
            If data.Length = 0 Then Throw New ArgumentException("the data set must contain at least one sample!", NameOf(data))

            Dim width As Integer = data(0).Length

            If width = 0 Then Throw New ArgumentException("the feature vector can not be empty!", NameOf(data))

            For i As Integer = 0 To data.Length - 1
                If data(i) Is Nothing OrElse data(i).Length <> width Then
                    Throw New ArgumentException($"all sample vectors must have the same dimension (row {i} differs)!", NameOf(data))
                End If
            Next

            If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))

            If options.Contamination < 0.0R OrElse options.Contamination > 0.5R Then
                Throw New ArgumentOutOfRangeException(NameOf(options), "contamination must be within [0, 0.5]!")
            End If

            If options.DistanceFunction Is Nothing Then
                Throw New ArgumentNullException(NameOf(options), "a distance function is required!")
            End If

            If requireK Then
                If options.K < 1 Then
                    Throw New ArgumentOutOfRangeException(NameOf(options), "the neighbor count K should be at least 1!")
                End If

                Dim limit As Integer = If(kUpperBound > 0, kUpperBound, data.Length)

                If options.K > limit Then
                    Throw New ArgumentOutOfRangeException(NameOf(options), $"the neighbor count K={options.K} exceeds the available sample count {limit}!")
                End If
            End If
        End Sub

        ''' <summary>
        ''' 取分数分布的上侧分位数作为阈值：score &gt; cutoff 的样本被标记为异常。
        ''' </summary>
        Friend Function Quantile(scores As Double(), upperProbability As Double) As Double
            If scores Is Nothing OrElse scores.Length = 0 Then Return 0.0R

            Dim sorted As Double() = DirectCast(scores.Clone(), Double())
            Array.Sort(sorted)

            Dim p As Double = std.Max(0.0R, std.Min(1.0R, upperProbability))
            Dim position As Double = p * (sorted.Length - 1)
            Dim lower As Integer = CInt(std.Floor(position))
            Dim upper As Integer = CInt(std.Ceiling(position))

            If lower = upper Then Return sorted(lower)

            Dim fraction As Double = position - lower
            Return sorted(lower) * (1.0R - fraction) + sorted(upper) * fraction
        End Function

        ''' <summary>
        ''' 分位数阈值：按期望异常比例给出 cutoff。
        ''' </summary>
        Friend Function ContaminationCutoff(scores As Double(), contamination As Double) As Double
            Return Quantile(scores, 1.0R - contamination)
        End Function

        ''' <summary>
        ''' 把样本矩阵转为 NumericTable；保留原有行名/特征名（若提供）。
        ''' </summary>
        Friend Function ToTable(data As Double()()) As Microsoft.VisualBasic.Data.NumericTable
            Return Microsoft.VisualBasic.Data.NumericTable.FromRows(Nothing, data)
        End Function

        ''' <summary>
        ''' 按分位数阈值生成 0/1 标签。
        ''' </summary>
        Friend Function Labels(scores As Double(), cutoff As Double) As Integer()
            Dim result As Integer() = New Integer(scores.Length - 1) {}

            For i As Integer = 0 To scores.Length - 1
                result(i) = If(scores(i) > cutoff, 1, 0)
            Next

            Return result
        End Function

        ''' <summary>
        ''' 样本标准差（含零方差保护）。
        ''' </summary>
        Friend Function StdDev(values As Double()) As Double
            If values Is Nothing OrElse values.Length = 0 Then Return 0.0R

            Dim mean As Double = values.Average()
            Dim total As Double = 0.0R

            For Each value As Double In values
                total += (value - mean) * (value - mean)
            Next

            Return std.Sqrt(total / values.Length)
        End Function
    End Module

End Namespace
