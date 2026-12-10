' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5EncoderLayer.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Transformer.T5

    ''' <summary>T5 Pre-Norm 编码器层：<c>x + attn(RMSNorm(x))</c>、<c>h + ffn(RMSNorm(h))</c>。</summary>
    Public Class T5EncoderLayer

        Public Property SelfAttention As T5Attention
        Public Property FeedForward As T5FeedForward
        Public ReadOnly Property Norm1 As RmsNorm
        Public ReadOnly Property Norm2 As RmsNorm
        Public Property Bias As T5RelativePositionBias

        Public Sub New(config As T5Config, bias As T5RelativePositionBias, Optional seed As Integer = 42)
            Me.Bias = bias
            SelfAttention = New T5Attention(config.DModel, config.NHeads, config.DKv, False, 1.0, seed)
            SelfAttention.Bias = bias
            FeedForward = New T5FeedForward(config.DModel, config.Dff, config.FeedForward, seed + 10)
            Norm1 = New RmsNorm(config.DModel, config.Eps)
            Norm2 = New RmsNorm(config.DModel, config.Eps)
        End Sub

        Public Class Cache

            Public Property Input As Tensor
            Public Property Norm1 As Tensor
            Public Property Norm1Cache As RmsNorm.Cache
            Public Property Attention As Tensor
            Public Property AttentionCache As T5Attention.Cache
            Public Property Sum1 As Tensor
            Public Property Norm2 As Tensor
            Public Property Norm2Cache As RmsNorm.Cache
            Public Property FeedForward As Tensor
            Public Property FeedForwardCache As T5FeedForward.Cache

        End Class

        Private _lastCache As Cache

        Public ReadOnly Property LastCache As Cache
            Get
                Return _lastCache
            End Get
        End Property

        ''' <summary>
        ''' 前向；<paramref name="biasCache"/> 由模型统一构建，供全部层共享。
        ''' </summary>
        Public Function Forward(x As Tensor, mask As Boolean(,),
                                biasCache As T5RelativePositionBias.Cache) As Tensor
            Dim norm1Out = Norm1.Forward(x)
            Dim attention = SelfAttention.ForwardSelf(norm1Out, mask, biasCache)
            Dim sum1 = TensorOpsEx.AddTensors(x, attention)
            Dim norm2Out = Norm2.Forward(sum1)
            Dim ff = FeedForward.Forward(norm2Out)
            Dim output = TensorOpsEx.AddTensors(sum1, ff)

            _lastCache = New Cache With {
                .Input = x,
                .Norm1 = norm1Out,
                .Norm1Cache = Norm1.LastCache,
                .Attention = attention,
                .AttentionCache = SelfAttention.LastCache,
                .Sum1 = sum1,
                .Norm2 = norm2Out,
                .Norm2Cache = Norm2.LastCache,
                .FeedForward = ff,
                .FeedForwardCache = FeedForward.LastCache
            }

            Return output
        End Function

        ''' <summary>兼容入口：单独使用该层时自行构建桶号。</summary>
        Public Function Forward(x As Tensor, mask As Boolean(,)) As Tensor
            Return Forward(x, mask, Bias.Build(x.Shape(0), x.Shape(1), False))
        End Function

        Public Function Backward(cache As Cache, dOut As Tensor) As Tensor
            If cache Is Nothing Then cache = _lastCache
            If cache Is Nothing Then Throw New InvalidOperationException("必须先执行前向传播")

            Dim dFf = FeedForward.Backward(cache.FeedForwardCache, dOut)
            Dim dNorm2 = Norm2.Backward(cache.Norm2Cache, dFf)
            Dim dSum1 = TensorOpsEx.AddTensors(dOut, dNorm2)

            Dim ignore As Tensor = Nothing
            Dim dAttention = SelfAttention.Backward(cache.AttentionCache, dSum1, ignore)
            Dim dNorm1 = Norm1.Backward(cache.Norm1Cache, dAttention)

            Return TensorOpsEx.AddTensors(dSum1, dNorm1)
        End Function

        Public Sub ZeroGradients()
            SelfAttention.ZeroGradients()
            FeedForward.ZeroGradients()
            Norm1.ZeroGradients()
            Norm2.ZeroGradients()
        End Sub

        Public Sub Update(learningRate As Double, updateStep As Integer)
            SelfAttention.Update(learningRate, updateStep)
            FeedForward.Update(learningRate, updateStep)
            Norm1.MakeTrainingStep(learningRate, updateStep)
            Norm2.MakeTrainingStep(learningRate, updateStep)
        End Sub

    End Class

End Namespace
