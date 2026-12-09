' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5Model.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Transformer.T5

    ''' <summary>
    ''' T5 编码器-解码器：共享词嵌入、相对位置偏置、RMSNorm、前馈网络、tied 输出层。
    ''' </summary>
    Public Class T5Model

        Public Property Config As T5Config
        Public Property Embedding As T5Embedding
        Public Property EncoderBias As T5RelativePositionBias
        Public Property DecoderBias As T5RelativePositionBias
        Public Property EncoderLayers As New List(Of T5EncoderLayer)
        Public Property DecoderLayers As New List(Of T5DecoderLayer)
        Public ReadOnly Property EncoderNorm As RmsNorm
        Public ReadOnly Property DecoderNorm As RmsNorm

        Public Sub New(config As T5Config, Optional seed As Integer = 42)
            Call config.Validate()

            Me.Config = config
            Embedding = New T5Embedding(config.VocabSize, config.DModel, seed)
            EncoderBias = New T5RelativePositionBias(config.NumBuckets, config.NHeads, config.MaxDistance, seed + 1)

            For i As Integer = 0 To config.NLayers - 1
                EncoderLayers.Add(New T5EncoderLayer(config, EncoderBias, seed + 100 + i * 10))
            Next

            EncoderNorm = New RmsNorm(config.DModel, config.Eps)

            If config.DecoderLayers > 0 Then
                DecoderBias = New T5RelativePositionBias(config.NumBuckets, config.NHeads, config.MaxDistance, seed + 2)

                For i As Integer = 0 To config.DecoderLayers - 1
                    DecoderLayers.Add(New T5DecoderLayer(config, DecoderBias, seed + 200 + i * 10))
                Next

                DecoderNorm = New RmsNorm(config.DModel, config.Eps)
            End If
        End Sub

        ''' <summary>是否存在解码器（encoder-only 检查点为 False）。</summary>
        Public ReadOnly Property HasDecoder As Boolean
            Get
                Return DecoderNorm IsNot Nothing
            End Get
        End Property

        Public Class ForwardCache

            Public Property EncoderInput As Tensor
            Public Property EncoderCaches As New List(Of T5EncoderLayer.Cache)
            Public Property EncoderOutput As Tensor
            Public Property EncoderNormCache As RmsNorm.Cache
            Public Property DecoderInput As Tensor
            Public Property DecoderCaches As New List(Of T5DecoderLayer.Cache)
            Public Property DecoderOutput As Tensor
            Public Property DecoderNormCache As RmsNorm.Cache
            Public Property LogProbs As Tensor

        End Class

        Private _lastCache As ForwardCache

        ''' <summary>编码器前向，返回 <c>[B,S,d_model]</c> 的 last_hidden_state。</summary>
        Public Function Encode(ids As Integer(,), mask As Boolean(,)) As Tensor
            Dim encoded = Embedding.Forward(ids)
            Dim biasCache = EncoderBias.Build(ids.GetLength(0), ids.GetLength(1), False)

            For Each layer As T5EncoderLayer In EncoderLayers
                encoded = layer.Forward(encoded, mask, biasCache)
            Next

            Return EncoderNorm.Forward(encoded)
        End Function

        ''' <summary>完整前向，返回 <c>[B,T,vocab]</c> 的 log 概率。</summary>
        Public Function Forward(encoderIds As Integer(,), decoderIds As Integer(,),
                                 encoderMask As Boolean(,), decoderMask As Boolean(,),
                                 Optional isTraining As Boolean = True) As Tensor
            If Not HasDecoder Then Throw New InvalidOperationException("该 T5 模型没有解码器（encoder-only）")

            Dim cache As New ForwardCache()
            Dim encoded = Embedding.Forward(encoderIds)
            Dim encBias = EncoderBias.Build(encoderIds.GetLength(0), encoderIds.GetLength(1), False)

            cache.EncoderInput = encoded

            For Each layer As T5EncoderLayer In EncoderLayers
                encoded = layer.Forward(encoded, encoderMask, encBias)
                cache.EncoderCaches.Add(layer.LastCache)
            Next

            cache.EncoderOutput = encoded
            encoded = EncoderNorm.Forward(encoded)
            cache.EncoderNormCache = EncoderNorm.LastCache

            Dim decoded = Embedding.Forward(decoderIds)
            Dim decBias = DecoderBias.Build(decoderIds.GetLength(0), decoderIds.GetLength(1), True)

            cache.DecoderInput = decoded

            For Each layer As T5DecoderLayer In DecoderLayers
                decoded = layer.Forward(decoded, encoded, decoderMask, encoderMask, decBias)
                cache.DecoderCaches.Add(layer.LastCache)
            Next

            cache.DecoderOutput = decoded
            decoded = DecoderNorm.Forward(decoded)
            cache.DecoderNormCache = DecoderNorm.LastCache

            Dim outputWeights = TensorOps.TransposeLastTwo(Embedding.Weights)
            Dim logits = TensorOps.BatchedMatMul(decoded, outputWeights)
            Dim logProbs = TensorOpsEx.LogSoftmaxLastDim(logits)

            cache.LogProbs = logProbs
            _lastCache = cache

            Return logProbs
        End Function

        ''' <summary>一次训练步：交叉熵 → 反向 → AdamW 更新。</summary>
        Public Function TrainStep(encoderIds As Integer(,), decoderIds As Integer(,),
                                  encoderMask As Boolean(,), decoderMask As Boolean(,),
                                  labels As Integer(,), learningRate As Double, updateStep As Integer,
                                  Optional ignoreIndex As Integer = -100) As Double
            Call zeroGradients()

            Dim logProbs = Forward(encoderIds, decoderIds, encoderMask, decoderMask, True)
            Dim cache = _lastCache
            Dim targets = flatten(labels)
            Dim dLogits As Tensor = Nothing
            Dim loss As Double = TensorOpsEx.NllLoss(logProbs, targets, ignoreIndex, dLogits)

            Dim outputWeights = TensorOps.TransposeLastTwo(Embedding.Weights)
            Dim dDecoded As Tensor = Nothing, dOutputWeights As Tensor = Nothing

            Call TensorOps.BatchedMatMulBackward(dLogits, cache.DecoderOutput,
                                                 outputWeights, dDecoded, dOutputWeights)
            Dim dShared = TensorOps.TransposeLastTwo(dOutputWeights)
            Call Embedding.AccumulateWeightGradient(dShared)

            dDecoded = DecoderNorm.Backward(cache.DecoderNormCache, dDecoded)

            Dim dEncoded As Tensor = Nothing

            For i As Integer = DecoderLayers.Count - 1 To 0 Step -1
                dDecoded = DecoderLayers(i).Backward(cache.DecoderCaches(i), dDecoded, dEncoded)
            Next

            If dEncoded Is Nothing Then
                dEncoded = TensorOps.ZerosLike(cache.EncoderOutput)
            End If

            dEncoded = EncoderNorm.Backward(cache.EncoderNormCache, dEncoded)

            For i As Integer = EncoderLayers.Count - 1 To 0 Step -1
                dEncoded = EncoderLayers(i).Backward(cache.EncoderCaches(i), dEncoded)
            Next

            Call Embedding.Backward(dEncoded, encoderIds)
            Call Embedding.Backward(dDecoded, decoderIds)

            Call update(learningRate, updateStep)

            Return loss
        End Function

        Public Sub zeroGradients()
            Embedding.ZeroGradients()
            EncoderBias.ZeroGradient()
            EncoderNorm.ZeroGradients()

            If DecoderBias IsNot Nothing Then DecoderBias.ZeroGradient()
            If DecoderNorm IsNot Nothing Then DecoderNorm.ZeroGradients()

            For Each layer As T5EncoderLayer In EncoderLayers
                layer.ZeroGradients()
            Next

            For Each layer As T5DecoderLayer In DecoderLayers
                layer.ZeroGradients()
            Next
        End Sub

        Public Sub update(learningRate As Double, updateStep As Integer)
            Embedding.Update(learningRate, updateStep)
            EncoderBias.Update(learningRate, updateStep)
            EncoderNorm.MakeTrainingStep(learningRate, updateStep)

            If DecoderBias IsNot Nothing Then DecoderBias.Update(learningRate, updateStep)
            If DecoderNorm IsNot Nothing Then DecoderNorm.MakeTrainingStep(learningRate, updateStep)

            For Each layer As T5EncoderLayer In EncoderLayers
                layer.Update(learningRate, updateStep)
            Next

            For Each layer As T5DecoderLayer In DecoderLayers
                layer.Update(learningRate, updateStep)
            Next
        End Sub

        Public Function ParameterCount() As Long
            Dim total As Long = Embedding.Weights.Length + EncoderBias.Table.Length
            total += EncoderNorm.Gamma.Length

            For Each layer As T5EncoderLayer In EncoderLayers
                total += attentionParameters(layer.SelfAttention)
                total += ffnParameters(layer.FeedForward)
                total += layer.Norm1.Gamma.Length + layer.Norm2.Gamma.Length
            Next

            If DecoderBias IsNot Nothing Then total += DecoderBias.Table.Length
            If DecoderNorm IsNot Nothing Then total += DecoderNorm.Gamma.Length

            For Each layer As T5DecoderLayer In DecoderLayers
                total += attentionParameters(layer.SelfAttention) + attentionParameters(layer.CrossAttention)
                total += ffnParameters(layer.FeedForward)
                total += layer.Norm1.Gamma.Length + layer.Norm2.Gamma.Length + layer.Norm3.Gamma.Length
            Next

            Return total
        End Function

        Private Shared Function attentionParameters(attention As T5Attention) As Long
            Dim total As Long = 0

            For h As Integer = 0 To attention.QueryWeights.Length - 1
                total += attention.QueryWeights(h).Length + attention.KeyWeights(h).Length + attention.ValueWeights(h).Length
            Next

            Return total + attention.OutputWeights.Length
        End Function

        Private Shared Function ffnParameters(ffn As T5FeedForward) As Long
            Dim total As Long = ffn.Wi0.Length + ffn.Wo.Length

            If ffn.Wi1 IsNot Nothing Then total += ffn.Wi1.Length

            Return total
        End Function

        Private Shared Function flatten(values As Integer(,)) As Integer()
            Dim result(values.Length - 1) As Integer

            For i As Integer = 0 To values.GetLength(0) - 1
                For j As Integer = 0 To values.GetLength(1) - 1
                    result(i * values.GetLength(1) + j) = values(i, j)
                Next
            Next

            Return result
        End Function

    End Class

End Namespace
