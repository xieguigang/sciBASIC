Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT.Corpus
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer

Module BatchAudit

    Public Sub Run(root As String)
        Call DebugAudit.Mark("corpus tokenization and fixed-length batches")

        Dim tokenizer = TestSupport.NewTokenizer(root, withAddedSpecial:=True)
        Dim config = TestSupport.NewConfig(11)

        Dim corpus = GptCorpus.FromDocuments(tokenizer, New String() {"hello world", "foo"}, addBos:=False, addEos:=True)
        Call TestSupport.AssertSequenceEqual(New Integer() {1, 2, 10, 3, 10}, corpus.TokenIds, "文档编码后以 EOS 分隔")
        Call DebugAudit.AreEqual(2, corpus.DocumentCount, "语料记录文档数量")
        Call DebugAudit.AreEqual(10, corpus.EosId, "语料记录 EOS 编号")

        Dim corpusWithBos = GptCorpus.FromDocuments(tokenizer, New String() {"hello world", "foo"}, addBos:=True, addEos:=True)
        Call TestSupport.AssertSequenceEqual(New Integer() {9, 1, 2, 10, 9, 3, 10}, corpusWithBos.TokenIds, "addBos 在每个文档前追加 BOS")

        Dim paddedCorpus = GptCorpus.FromTokenIds(New Integer() {1, 2, 3, 4, 5, 6, 7}, documentCount:=1, eosId:=10)
        Dim options As New GptBatchOptions With {.SequenceLength = 3, .BatchSize = 2}

        Dim batches = GptBatchBuilder.Build(paddedCorpus, options, config, fallbackPadTokenId:=8)
        Call DebugAudit.AreEqual(1, batches.Count, "7 个 token 按窗口 4 切成一个批次")
        Call DebugAudit.AreEqual(2, batches(0).BatchSize, "批次包含两行")
        Call DebugAudit.AreEqual(3, batches(0).SeqLen, "LMBatch 的 SeqLen 为窗口长度减一")
        Call TestSupport.AssertSequenceEqual(New Integer() {1, 2, 3, 5, 6, 7}, batches(0).TokenIds, "输入侧展平 token 正确")
        Call TestSupport.AssertSequenceEqual(New Integer() {2, 3, 4, 6, 7, 8}, batches(0).Targets, "目标右移一位，短窗口用 fallback PAD 补齐")
        Call TestSupport.AssertSequenceEqual(New Boolean() {True, True, True, True, True, False}, batches(0).LossMask, "填充目标被排除出损失")
        Call DebugAudit.AreEqual(5, batches(0).SupervisedTokens, "短窗口只监督真实目标 token")

        Dim eosPadded = GptBatchBuilder.Build(paddedCorpus, options, config, fallbackPadTokenId:=-1)
        Call DebugAudit.AreEqual(10, eosPadded(0).Targets(5), "没有显式 PAD 时回退到语料 EOS 作为填充")

        Dim oneTailCorpus = GptCorpus.FromTokenIds(New Integer() {1, 2, 3, 4, 5}, eosId:=10)
        Dim oneTailOptions As New GptBatchOptions With {.SequenceLength = 3, .BatchSize = 4}
        Dim oneTailBatches = GptBatchBuilder.Build(oneTailCorpus, oneTailOptions, config, fallbackPadTokenId:=8)

        Call DebugAudit.AreEqual(1, oneTailBatches.Count, "末尾只剩一个 token 的窗口被丢弃")
        Call DebugAudit.AreEqual(1, oneTailBatches(0).BatchSize, "丢弃尾窗后只保留可监督窗口")
        Call TestSupport.AssertSequenceEqual(New Integer() {1, 2, 3}, oneTailBatches(0).TokenIds, "可监督窗口的输入 token 正确")
        Call TestSupport.AssertSequenceEqual(New Integer() {2, 3, 4}, oneTailBatches(0).Targets, "可监督窗口的目标 token 正确")
        Call DebugAudit.AreEqual(3, oneTailBatches(0).SupervisedTokens, "每个保留样本至少有一个监督目标")

        Dim badSeqLength As New GptBatchOptions With {.SequenceLength = 17, .BatchSize = 1}
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() GptBatchBuilder.Build(paddedCorpus, badSeqLength, config),
            "训练窗口超过上下文长度被拒绝"
        )

        Dim outOfVocab = GptCorpus.FromTokenIds(New Integer() {1, 99}, eosId:=10)
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() GptBatchBuilder.Build(outOfVocab, New GptBatchOptions With {.SequenceLength = 1, .BatchSize = 1}, config),
            "语料中的越界 token 被拒绝"
        )

        Dim tooShort = GptCorpus.FromTokenIds(New Integer() {1}, eosId:=10)
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() GptBatchBuilder.Build(tooShort, New GptBatchOptions With {.SequenceLength = 1, .BatchSize = 1}, config),
            "不足两个 token 的语料不能构造训练目标"
        )

        Dim badPad As New GptBatchOptions With {.SequenceLength = 3, .BatchSize = 1, .PadTokenId = 11}
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() GptBatchBuilder.Build(paddedCorpus, badPad, config),
            "越界的 PAD token 被拒绝"
        )

        Dim zeroBatch As New GptBatchOptions With {.SequenceLength = 3, .BatchSize = 0}
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() zeroBatch.Validate(), "零批次大小被拒绝")

        Dim shuffleTokens = New Integer() {
            1, 2, 3, 4, 2, 3, 4, 5, 3, 4, 5, 6, 4, 5, 6, 7,
            5, 6, 7, 8, 6, 7, 8, 9, 7, 8, 9, 10, 8, 9, 10, 1
        }
        Dim shuffleCorpus = GptCorpus.FromTokenIds(shuffleTokens, eosId:=10)

        Dim seed7a As New GptBatchOptions With {.SequenceLength = 3, .BatchSize = 2, .Shuffle = True, .Seed = 7}
        Dim seed7b As New GptBatchOptions With {.SequenceLength = 3, .BatchSize = 2, .Shuffle = True, .Seed = 7}
        Dim seed8 As New GptBatchOptions With {.SequenceLength = 3, .BatchSize = 2, .Shuffle = True, .Seed = 8}

        Dim order7a = FlattenBatchInputs(GptBatchBuilder.Build(shuffleCorpus, seed7a, config, fallbackPadTokenId:=8))
        Dim order7b = FlattenBatchInputs(GptBatchBuilder.Build(shuffleCorpus, seed7b, config, fallbackPadTokenId:=8))
        Dim order8 = FlattenBatchInputs(GptBatchBuilder.Build(shuffleCorpus, seed8, config, fallbackPadTokenId:=8))

        Call TestSupport.AssertSequenceEqual(order7a, order7b, "相同随机种子的窗口顺序可复现")
        Call DebugAudit.Test(Not order7a.SequenceEqual(order8), "不同随机种子产生不同的窗口顺序")
    End Sub

    Private Function FlattenBatchInputs(batches As IReadOnlyList(Of LMBatch)) As Integer()
        Return batches.SelectMany(Function(b) b.TokenIds).ToArray()
    End Function

End Module
