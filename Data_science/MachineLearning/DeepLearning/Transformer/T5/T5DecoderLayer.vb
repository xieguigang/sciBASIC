' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5DecoderLayer.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Transformer.T5

    ''' <summary>T5 解码器层：因果自注意力 + 交叉注意力 + FFN，全部 Pre-Norm。</summary>
    Public Class T5DecoderLayer

        Public Property SelfAttention As T5Attention
        Public Property CrossAttention As T5Attention
        Public Property FeedForward As T5FeedForward
        Public ReadOnly Property Norm1 As RmsNorm
        Public ReadOnly Property Norm2 As RmsNorm
        Public ReadOnly Property Norm3 As RmsNorm
        Public Property Bias As T5RelativePositionBias

        Public Sub New(config As T5Config, bias As T5RelativePositionBias, Optional seed As Integer = 42)
            Me.Bias = bias
            SelfAttention = New T5Attention(config.DModel, config.NHeads, config.DKv, True, 1.0, seed)
            SelfAttention.Bias = bias
            CrossAttention = New T5Attention(config.DModel, config.NHeads, config.DKv, False, 1.0, seed + 20)
            FeedForward = New T5FeedForward(config.DModel, config.Dff, config.FeedForward, seed + 30)
            Norm1 = New RmsNorm(config.DModel, config.Eps)
            Norm2 = New RmsNorm(config.DModel, config.Eps)
            Norm3 = New RmsNorm(config.DModel, config.Eps)
        End Sub

        Public Class Cache

            Public Property Input As Tensor
            Public Property Norm1 As Tensor
            Public Property Norm1Cache As RmsNorm.Cache
            Public Property SelfAttention As Tensor
            Public Property SelfCache As T5Attention.Cache
            Public Property Sum1 As Tensor
            Public Property Norm2 As Tensor
            Public Property Norm2Cache As RmsNorm.Cache
            Public Property CrossAttention As Tensor
            Public Property CrossCache As T5Attention.Cache
            Public Property Sum2 As Tensor
            Public Property Norm3 As Tensor
            Public Property Norm3Cache As RmsNorm.Cache
            Public Property FeedForward As Tensor
            Public Property FeedForwardCache As T5FeedForward.Cache

        End Class

        Private _lastCache As Cache

        Public ReadOnly Property LastCache As Cache
            Get
                Return _lastCache
            End Get
        End Property

        Public Function Forward(x As Tensor, encoderOutput As Tensor,
                                decoderMask As Boolean(,), encoderMask As Boolean(,),
                                biasCache As T5RelativePositionBias.Cache) As Tensor
            Dim norm1Out = Norm1.Forward(x)
            Dim selfOut = SelfAttention.ForwardSelf(norm1Out, decoderMask, biasCache)
            Dim sum1 = TensorOpsEx.AddTensors(x, selfOut)

            Dim norm2Out = Norm2.Forward(sum1)
            Dim crossOut = CrossAttention.ForwardCross(encoderOutput, norm2Out, decoderMask, encoderMask)
            Dim sum2 = TensorOpsEx.AddTensors(sum1, crossOut)

            Dim norm3Out = Norm3.Forward(sum2)
            Dim ff = FeedForward.Forward(norm3Out)
            Dim output = TensorOpsEx.AddTensors(sum2, ff)

            _lastCache = New Cache With {
                .Input = x,
                .Norm1 = norm1Out,
                .Norm1Cache = Norm1.LastCache,
                .SelfAttention = selfOut,
                .SelfCache = SelfAttention.LastCache,
                .Sum1 = sum1,
                .Norm2 = norm2Out,
                .Norm2Cache = Norm2.LastCache,
                .CrossAttention = crossOut,
                .CrossCache = CrossAttention.LastCache,
                .Sum2 = sum2,
                .Norm3 = norm3Out,
                .Norm3Cache = Norm3.LastCache,
                .FeedForward = ff,
                .FeedForwardCache = FeedForward.LastCache
            }

            Return output
        End Function

        ''' <summary>兼容入口：单独使用该层时自行构建桶号。</summary>
        Public Function Forward(x As Tensor, encoderOutput As Tensor,
                                decoderMask As Boolean(,), encoderMask As Boolean(,)) As Tensor
            Return Forward(x, encoderOutput, decoderMask, encoderMask,
                           Bias.Build(x.Shape(0), x.Shape(1), True))
        End Function

        Public Function Backward(cache As Cache, dOut As Tensor, ByRef dEncoderOutput As Tensor) As Tensor
            If cache Is Nothing Then cache = _lastCache
            If cache Is Nothing Then Throw New InvalidOperationException("必须先执行前向传播")

            Dim dFf = FeedForward.Backward(cache.FeedForwardCache, dOut)
            Dim dNorm3 = Norm3.Backward(cache.Norm3Cache, dFf)
            Dim dSum2 = TensorOpsEx.AddTensors(dOut, dNorm3)

            Dim dCross As Tensor = Nothing
            Dim dNorm2 = CrossAttention.Backward(cache.CrossCache, dSum2, dCross)
            Dim dCrossNorm = Norm2.Backward(cache.Norm2Cache, dNorm2)
            Dim dSum1 = TensorOpsEx.AddTensors(dSum2, dCrossNorm)

            If dCross IsNot Nothing Then
                If dEncoderOutput Is Nothing Then
                    dEncoderOutput = dCross
                Else
                    Call TensorOps.Accumulate(dEncoderOutput, dCross)
                End If
            End If

            Dim ignore As Tensor = Nothing
            Dim dSelf = SelfAttention.Backward(cache.SelfCache, dSum1, ignore)
            Dim dNorm1 = Norm1.Backward(cache.Norm1Cache, dSelf)

            Return TensorOpsEx.AddTensors(dSum1, dNorm1)
        End Function

        Public Sub ZeroGradients()
            SelfAttention.ZeroGradients()
            CrossAttention.ZeroGradients()
            FeedForward.ZeroGradients()
            Norm1.ZeroGradients()
            Norm2.ZeroGradients()
            Norm3.ZeroGradients()
        End Sub

        Public Sub Update(learningRate As Double, updateStep As Integer)
            SelfAttention.Update(learningRate, updateStep)
            CrossAttention.Update(learningRate, updateStep)
            FeedForward.Update(learningRate, updateStep)
            Norm1.MakeTrainingStep(learningRate, updateStep)
            Norm2.MakeTrainingStep(learningRate, updateStep)
            Norm3.MakeTrainingStep(learningRate, updateStep)
        End Sub

    End Class

End Namespace
