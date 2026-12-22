' Gpt2Generator —— 原版 GPT-2 的自回归文本生成，支持 KV Cache 与无缓存对照。

Imports Microsoft.VisualBasic.Data.NLP.GPT.Generation
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Gpt2

    ''' <summary>原版 GPT-2 的文本生成封装。</summary>
    Public Class Gpt2Generator

        Private ReadOnly _model As Gpt2Model
        Private ReadOnly _tokenizer As GptTokenizer

        ''' <summary>
        ''' 为 GPT-2 模型与分词器创建生成器。
        ''' </summary>
        Public Sub New(model As Gpt2Model, tokenizer As GptTokenizer)
            If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
            If tokenizer Is Nothing Then Throw New ArgumentNullException(NameOf(tokenizer))

            If tokenizer.TotalVocabSize > model.Config.VocabSize Then
                Throw New ArgumentException(
                    $"分词器完整词表大小 {tokenizer.TotalVocabSize} 超过模型 VocabSize {model.Config.VocabSize}")
            End If

            _model = model
            _tokenizer = tokenizer
        End Sub

        ''' <summary>被驱动的 GPT-2 模型。</summary>
        Public ReadOnly Property Model As Gpt2Model
            Get
                Return _model
            End Get
        End Property

        ''' <summary>与模型绑定的文本分词器。</summary>
        Public ReadOnly Property Tokenizer As GptTokenizer
            Get
                Return _tokenizer
            End Get
        End Property

        ''' <summary>
        ''' 从文本 prompt 生成续写。
        ''' </summary>
        ''' <remarks>
        ''' 与 <see cref="GptGenerator"/> 保持相同的上下文预算规则：校验
        ''' <c>MaxNewTokens &lt; ContextLength</c>，并把 prompt 从左侧截断到
        ''' <c>ContextLength - MaxNewTokens</c> 个 token。默认在分词器 EOS 处停止。
        ''' </remarks>
        Public Function Generate(prompt As String, Optional options As GptGenerationOptions = Nothing) As Gpt2GenerationResult
            If prompt Is Nothing Then Throw New ArgumentNullException(NameOf(prompt))

            Dim opt = If(options, New GptGenerationOptions())
            Call opt.Validate()

            Dim config = _model.Config
            Dim tokenizer = _tokenizer

            If opt.MaxNewTokens >= config.ContextLength Then
                Throw New ArgumentException(
                    $"MaxNewTokens({opt.MaxNewTokens}) 必须小于模型上下文长度 {config.ContextLength}，以保证至少保留一个 prompt token",
                    NameOf(options))
            End If

            Dim promptIds = tokenizer.Encode(prompt)

            If promptIds.Length = 0 Then
                promptIds = EmptyPromptSeed(tokenizer)
            End If

            For Each id As Integer In promptIds
                If id < 0 OrElse id >= config.VocabSize Then
                    Throw New System.IO.InvalidDataException($"prompt 编码产生了越界 token id {id}")
                End If
            Next

            Dim budget = config.ContextLength - opt.MaxNewTokens
            Dim dropped As Integer = 0

            If promptIds.Length > budget Then
                dropped = promptIds.Length - budget
                Dim kept(budget - 1) As Integer
                Call Array.Copy(promptIds, promptIds.Length - budget, kept, 0, budget)
                promptIds = kept
            End If

            Dim stopTokenIds = ResolveStopTokens(opt, tokenizer, config.VocabSize)
            Dim sampler As New LLMSampler(opt.Sampling)
            Dim history As New List(Of Integer)(promptIds)
            Dim generated As New List(Of Integer)()
            Dim cache As Gpt2KvCache = Nothing
            Dim logits As Double()

            If opt.UseCache Then
                cache = _model.CreateKvCache(config.ContextLength)
                Dim first = _model.ForwardCached(promptIds, cache)
                logits = RowLogits(first, promptIds.Length - 1, config.VocabSize)
            Else
                logits = LastLogitsWithoutCache(promptIds)
            End If

            Dim stopped As Boolean = False

            For stepIndex As Integer = 1 To opt.MaxNewTokens
                If opt.LogitsProcessor IsNot Nothing Then
                    logits = opt.LogitsProcessor(logits, stepIndex)
                End If

                Dim token = sampler.Sample(logits, history)

                generated.Add(token)
                history.Add(token)

                If stopTokenIds IsNot Nothing AndAlso Array.IndexOf(stopTokenIds, token) >= 0 Then
                    stopped = True
                    Exit For
                End If

                If stepIndex = opt.MaxNewTokens Then Exit For

                If opt.UseCache Then
                    Dim nextLogits = _model.ForwardCached(New Integer() {token}, cache)
                    logits = RowLogits(nextLogits, 0, config.VocabSize)
                Else
                    logits = LastLogitsWithoutCache(history.ToArray())
                End If
            Next

            Dim generatedText = tokenizer.Decode(generated)
            Dim fullText = tokenizer.Decode(history)
            Dim cacheBytes = If(cache Is Nothing, 0L, cache.CacheBytes)

            Return New Gpt2GenerationResult(
                fullText,
                generatedText,
                CType(promptIds.Clone(), Integer()),
                dropped,
                generated,
                stopped,
                opt.UseCache,
                cacheBytes
            )
        End Function

        Private Function LastLogitsWithoutCache(ids As Integer()) As Double()
            Dim matrix(0, ids.Length - 1) As Integer

            For i As Integer = 0 To ids.Length - 1
                matrix(0, i) = ids(i)
            Next

            Dim logits = _model.Forward(matrix, isTraining:=False)

            Return RowLogits(logits, ids.Length - 1, _model.Config.VocabSize)
        End Function

        Private Shared Function RowLogits(logits As Tensor, rowIndex As Integer, vocab As Integer) As Double()
            Dim result(vocab - 1) As Double
            Call Array.Copy(logits.Data, rowIndex * vocab, result, 0, vocab)
            Return result
        End Function

        Private Shared Function EmptyPromptSeed(tokenizer As GptTokenizer) As Integer()
            If tokenizer.BosId >= 0 Then Return New Integer() {tokenizer.BosId}
            If tokenizer.EosId >= 0 Then Return New Integer() {tokenizer.EosId}

            Throw New ArgumentException("prompt 编码后为空；请提供非空文本，或使用定义了 BOS/EOS 的分词器作为起始 token")
        End Function

        Private Shared Function ResolveStopTokens(options As GptGenerationOptions,
                                                  tokenizer As GptTokenizer,
                                                  vocabSize As Integer) As Integer()

            Dim stops As Integer()

            If options.StopTokenIds Is Nothing Then
                stops = If(tokenizer.EosId >= 0, New Integer() {tokenizer.EosId}, Nothing)
            Else
                stops = CType(options.StopTokenIds.Clone(), Integer())
            End If

            If stops IsNot Nothing Then
                For Each id As Integer In stops
                    If id < 0 OrElse id >= vocabSize Then
                        Throw New ArgumentException($"停止 token id {id} 超出词表大小 {vocabSize}", NameOf(options))
                    End If
                Next
            End If

            Return stops
        End Function

    End Class

End Namespace
