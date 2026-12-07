Imports std = System.Math

Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' Stochastic Outlier Selection：按高斯亲和矩阵做行归一化，
    ''' 用 ∏(1 - p_ij) 作为样本与数据集的亲和度，亲和度越小越异常。
    ''' 这里实现其随机子空间版本：每轮抽取部分特征重复计算并取平均。
    ''' </summary>
    Public Class SOSDetector
        Inherits AnomalyDetectorBase

        Public Overrides ReadOnly Property Name As String
            Get
                Return "sos"
            End Get
        End Property

        Protected Overrides Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult
            Dim n As Integer = data.Length
            Dim dimension As Integer = data(0).Length
            Dim trials As Integer = If(options.Trials > 0, options.Trials, 10)
            Dim subspace As Integer = std.Max(1, CInt(std.Ceiling(dimension * 0.8R)))
            Dim random As New Random(options.Seed)
            Dim scores As Double() = New Double(n - 1) {}
            Dim features As Integer() = Enumerable.Range(0, dimension).ToArray()

            For trial As Integer = 1 To trials
                Dim selected As Integer() = DirectCast(features.Clone(), Integer())

                For i As Integer = selected.Length - 1 To 1 Step -1
                    Dim swap As Integer = random.Next(i + 1)
                    Dim temporary As Integer = selected(i)
                    selected(i) = selected(swap)
                    selected(swap) = temporary
                Next

                Dim projected As Double()() = New Double(n - 1)() {}

                For i As Integer = 0 To n - 1
                    projected(i) = New Double(subspace - 1) {}

                    For j As Integer = 0 To subspace - 1
                        projected(i)(j) = data(i)(selected(j))
                    Next
                Next

                Dim neighborhood As New Neighborhood(projected, options)
                Dim bandwidth As Double = MedianPairwiseDistance(neighborhood, n)
                Dim affinity As Double()() = New Double(n - 1)() {}
                Dim rowSum As Double() = New Double(n - 1) {}

                For i As Integer = 0 To n - 1
                    affinity(i) = New Double(n - 1) {}

                    For j As Integer = 0 To n - 1
                        If i = j Then Continue For

                        Dim distance As Double = neighborhood.Distance(i, j)
                        Dim value As Double = std.Exp(-(distance * distance) / (2.0R * bandwidth * bandwidth))
                        affinity(i)(j) = value
                        rowSum(i) += value
                    Next
                Next

                Dim datasetAffinity As Double() = New Double(n - 1) {}

                For i As Integer = 0 To n - 1
                    datasetAffinity(i) = 1.0R

                    For j As Integer = 0 To n - 1
                        If i = j OrElse rowSum(i) <= 0.0R Then Continue For
                        datasetAffinity(i) *= (1.0R - affinity(i)(j) / rowSum(i))
                    Next
                Next

                Dim total As Double = datasetAffinity.Sum()

                For i As Integer = 0 To n - 1
                    Dim score As Double = If(total > 0.0R, 1.0R - datasetAffinity(i) / total, 0.5R)
                    scores(i) += score / trials
                Next
            Next

            Dim cutoff As Double = AnomalyValidation.ContaminationCutoff(scores, options.Contamination)
            Return New AnomalyResult(Me.Name, scores, cutoff)
        End Function

        ''' <summary>
        ''' 以所有点对距离的中位数作为高斯核带宽；没有可用距离时退化为 1。
        ''' </summary>
        Private Shared Function MedianPairwiseDistance(neighborhood As Neighborhood, n As Integer) As Double
            If n < 2 Then Return 1.0R

            Dim distances As New List(Of Double)()

            For i As Integer = 0 To n - 1
                For j As Integer = i + 1 To n - 1
                    distances.Add(neighborhood.Distance(i, j))
                Next
            Next

            If distances.Count = 0 Then Return 1.0R

            distances.Sort()
            Dim bandwidth As Double = distances(distances.Count \ 2)
            Return If(bandwidth > 0.0R, bandwidth, 1.0R)
        End Function
    End Class

End Namespace
