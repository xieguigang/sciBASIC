Imports std = System.Math

Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' Isolation Forest：用随机特征与随机切分点构造孤立树，
    ''' 以平均路径长度相对 c(ψ) 的指数衰减 2^(-E(h)/c(ψ)) 作为异常分数。
    ''' 随机数由固定 seed 的 <see cref="Random"/> 生成，保证结果可重复。
    ''' </summary>
    Public Class IsolationForestDetector
        Inherits AnomalyDetectorBase

        ''' <summary>孤立树节点：内部节点保存切分特征与切分值，叶子节点保存样本数。</summary>
        Private Class IsolationNode
            Public Property Feature As Integer = -1
            Public Property Split As Double
            Public Property Left As IsolationNode
            Public Property Right As IsolationNode
            Public Property Size As Integer

            Public ReadOnly Property IsLeaf As Boolean
                Get
                    Return Feature < 0
                End Get
            End Property
        End Class

        Public Overrides ReadOnly Property Name As String
            Get
                Return "iforest"
            End Get
        End Property

        Protected Overrides Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult
            Dim n As Integer = data.Length
            Dim psi As Integer = If(options.SubSampleSize > 0,
                                    std.Min(options.SubSampleSize, n),
                                    std.Min(256, n))

            If psi < 2 Then Throw New ArgumentOutOfRangeException(NameOf(options), "Isolation Forest needs at least 2 samples!")

            Dim trees As Integer = If(options.NumberOfTrees > 0, options.NumberOfTrees, 100)
            Dim maxHeight As Integer = std.Max(1, CInt(std.Ceiling(std.Log(psi, 2.0R))))
            Dim random As New Random(options.Seed)
            Dim pathSums As Double() = New Double(n - 1) {}
            Dim pool As Integer() = New Integer(n - 1) {}

            For i As Integer = 0 To n - 1
                pool(i) = i
            Next

            For tree As Integer = 1 To trees
                Dim sample As Integer() = New Integer(psi - 1) {}

                For i As Integer = 0 To psi - 1
                    Dim j As Integer = i + random.Next(n - i)
                    Dim temporary As Integer = pool(i)
                    pool(i) = pool(j)
                    pool(j) = temporary
                    sample(i) = pool(i)
                Next

                Dim root As New IsolationNode()
                Call BuildTree(root, data, sample, 0, maxHeight, random)

                For i As Integer = 0 To n - 1
                    pathSums(i) += PathLength(root, data(i), 0)
                Next
            Next

            Dim normalization As Double = AnomalyMath.ExpectedPathLength(psi)
            Dim scores As Double() = New Double(n - 1) {}

            For i As Integer = 0 To n - 1
                scores(i) = If(normalization > 0.0R,
                               std.Pow(2.0R, -(pathSums(i) / trees) / normalization),
                               0.5R)
            Next

            Dim cutoff As Double = AnomalyValidation.ContaminationCutoff(scores, options.Contamination)
            Return New AnomalyResult(Me.Name, scores, cutoff)
        End Function

        ''' <summary>递归构建一棵孤立树。</summary>
        Private Shared Sub BuildTree(node As IsolationNode, data As Double()(), sample As Integer(),
                                     depth As Integer, maxHeight As Integer, random As Random)
            node.Size = sample.Length

            If depth >= maxHeight OrElse sample.Length <= 1 Then Return

            Dim dimension As Integer = data(0).Length
            Dim candidates As New List(Of Integer)()

            For feature As Integer = 0 To dimension - 1
                Dim minimum As Double = Double.PositiveInfinity
                Dim maximum As Double = Double.NegativeInfinity

                For Each index As Integer In sample
                    minimum = std.Min(minimum, data(index)(feature))
                    maximum = std.Max(maximum, data(index)(feature))
                Next

                If maximum > minimum Then candidates.Add(feature)
            Next

            If candidates.Count = 0 Then Return

            Dim chosen As Integer = candidates(random.Next(candidates.Count))
            Dim lower As Double = Double.PositiveInfinity
            Dim upper As Double = Double.NegativeInfinity

            For Each index As Integer In sample
                lower = std.Min(lower, data(index)(chosen))
                upper = std.Max(upper, data(index)(chosen))
            Next

            Dim split As Double = lower + random.NextDouble() * (upper - lower)
            Dim left As New List(Of Integer)()
            Dim right As New List(Of Integer)()

            For Each index As Integer In sample
                If data(index)(chosen) < split Then
                    left.Add(index)
                Else
                    right.Add(index)
                End If
            Next

            If left.Count = 0 OrElse right.Count = 0 Then Return

            node.Feature = chosen
            node.Split = split
            node.Left = New IsolationNode()
            node.Right = New IsolationNode()
            Call BuildTree(node.Left, data, left.ToArray(), depth + 1, maxHeight, random)
            Call BuildTree(node.Right, data, right.ToArray(), depth + 1, maxHeight, random)
        End Sub

        ''' <summary>计算样本在树中的路径长度（叶子补上 c(size) 修正）。</summary>
        Private Shared Function PathLength(node As IsolationNode, row As Double(), depth As Integer) As Double
            If node.IsLeaf Then Return depth + AnomalyMath.ExpectedPathLength(node.Size)

            If row(node.Feature) < node.Split Then
                Return PathLength(node.Left, row, depth + 1)
            Else
                Return PathLength(node.Right, row, depth + 1)
            End If
        End Function
    End Class

End Namespace
