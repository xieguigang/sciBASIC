Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT.Generation
Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler

Module GenerationAudit

    Public Sub Run(root As String)
        Call DebugAudit.Mark("text generation, cache parity and context budget")

        Dim model = TestSupport.NewModel(root)
        Dim tokenizer = model.Tokenizer
        Dim greedy = SamplingConfig.GreedySampling()
        Dim noStop = Array.Empty(Of Integer)()

        Dim cached = model.Generate("hello world", New GptGenerationOptions With {
            .MaxNewTokens = 6,
            .UseCache = True,
            .Sampling = greedy,
            .StopTokenIds = noStop
        })
        Dim uncached = model.Generate("hello world", New GptGenerationOptions With {
            .MaxNewTokens = 6,
            .UseCache = False,
            .Sampling = greedy,
            .StopTokenIds = noStop
        })

        Call DebugAudit.AreEqual(6, cached.NewTokens, "禁用停止标记时生成满额 token（缓存路径）")
        Call DebugAudit.AreEqual(6, uncached.NewTokens, "禁用停止标记时生成满额 token（无缓存路径）")
        Call TestSupport.AssertSequenceEqual(cached.GeneratedTokens, uncached.GeneratedTokens, "贪心解码在 KV Cache 与无缓存路径下逐 token 一致")
        Call DebugAudit.AreEqual(cached.GeneratedText, uncached.GeneratedText, "两种计算路径解码文本一致")
        Call DebugAudit.Test(cached.StoppedByStopToken = False, "最大化生成长度时未触发停止标记")

        Dim longPrompt = String.Join(" ", Enumerable.Repeat("hello world", 8))
        Dim truncated = model.Generate(longPrompt, New GptGenerationOptions With {
            .MaxNewTokens = 4,
            .UseCache = True,
            .Sampling = greedy,
            .StopTokenIds = noStop
        })

        Call DebugAudit.AreEqual(12, truncated.PromptTokens.Length, "prompt 被截断到 ContextLength - MaxNewTokens")
        Call DebugAudit.AreEqual(4, truncated.DroppedPromptTokens, "记录从左侧丢弃的 prompt token 数")
        Call DebugAudit.AreEqual(4, truncated.NewTokens, "截断后仍生成满额新 token")
        Call DebugAudit.AreEqual(16, truncated.ContextTokens, "prompt 与生成 token 总数恰好达到上下文窗口但未越界")
        Call DebugAudit.AreEqual(1, truncated.PromptTokens(0), "左截断保留 prompt 的尾部完整 token 序列")

        Dim invalidBudget As New GptGenerationOptions With {
            .MaxNewTokens = model.Config.ContextLength,
            .Sampling = greedy
        }
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() model.Generate("hello world", invalidBudget),
            "MaxNewTokens 不小于上下文长度时被拒绝"
        )

        Dim zeroNew As New GptGenerationOptions With {.MaxNewTokens = 0}
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() zeroNew.Validate(), "零生成 token 数被拒绝")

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

        Dim stopped = model.Generate("hello world", stopOptions)

        Call DebugAudit.Test(stopped.StoppedByStopToken, "默认停止 token 使用分词器 EOS")
        Call DebugAudit.AreEqual(1, stopped.NewTokens, "遇到 EOS 立即停止")
        Call DebugAudit.AreEqual(tokenizer.EosId, stopped.GeneratedTokens(0), "停止结果保留触发停止的 EOS 编号")
        Call DebugAudit.AreEqual(String.Empty, stopped.GeneratedText, "解码生成续写时跳过特殊 token")

        Dim emptyPrompt = model.Generate("", New GptGenerationOptions With {
            .MaxNewTokens = 2,
            .Sampling = greedy,
            .StopTokenIds = noStop
        })

        Call DebugAudit.AreEqual(1, emptyPrompt.PromptTokens.Length, "空 prompt 使用 BOS 作为单 token 起始")
        Call DebugAudit.AreEqual(tokenizer.BosId, emptyPrompt.PromptTokens(0), "空 prompt 的起始 token 为 BOS")
        Call DebugAudit.AreEqual(2, emptyPrompt.NewTokens, "空 prompt 仍能生成新 token")

        Dim badStop As New GptGenerationOptions With {
            .MaxNewTokens = 2,
            .Sampling = greedy,
            .StopTokenIds = New Integer() {model.Config.VocabSize}
        }
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() model.Generate("hello world", badStop),
            "越界的停止 token 编号被拒绝"
        )
    End Sub

End Module
