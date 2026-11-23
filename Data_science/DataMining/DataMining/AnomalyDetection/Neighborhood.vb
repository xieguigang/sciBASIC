Imports Microsoft.VisualBasic.Math.SIMD

Namespace AnomalyDetection

    ''' <summary>
    ''' KNN / LOF / COF / SOS 共享的邻域计算器：
    ''' 统一管理「按需计算」与「缓存距离矩阵」两种模式，并复用 <see cref="SimdSelect.TopKIndices"/>。
    ''' </summary>
    Friend NotInheritable Class Neighborhood

        Private ReadOnly _data As Double()()
        Private ReadOnly _options As AnomalyOptions
        Private ReadOnly _cache As Double()

        ''' <summary>
        ''' 构造邻域计算器。样本数与距离函数已在 detector 中校验过。
        ''' </summary>
        Public Sub New(data As Double()(), options As AnomalyOptions)
            _data = data
            _options = options

            If options.CacheDistances AndAlso data.Length <= options.MaxCachedPoints Then
                Dim metric As Func(Of Double(), Double(), Double) =
                    Function(a As Double(), b As Double()) options.DistanceFunction.ComputeDistance(0, 0, a, b)
                _cache = SimdParallel.PairwiseDistance(data, upperTriangleOnly:=False, metric:=metric)
            End If
        End Sub

        ''' <summary>样本数量。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _data.Length
            End Get
        End Property

        ''' <summary>是否物化了距离矩阵。</summary>
        Public ReadOnly Property HasCachedMatrix As Boolean
            Get
                Return _cache IsNot Nothing
            End Get
        End Property

        ''' <summary>
        ''' 取样本 i 与 j 的距离（对称，对角线为 0）。
        ''' </summary>
        Public Function Distance(i As Integer, j As Integer) As Double
            If i = j Then Return 0.0R

            If _cache IsNot Nothing Then Return _cache(i * _data.Length + j)

            Return _options.DistanceFunction.ComputeDistance(i, j, _data(i), _data(j))
        End Function

        ''' <summary>
        ''' 取样本 i 到所有样本的距离；自身位置被设为 +∞，保证不会进入 Top-K。
        ''' </summary>
        Public Function RowDistances(i As Integer) As Double()
            Dim distances As Double() = New Double(_data.Length - 1) {}

            For j As Integer = 0 To _data.Length - 1
                distances(j) = Distance(i, j)
            Next

            distances(i) = Double.PositiveInfinity
            Return distances
        End Function

        ''' <summary>
        ''' 样本 i 的 k 个最近邻下标，按距离升序排列。
        ''' </summary>
        Public Function Neighbors(i As Integer, k As Integer) As Integer()
            Return SimdSelect.TopKIndices(RowDistances(i), k)
        End Function

        ''' <summary>
        ''' 样本 i 的 k 个最近邻距离，按升序排列。
        ''' </summary>
        Public Function NeighborDistances(i As Integer, k As Integer) As Double()
            Dim row As Double() = RowDistances(i)
            Dim indices As Integer() = SimdSelect.TopKIndices(row, k)
            Dim result As Double() = New Double(indices.Length - 1) {}

            For j As Integer = 0 To indices.Length - 1
                result(j) = row(indices(j))
            Next

            Return result
        End Function

        ''' <summary>
        ''' 返回完整的 n×n 距离矩阵。仅在样本数不超过缓存上限时使用，避免意外 OOM。
        ''' </summary>
        Public Function DistanceMatrix() As Double()()
            Dim matrix As Double()() = New Double(_data.Length - 1)() {}

            If _cache IsNot Nothing Then
                For i As Integer = 0 To matrix.Length - 1
                    matrix(i) = New Double(matrix.Length - 1) {}

                    For j As Integer = 0 To matrix.Length - 1
                        matrix(i)(j) = _cache(i * matrix.Length + j)
                    Next
                Next

                Return matrix
            End If

            If _data.Length > _options.MaxCachedPoints Then
                Throw New InvalidOperationException($"materializing a {_data.Length}x{_data.Length} distance matrix exceeds the configured limit of {_options.MaxCachedPoints} points!")
            End If

            For i As Integer = 0 To matrix.Length - 1
                matrix(i) = RowDistances(i)
                matrix(i)(i) = 0.0R
            Next

            Return matrix
        End Function
    End Class

End Namespace
