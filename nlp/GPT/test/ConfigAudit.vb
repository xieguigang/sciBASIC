Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization

Module ConfigAudit

    Public Sub Run(root As String)
        Call DebugAudit.Mark("config validation and engine mapping")

        Dim config = TestSupport.NewConfig(11)
        Call config.Validate()

        Dim engine = config.ToEngineConfig()

        Call DebugAudit.AreEqual(11, engine.VocabSize, "映射词表大小")
        Call DebugAudit.AreEqual(16, engine.DModel, "映射 d_model")
        Call DebugAudit.AreEqual(1, engine.NumLayers, "映射层数")
        Call DebugAudit.AreEqual(2, engine.NumHeads, "映射 query 头数")
        Call DebugAudit.AreEqual(1, engine.NumKvHeads, "映射 GQA 的 KV 头数")
        Call DebugAudit.AreEqual(8, engine.HeadDim, "映射单头维度")
        Call DebugAudit.AreEqual(16, engine.MaxSeqLen, "映射上下文长度")
        Call DebugAudit.AreEqual(64, engine.DenseFfnHidden, "映射稠密 FFN 宽度")
        Call DebugAudit.Test(Not engine.UseMoE, "GPT 配置固定关闭 MoE")
        Call TestSupport.AssertNear(10000.0, engine.RopeTheta, 0.0, "映射 RoPE 基数")

        Dim tiny = GptConfig.Tiny(11)
        Call tiny.Validate()
        Call DebugAudit.Test(Not tiny.ToEngineConfig().UseMoE, "预设同样关闭 MoE")

        Dim oddHead = TestSupport.NewConfig(11)
        oddHead.EmbeddingSize = 18
        oddHead.HeadDim = 9
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() oddHead.Validate(), "RoPE 奇数单头维度被拒绝")

        Dim mismatch = TestSupport.NewConfig(11)
        mismatch.EmbeddingSize = 32
        mismatch.NumHeads = 4
        mismatch.HeadDim = 7
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() mismatch.Validate(), "HeadDim × NumHeads 不等于 d_model 时被拒绝")

        Dim badKv = TestSupport.NewConfig(11)
        badKv.EmbeddingSize = 32
        badKv.NumHeads = 4
        badKv.NumKvHeads = 3
        badKv.HeadDim = 8
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() badKv.Validate(), "NumKvHeads 不能整除 NumHeads 时被拒绝")

        Dim badFfn = TestSupport.NewConfig(11)
        badFfn.FeedForwardSize = -1
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() badFfn.Validate(), "负 FFN 宽度被拒绝")

        Dim badContext = TestSupport.NewConfig(11)
        badContext.ContextLength = 0
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() badContext.Validate(), "非正上下文长度被拒绝")

        Dim badRope = TestSupport.NewConfig(11)
        badRope.RopeTheta = Double.NaN
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() badRope.Validate(), "非有限 RoPE 基数被拒绝")

        Dim tokenizer = TestSupport.NewTokenizer(root, withAddedSpecial:=True)
        Dim tooSmall = TestSupport.NewConfig(10)
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() GptModel.Create(tooSmall, tokenizer),
            "模型词表小于分词器完整词表时被拒绝"
        )

        Call TestSupport.ExpectThrows(Of ArgumentOutOfRangeException)(
            Sub() GptModel.Create(TestSupport.NewConfig(11), tokenizer, weightDecay:=-0.1),
            "负权重衰减被拒绝"
        )

        Dim model = GptModel.Create(TestSupport.NewConfig(11), tokenizer)
        Call DebugAudit.Test(model.TotalParameters > 0, "创建的模型包含可训练参数")
        Call DebugAudit.AreEqual(11, model.Config.VocabSize, "模型持有原始 GPT 配置")
    End Sub

End Module
