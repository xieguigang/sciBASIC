Imports System.IO
Imports SysIO = System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization

Module TokenizerAudit

    Public Sub Run(root As String)
        Call DebugAudit.Mark("tokenizer metadata and ITextCodec bridge")

        Dim tokenizerDir = TestSupport.CreateTokenizerDirectory(root, withAddedSpecial:=True)
        Dim tokenizer = GptTokenizer.FromPretrained(tokenizerDir)
        Dim underlying = tokenizer.Underlying

        Call DebugAudit.AreEqual(8, underlying.VocabSize, "基础词表仍报告不含追加词的大小")
        Call DebugAudit.AreEqual(11, underlying.TotalVocabSize, "TotalVocabSize 覆盖 added tokens 的最大编号")
        Call DebugAudit.AreEqual(11, tokenizer.TotalVocabSize, "GptTokenizer 使用完整词表容量")
        Call DebugAudit.AreEqual(9, tokenizer.BosId, "BOS 编号正确")
        Call DebugAudit.AreEqual(10, tokenizer.EosId, "EOS 编号正确")
        Call DebugAudit.AreEqual(8, tokenizer.PadId, "PAD 编号正确")
        Call DebugAudit.Test(underlying.IsSpecialToken(10), "HuggingFaceTokenizer.IsSpecialToken 识别追加特殊词")
        Call DebugAudit.Test(Not underlying.IsSpecialToken(1), "普通子词不被标记为特殊 token")
        Call TestSupport.AssertSequenceEqual(New Integer() {0, 8, 9, 10}, tokenizer.SpecialIds, "特殊 token 集合包含 UNK 与追加特殊词")

        Call TestSupport.AssertSequenceEqual(New Integer() {1, 2}, tokenizer.Encode("hello world"), "Encode 不自动追加 BOS/EOS")
        Call TestSupport.AssertSequenceEqual(New Integer() {9, 1, 2, 10}, tokenizer.EncodeWithSpecialTokens("hello world"), "显式编码可应用分词器特殊 token 规则")
        Call DebugAudit.AreEqual("hello world", tokenizer.Decode(New Integer() {9, 1, 2, 10}), "解码默认跳过特殊 token")
        Call DebugAudit.AreEqual(10, tokenizer.TokenIdOf("[EOS]"), "TokenIdOf 查询追加词")
        Call DebugAudit.AreEqual(-1, tokenizer.TokenIdOf("[MISSING]"), "缺失标记返回 -1")

        Call DebugAudit.AreEqual(11, tokenizer.Vocabulary.Size, "约束解码词表大小包含追加词")
        Call DebugAudit.AreEqual("hello", tokenizer.Vocabulary.TextOf(1), "词表文本视图保留基础 token")
        Call DebugAudit.AreEqual("[EOS]", tokenizer.Vocabulary.TextOf(10), "词表文本视图包含追加 token")
        Call DebugAudit.Test(tokenizer.Vocabulary.IsSpecial(10), "词表将追加特殊词标记为 special")
        Call DebugAudit.Test(Not tokenizer.Vocabulary.IsSpecial(1), "词表不将普通 token 标记为 special")

        Call DebugAudit.Test(tokenizer.CanExportTokenizer, "文件型分词器可随检查点导出")
        Dim exportDir = SysIO.Path.Combine(root, "exported-tokenizer")
        tokenizer.CopyTokenizerFiles(exportDir)
        Call DebugAudit.Test(SysIO.File.Exists(SysIO.Path.Combine(exportDir, "tokenizer.json")), "导出 tokenizer.json")
        Call DebugAudit.Test(SysIO.File.Exists(SysIO.Path.Combine(exportDir, "tokenizer_config.json")), "导出 tokenizer_config.json")

        Dim reloaded = GptTokenizer.FromPretrained(exportDir)
        Call DebugAudit.AreEqual(tokenizer.TotalVocabSize, reloaded.TotalVocabSize, "重新加载导出分词器后词表容量一致")
        Call TestSupport.AssertSequenceEqual(tokenizer.Encode("hello world"), reloaded.Encode("hello world"), "重新加载导出分词器后编码一致")

        Dim memoryTokenizer = TestSupport.NewMemoryTokenizer(withAddedSpecial:=True)
        Call DebugAudit.Test(Not memoryTokenizer.CanExportTokenizer, "内存构造分词器不声称可导出")
        Call TestSupport.ExpectThrows(Of InvalidOperationException)(
            Sub() memoryTokenizer.CopyTokenizerFiles(SysIO.Path.Combine(root, "should-not-exist")),
            "内存分词器导出时给出明确错误"
        )
        Call DebugAudit.AreEqual(11, memoryTokenizer.TotalVocabSize, "内存构造分词器同样暴露完整词表容量")
        Call DebugAudit.AreEqual(9, memoryTokenizer.BosId, "内存构造分词器仍解析特殊 token 编号")

        Call TestSupport.ExpectThrows(Of FileNotFoundException)(
            Sub() GptTokenizer.FromFile(SysIO.Path.Combine(root, "missing-tokenizer.json")),
            "缺失的分词器文件被拒绝"
        )
    End Sub

End Module
