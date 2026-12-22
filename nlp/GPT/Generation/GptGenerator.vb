' GptGenerator —— 文本级 GPT 生成封装，负责上下文预算、停止 token 与解码。

Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports Microsoft.VisualBasic.DeepLearning.LLM.Generator
Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Generation

    ''' <summary>组合 GPT 模型、分词器与现有采样器完成文本生成。</summary>
    Public Class GptGenerator

        Private ReadOnly _model As GptModel

        ''' <summary>为模型创建文本生成器。</summary>
        Public Sub New(model As GptModel)
            If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
            _model = model
        End Sub

        ''' <summary>被驱动的模型。</summary>
        Public ReadOnly Property Model As GptModel
            Get
                Return _model
            End Get
        End Property

        ''' <summary>
        ''' 从文本 prompt 生成续写。
        ''' </summary>
        ''' <remarks>
        ''' 为保证 prompt 加新生成 token 不超过模型上下文长度，本方法会先校验
        ''' <c>MaxNewTokens &lt; ContextLength</c>，再把 prompt 从左侧截断到
        ''' <c>ContextLength - MaxNewTokens</c> 个 token。被丢弃的数量记录在
        ''' <see cref="GptGenerationResult.DroppedPromptTokens"/>。
        ''' </remarks>
        Public Function Generate(prompt As String, Optional options As GptGenerationOptions = Nothing) As GptGenerationResult
            If prompt Is Nothing Then Throw New ArgumentNullException(NameOf(prompt))

            Dim opt = If(options, New GptGenerationOptions())
            Call opt.Validate()

            Dim config = _model.Config
            Dim tokenizer = _model.Tokenizer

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
            Dim generator As New TextGenerator(_model.Engine, sampler)

            Dim engineOptions As New GenerationOptions With {
                .MaxNewTokens = opt.MaxNewTokens,
                .UseCache = opt.UseCache,
                .StopTokenIds = stopTokenIds,
                .LogitsProcessor = opt.LogitsProcessor,
                .TrackTiming = opt.TrackTiming
            }

            Dim generated = generator.Generate(promptIds, engineOptions)
            Dim generatedText = tokenizer.Decode(generated.GeneratedTokens)
            Dim fullText = tokenizer.Decode(generated.Context)

            Return New GptGenerationResult(
                fullText,
                generatedText,
                CType(promptIds.Clone(), Integer()),
                dropped,
                generated
            )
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
