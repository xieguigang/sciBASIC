' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5RelativePositionBias.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace Transformer.T5

    ''' <summary>
    ''' T5 相对位置偏置：<c>[numBuckets, nHeads]</c> 的共享表 + 按距离分桶的加性偏置。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 桶号矩阵只依赖 <c>(seqLen, causal)</c>，因此在实例内缓存；同一层的多个头共用同一份
    ''' 桶号，避免每层、每头重复计算和分配 <c>B*S*S</c> 的临时数组。
    ''' </para>
    ''' <para>
    ''' 分桶公式与 HuggingFace 的 <c>_relative_position_bucket</c> 一致：大距离段使用
    ''' <c>log</c> 插值，并**截断**取整（不是四舍五入）。
    ''' </para>
    ''' </remarks>
    Public Class T5RelativePositionBias

        Public Property Table As Tensor

        Private ReadOnly _optimizer As Optimizer
        Private ReadOnly _numBuckets As Integer
        Private ReadOnly _nHeads As Integer
        Private ReadOnly _maxDistance As Integer

        Private _cachedBuckets As Integer(,)
        Private _cachedSeqLen As Integer = -1
        Private _cachedCausal As Boolean = False

        Public Sub New(numBuckets As Integer, nHeads As Integer, maxDistance As Integer,
                       Optional seed As Integer = 42)
            If numBuckets < 2 Then Throw New ArgumentException("numBuckets 至少为 2")

            _numBuckets = numBuckets
            _nHeads = nHeads
            _maxDistance = std.Max(maxDistance, numBuckets)

            Table = Tensor.Random(New Integer() {numBuckets, nHeads}, -0.02, 0.02, seed)
            _optimizer = New Optimizer(Table)
        End Sub

        Public ReadOnly Property NumBuckets As Integer
            Get
                Return _numBuckets
            End Get
        End Property

        Public ReadOnly Property NumHeads As Integer
            Get
                Return _nHeads
            End Get
        End Property

        Public ReadOnly Property Gradient As Tensor
            Get
                Return _optimizer.Gradient
            End Get
        End Property

        ''' <summary>一次前向的桶号快照（头之间共享）。</summary>
        Public Class Cache

            Public Property Buckets As Integer(,)
            Public Property Batch As Integer
            Public Property SeqLen As Integer

        End Class

        ''' <summary>构建（或复用）桶号矩阵。</summary>
        Public Function Build(batch As Integer, seqLen As Integer, causal As Boolean) As Cache
            If _cachedBuckets Is Nothing OrElse _cachedSeqLen <> seqLen OrElse _cachedCausal <> causal Then
                Dim buckets(seqLen - 1, seqLen - 1) As Integer

                For i As Integer = 0 To seqLen - 1
                    For j As Integer = 0 To seqLen - 1
                        buckets(i, j) = bucketOf(i, j, causal)
                    Next
                Next

                _cachedBuckets = buckets
                _cachedSeqLen = seqLen
                _cachedCausal = causal
            End If

            Return New Cache With {
                .Buckets = _cachedBuckets,
                .Batch = batch,
                .SeqLen = seqLen
            }
        End Function

        ''' <summary>把偏置加到注意力分数上（就地）。</summary>
        Public Sub Apply(scores As Tensor, cache As Cache, head As Integer)
            Dim data As Double() = scores.Data
            Dim buckets As Integer(,) = cache.Buckets
            Dim tableData As Double() = Table.Data
            Dim seqLen As Integer = cache.SeqLen

            For b As Integer = 0 To cache.Batch - 1
                For i As Integer = 0 To seqLen - 1
                    Dim rowOffset As Integer = (b * seqLen + i) * seqLen

                    For j As Integer = 0 To seqLen - 1
                        data(rowOffset + j) += tableData(buckets(i, j) * _nHeads + head)
                    Next
                Next
            Next

            Call scores.MarkHostModified()
        End Sub

        ''' <summary>把分数梯度按桶累加回表。</summary>
        Public Sub Accumulate(cache As Cache, head As Integer, dScores As Tensor)
            Dim grad As Double() = _optimizer.Gradient.Data
            Dim values As Double() = dScores.Data
            Dim buckets As Integer(,) = cache.Buckets
            Dim seqLen As Integer = cache.SeqLen

            For b As Integer = 0 To cache.Batch - 1
                For i As Integer = 0 To seqLen - 1
                    Dim rowOffset As Integer = (b * seqLen + i) * seqLen

                    For j As Integer = 0 To seqLen - 1
                        Dim bucket As Integer = buckets(i, j)
                        grad(bucket * _nHeads + head) += values(rowOffset + j)
                    Next
                Next
            Next

            Call _optimizer.Gradient.MarkHostModified()
        End Sub

        Public Sub ZeroGradient()
            _optimizer.ZeroGrad()
        End Sub

        Public Sub Update(learningRate As Double, updateStep As Integer)
            _optimizer.MakeTrainingStep(learningRate, updateStep, Table)
        End Sub

        Private Function bucketOf(i As Integer, j As Integer, causal As Boolean) As Integer
            Dim relative As Integer = j - i
            Dim buckets As Integer = _numBuckets
            Dim offset As Integer = 0

            If causal Then
                relative = -std.Min(relative, 0)
            Else
                buckets \= 2
                offset = If(relative > 0, buckets, 0)
                relative = std.Abs(relative)
            End If

            Dim maxExact As Integer = buckets \ 2

            If relative < maxExact Then Return relative + offset

            Dim ratio As Double = std.Log(relative / CDbl(maxExact)) /
                                  std.Log(_maxDistance / CDbl(maxExact))
            Dim large As Integer = maxExact + CInt(std.Truncate(ratio * (buckets - maxExact)))

            large = std.Min(large, buckets - 1)

            Return large + offset
        End Function

    End Class

End Namespace
