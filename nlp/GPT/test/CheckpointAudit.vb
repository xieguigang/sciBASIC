Imports System.IO
Imports SysIO = System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT
Imports Microsoft.VisualBasic.Data.NLP.GPT.Generation
Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler

Module CheckpointAudit

    Public Sub Run(root As String)
        Call DebugAudit.Mark("checkpoint manifest, weights and tokenizer round-trip")

        Dim model = TestSupport.NewModel(root)
        Dim options As New GptGenerationOptions With {
            .MaxNewTokens = 5,
            .UseCache = True,
            .Sampling = SamplingConfig.GreedySampling(),
            .StopTokenIds = Array.Empty(Of Integer)()
        }
        Dim before = model.Generate("hello world", options)

        Dim saveDir = SysIO.Path.Combine(root, "checkpoint-export-" & Guid.NewGuid().ToString("N"))
        model.Save(saveDir, includeTokenizer:=True)

        Call DebugAudit.Test(SysIO.File.Exists(SysIO.Path.Combine(saveDir, "gpt-config.json")), "检查点写入清单 gpt-config.json")
        Call DebugAudit.Test(SysIO.File.Exists(SysIO.Path.Combine(saveDir, "model.llm")), "检查点写入权重 model.llm")
        Call DebugAudit.Test(SysIO.File.Exists(SysIO.Path.Combine(saveDir, "tokenizer", "tokenizer.json")), "检查点复制 tokenizer.json")
        Call DebugAudit.Test(SysIO.File.Exists(SysIO.Path.Combine(saveDir, "tokenizer", "tokenizer_config.json")), "检查点复制 tokenizer_config.json")

        Dim manifestText = SysIO.File.ReadAllText(SysIO.Path.Combine(saveDir, "gpt-config.json"))
        Call DebugAudit.Test(manifestText.Contains("scibasic.gpt.checkpoint"), "清单记录格式标识")
        Call DebugAudit.Test(manifestText.Contains("""Exported"": true") AndAlso manifestText.Contains("""FormatVersion"": 1"), "清单记录导出状态与版本")

        Dim loaded = GptModel.Load(saveDir)

        Call DebugAudit.AreEqual(model.Config.VocabSize, loaded.Config.VocabSize, "恢复 VocabSize")
        Call DebugAudit.AreEqual(model.Config.ContextLength, loaded.Config.ContextLength, "恢复 ContextLength")
        Call DebugAudit.AreEqual(model.Config.EmbeddingSize, loaded.Config.EmbeddingSize, "恢复 EmbeddingSize")
        Call DebugAudit.AreEqual(model.Config.NumLayers, loaded.Config.NumLayers, "恢复 NumLayers")
        Call DebugAudit.AreEqual(model.TotalParameters, loaded.TotalParameters, "恢复相同数量的模型参数")
        Call DebugAudit.AreEqual(model.Tokenizer.TotalVocabSize, loaded.Tokenizer.TotalVocabSize, "恢复分词器完整词表容量")
        Call DebugAudit.AreEqual(model.Tokenizer.EosId, loaded.Tokenizer.EosId, "恢复分词器 EOS 编号")
        Call TestSupport.AssertSequenceEqual(model.Tokenizer.SpecialIds, loaded.Tokenizer.SpecialIds, "恢复分词器特殊 token 集合")
        Call DebugAudit.Test(loaded.Tokenizer.CanExportTokenizer, "从检查点加载的分词器仍可再次导出")

        Dim after = loaded.Generate("hello world", options)
        Call TestSupport.AssertSequenceEqual(before.GeneratedTokens, after.GeneratedTokens, "检查点加载后贪心生成 token 一致")
        Call DebugAudit.AreEqual(before.GeneratedText, after.GeneratedText, "检查点加载后生成文本一致")

        loaded.Save(saveDir, includeTokenizer:=True)
        Dim reloadedInPlace = GptModel.Load(saveDir)
        Dim afterInPlace = reloadedInPlace.Generate("hello world", options)
        Call TestSupport.AssertSequenceEqual(before.GeneratedTokens, afterInPlace.GeneratedTokens, "从检查点加载后原地再次保存仍可恢复并一致生成")

        Dim externalDir = SysIO.Path.Combine(root, "checkpoint-external-" & Guid.NewGuid().ToString("N"))
        model.Save(externalDir, includeTokenizer:=False)

        Call DebugAudit.Test(Not SysIO.Directory.Exists(SysIO.Path.Combine(externalDir, "tokenizer")), "includeTokenizer=False 时不复制分词器")
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() GptModel.Load(externalDir),
            "检查点未导出分词器且未显式提供时加载失败"
        )

        Dim loadedExternal = GptModel.Load(externalDir, TestSupport.NewTokenizer(root, withAddedSpecial:=True))
        Dim afterExternal = loadedExternal.Generate("hello world", options)
        Call TestSupport.AssertSequenceEqual(before.GeneratedTokens, afterExternal.GeneratedTokens, "显式提供分词器时可恢复并一致生成")

        Dim wrongTokenizer = TestSupport.NewTokenizer(root, withAddedSpecial:=False)
        Call TestSupport.ExpectThrows(Of InvalidDataException)(
            Sub() GptModel.Load(externalDir, wrongTokenizer),
            "词表规模与特殊 token 不匹配的分词器被拒绝"
        )

        Dim memoryTokenizer = TestSupport.NewMemoryTokenizer(withAddedSpecial:=True)
        Dim memoryModel = GptModel.Create(TestSupport.NewConfig(memoryTokenizer.TotalVocabSize), memoryTokenizer)
        Dim memoryDir = SysIO.Path.Combine(root, "checkpoint-memory-" & Guid.NewGuid().ToString("N"))
        Call TestSupport.ExpectThrows(Of InvalidOperationException)(
            Sub() memoryModel.Save(memoryDir, includeTokenizer:=True),
            "内存构造的分词器不能静默导出为检查点文件"
        )

        Dim badDir = SysIO.Path.Combine(root, "not-a-checkpoint")
        Call SysIO.Directory.CreateDirectory(badDir)
        Call TestSupport.ExpectThrows(Of FileNotFoundException)(
            Sub() GptModel.Load(badDir),
            "缺少清单的目录被拒绝加载"
        )
    End Sub

End Module
