Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT.Generation
Imports Microsoft.VisualBasic.Data.NLP.GPT.Gpt2
Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler

Module Gpt2GenerationAudit

    Public Sub Run(root As String)
        Call DebugAudit.Mark("gpt2 KV-cache generation and context budget")

        Dim tokenizer = TestSupport.NewTokenizer(root, withAddedSpecial:=True)
        Dim config = TestSupport.NewGpt2Config(16)
        Dim model As New Gpt2Model(config, weightDecay:=0.01, seed:=31)
        Dim generator As New Gpt2Generator(model, tokenizer)
        Dim greedy = SamplingConfig.GreedySampling()
        Dim noStop = Array.Empty(Of Integer)()

        Dim cached = generator.Generate("hello world", New GptGenerationOptions With {
            .MaxNewTokens = 6,
            .UseCache = True,
            .Sampling = greedy,
            .StopTokenIds = noStop
        })
        Dim uncached = generator.Generate("hello world", New GptGenerationOptions With {
            .MaxNewTokens = 6,
            .UseCache = False,
            .Sampling = greedy,
            .StopTokenIds = noStop
        })

        Call DebugAudit.AreEqual(6, cached.NewTokens, "KV Cache 路径生成满额 token")
        Call DebugAudit.AreEqual(6, uncached.NewTokens, "无缓存路径生成满额 token")
        Call TestSupport.AssertSequenceEqual(cached.GeneratedTokens, uncached.GeneratedTokens, "GPT-2 KV Cache 与无缓存贪心解码逐 token 一致")
        Call DebugAudit.AreEqual(cached.GeneratedText, uncached.GeneratedText, "GPT-2 两条计算路径生成文本一致")
        Call DebugAudit.Test(cached.UseCache AndAlso cached.CacheBytes > 0, "缓存路径报告 KV Cache 占用")
        Call DebugAudit.Test(Not uncached.UseCache AndAlso uncached.CacheBytes = 0, "无缓存路径不分配 KV Cache")
        Call DebugAudit.Test(Not cached.StoppedByStopToken, "无停止标记时不会提前停止")

        Dim longPrompt = String.Join(" ", Enumerable.Repeat("hello world", 8))
        Dim truncated = generator.Generate(longPrompt, New GptGenerationOptions With {
            .MaxNewTokens = 4,
            .UseCache = True,
            .Sampling = greedy,
            .StopTokenIds = noStop
        })

        Call DebugAudit.AreEqual(12, truncated.PromptTokens.Length, "GPT-2 prompt 截断到 ContextLength - MaxNewTokens")
        Call DebugAudit.AreEqual(4, truncated.DroppedPromptTokens, "GPT-2 记录左截断丢弃的 token 数")
        Call DebugAudit.AreEqual(4, truncated.NewTokens, "GPT-2 截断后仍生成满额 token")
        Call DebugAudit.AreEqual(16, truncated.ContextTokens, "GPT-2 prompt 与生成 token 恰好用满上下文但不越界")
        Call DebugAudit.AreEqual(1, truncated.PromptTokens(0), "GPT-2 左截断保留 prompt 尾部完整 token")

        Dim invalidBudget As New GptGenerationOptions With {
            .MaxNewTokens = config.ContextLength,
            .Sampling = greedy
        }
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() generator.Generate("hello world", invalidBudget),
            "GPT-2 MaxNewTokens 不小于上下文长度时被拒绝"
        )

        Dim zeroNew As New GptGenerationOptions With {.MaxNewTokens = 0}
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() zeroNew.Validate(), "GPT-2 零生成 token 数被拒绝")

        Dim stopOptions As New GptGenerationOptions With {
            .MaxNewTokens = 5,
            .UseCache = True,
            .Sampling = greedy
        }
        stopOptions.LogitsProcessor = Function(logits As Double(), stepIndex As Integer) As Double()
            For i As Integer = 0 To logits.Length - 1
                logits(i) = -1000.0
            Next
            logits(tokenizer.EosId) = 1000.0
            Return logits
        End Function

        Dim stopped = generator.Generate("hello world", stopOptions)

        Call DebugAudit.Test(stopped.StoppedByStopToken, "GPT-2 默认在分词器 EOS 停止")
        Call DebugAudit.AreEqual(1, stopped.NewTokens, "GPT-2 遇到 EOS 立即停止")
        Call DebugAudit.AreEqual(tokenizer.EosId, stopped.GeneratedTokens(0), "GPT-2 停止结果保留 EOS 编号")
        Call DebugAudit.AreEqual(String.Empty, stopped.GeneratedText, "GPT-2 解码续写时跳过特殊 token")

        Dim emptyPrompt = generator.Generate("", New GptGenerationOptions With {
            .MaxNewTokens = 2,
            .UseCache = True,
            .Sampling = greedy,
            .StopTokenIds = noStop
        })

        Call DebugAudit.AreEqual(1, emptyPrompt.PromptTokens.Length, "GPT-2 空 prompt 使用单个起始 token")
        Call DebugAudit.AreEqual(tokenizer.BosId, emptyPrompt.PromptTokens(0), "GPT-2 空 prompt 起始 token 为 BOS")
        Call DebugAudit.AreEqual(2, emptyPrompt.NewTokens, "GPT-2 空 prompt 仍可生成")

        Dim badStop As New GptGenerationOptions With {
            .MaxNewTokens = 2,
            .Sampling = greedy,
            .StopTokenIds = New Integer() {config.VocabSize}
        }
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() generator.Generate("hello world", badStop),
            "GPT-2 越界停止 token 被拒绝"
        )

        Dim oversizedTokenizer As New Gpt2Config With {
            .VocabSize = 8,
            .ContextLength = 16,
            .EmbeddingSize = 16,
            .NumLayers = 2,
            .NumHeads = 2,
            .FeedForwardSize = 64
        }
        Dim smallModel As New Gpt2Model(oversizedTokenizer, weightDecay:=0.01, seed:=1)
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub()
                Dim unused = New Gpt2Generator(smallModel, tokenizer)
            End Sub,
            "分词器词表大于模型词表时生成器构造被拒绝"
        )
    End Sub

End Module
