' GptBatchBuilder —— 把扁平语料切成固定长度窗口，并复用 LMBatch 的右移/掩码规则。

Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer
Imports System.Collections.Generic
Imports System.Runtime.CompilerServices

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Corpus

    ''' <summary>把 <see cref="GptCorpus"/> 转换为可交给 <see cref="LMTrainer"/> 的批次。</summary>
    Public NotInheritable Class GptBatchBuilder

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 构造训练批次。
        ''' </summary>
        ''' <param name="corpus">扁平 token 语料。</param>
        ''' <param name="options">窗口与批次参数。</param>
        ''' <param name="config">模型配置，用于校验上下文长度与词表范围。</param>
        ''' <param name="fallbackPadTokenId">
        ''' 当 <paramref name="options"/>.PadTokenId 未指定时使用的填充编号（通常传分词器 PAD）。
        ''' 仍为空时回退到语料的 EOS。
        ''' </param>
        ''' <remarks>
        ''' 每个窗口包含 <c>SequenceLength + 1</c> 个 token，最后一个短窗口用 PAD 补齐；
        ''' 填充位置的目标在 <see cref="LMBatch.LossMask"/> 中为 False。右移目标和损失掩码
        ''' 完全交给现有 <see cref="LMBatch.Create"/> 生成。若末尾窗口只剩一个真实 token，
        ''' 它无法构成任何预测目标，会被直接丢弃。
        ''' </remarks>
        Public Shared Function Build(corpus As GptCorpus,
                                     options As GptBatchOptions,
                                     config As GptConfig,
                                     Optional fallbackPadTokenId As Integer = -1) As IReadOnlyList(Of LMBatch)

            If config Is Nothing Then Throw New ArgumentNullException(NameOf(config))

            Call config.Validate()

            Return Build(corpus, options, config.VocabSize, config.ContextLength, fallbackPadTokenId)
        End Function

        ''' <summary>
        ''' 使用显式词表大小与上下文长度构造训练批次（供不依赖 <see cref="GptConfig"/> 的模型复用）。
        ''' </summary>
        Public Shared Function Build(corpus As GptCorpus,
                                     options As GptBatchOptions,
                                     vocabSize As Integer,
                                     contextLength As Integer,
                                     Optional fallbackPadTokenId As Integer = -1) As IReadOnlyList(Of LMBatch)

            If corpus Is Nothing Then Throw New ArgumentNullException(NameOf(corpus))
            If options Is Nothing Then Throw New ArgumentNullException(NameOf(options))
            If vocabSize <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(vocabSize))
            If contextLength <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(contextLength))

            Call options.Validate()

            If options.SequenceLength > contextLength Then
                Throw New ArgumentException(
                    $"SequenceLength({options.SequenceLength}) 不能超过模型上下文长度 {contextLength}",
                    NameOf(options))
            End If

            Dim tokens = corpus.TokenIds

            If tokens.Length < 2 Then
                Throw New ArgumentException("语料至少需要 2 个 token 才能构造一个预测目标", NameOf(corpus))
            End If

            For Each id As Integer In tokens
                If id < 0 OrElse id >= vocabSize Then
                    Throw New ArgumentException($"语料包含越界 token id {id}（词表大小 {vocabSize}）", NameOf(corpus))
                End If
            Next

            Dim padTokenId As Integer = options.PadTokenId

            If padTokenId < 0 Then padTokenId = fallbackPadTokenId
            If padTokenId < 0 Then padTokenId = corpus.EosId

            If padTokenId < 0 Then
                Throw New InvalidOperationException("没有可用的填充 token；请设置 GptBatchOptions.PadTokenId 或为语料提供 EOS")
            End If

            If padTokenId >= vocabSize Then
                Throw New ArgumentException($"填充 token id {padTokenId} 超出词表大小 {vocabSize}")
            End If

            Dim windowLength = options.SequenceLength + 1
            Dim windowCount = (tokens.Length + windowLength - 1) \ windowLength

            ' 末尾窗口只有一个真实 token 时，右移之后没有任何可监督的目标；
            ' 保留它只会得到全掩码样本，因此直接丢弃。
            If tokens.Length - (windowCount - 1) * windowLength < 2 Then
                windowCount -= 1
            End If

            Dim order(windowCount - 1) As Integer

            For i As Integer = 0 To windowCount - 1
                order(i) = i
            Next

            If options.Shuffle Then
                Dim rng As Random = If(options.Seed.HasValue, New Random(options.Seed.Value), New Random())
                Shuffle(order, rng)
            End If

            Dim batches As New List(Of LMBatch)()

            For batchStart As Integer = 0 To windowCount - 1 Step options.BatchSize
                Dim batchCount = System.Math.Min(options.BatchSize, windowCount - batchStart)
                Dim rows(batchCount - 1)() As Integer
                Dim masks(batchCount - 1)() As Boolean

                For b As Integer = 0 To batchCount - 1
                    Dim windowIndex = order(batchStart + b)
                    Dim sourceStart = windowIndex * windowLength
                    Dim realLength = System.Math.Min(windowLength, tokens.Length - sourceStart)

                    Dim row(windowLength - 1) As Integer
                    Dim mask(windowLength - 1) As Boolean

                    For i As Integer = 0 To realLength - 1
                        row(i) = tokens(sourceStart + i)
                        mask(i) = True
                    Next

                    For i As Integer = realLength To windowLength - 1
                        row(i) = padTokenId
                        mask(i) = False
                    Next

                    rows(b) = row
                    masks(b) = mask
                Next

                batches.Add(LMBatch.Create(rows, masks, padTokenId))
            Next

            Return batches
        End Function

        Private Shared Sub Shuffle(Of T)(items As T(), rng As Random)
            For i As Integer = items.Length - 1 To 1 Step -1
                Dim j = rng.Next(i + 1)
                Dim tmp = items(i)
                items(i) = items(j)
                items(j) = tmp
            Next
        End Sub

    End Class

End Namespace
