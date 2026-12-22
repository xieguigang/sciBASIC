Imports System.IO
Imports SysIO = System.IO
Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT.Corpus
Imports Microsoft.VisualBasic.Data.NLP.GPT.Gpt2
Imports Microsoft.VisualBasic.Data.NLP.GPT.Training
Imports Microsoft.VisualBasic.DeepLearning.LLM
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Module Gpt2ModelAudit

    Private Class GradientProbe
        Public Name As String
        Public Index As Integer
        Public Sub New(name As String, index As Integer)
            Me.Name = name
            Me.Index = index
        End Sub
    End Class

    Public Sub Run(root As String)
        Call AuditConfig()
        Dim model = AuditModelAndCausality()
        Call AuditGradients(model)
        Call AuditTraining(root)
        Call AuditDropoutTraining(root)
        Call AuditCheckpoint(root)
    End Sub

    Private Sub AuditConfig()
        Call DebugAudit.Mark("gpt2 config and presets")

        Dim config = TestSupport.NewGpt2Config(16)
        Call config.Validate()
        Call DebugAudit.AreEqual(8, config.HeadDim, "GPT-2 单头维度")
        Call DebugAudit.AreEqual(64, config.EffectiveFeedForwardSize, "显式 FFN 宽度")
        Call DebugAudit.AreEqual(12, Gpt2Config.Small().NumLayers, "Small 层数")
        Call DebugAudit.AreEqual(16, Gpt2Config.Medium().NumHeads, "Medium 头数")
        Call DebugAudit.AreEqual(1280, Gpt2Config.Large().EmbeddingSize, "Large 宽度")
        Call DebugAudit.AreEqual(48, Gpt2Config.XL().NumLayers, "XL 层数")

        For Each preset In {Gpt2Config.Small(), Gpt2Config.Medium(), Gpt2Config.Large(), Gpt2Config.XL()}
            Call preset.Validate()
        Next
        Call DebugAudit.Test(True, "GPT-2 四种官方尺寸预设均通过校验")

        Dim roundtrip = Gpt2Config.FromHuggingFaceJson(config.ToHuggingFaceJson())
        Call DebugAudit.AreEqual(config.VocabSize, roundtrip.VocabSize, "HF JSON 往返 VocabSize")
        Call DebugAudit.AreEqual(config.ContextLength, roundtrip.ContextLength, "HF JSON 往返 ContextLength")
        Call DebugAudit.AreEqual(config.EmbeddingSize, roundtrip.EmbeddingSize, "HF JSON 往返 EmbeddingSize")
        Call DebugAudit.AreEqual(config.NumLayers, roundtrip.NumLayers, "HF JSON 往返 NumLayers")
        Call DebugAudit.AreEqual(config.NumHeads, roundtrip.NumHeads, "HF JSON 往返 NumHeads")
        Call DebugAudit.AreEqual(config.EffectiveFeedForwardSize, roundtrip.EffectiveFeedForwardSize, "HF JSON 往返 FFN 宽度")
        Call TestSupport.AssertNear(config.LayerNormEps, roundtrip.LayerNormEps, 0.0, "HF JSON 往返 LayerNormEps")

        Dim json = config.ToHuggingFaceJson()

        Call TestSupport.ExpectThrows(Of NotSupportedException)(
            Sub() Gpt2Config.FromHuggingFaceJson(json.Replace("""gelu_new""", """relu""")),
            "非 tanh-GELU 激活函数被拒绝"
        )
        Call TestSupport.ExpectThrows(Of NotSupportedException)(
            Sub() Gpt2Config.FromHuggingFaceJson(json.Replace("""tie_word_embeddings"": true", """tie_word_embeddings"": false")),
            "untied embedding 配置被拒绝"
        )
        Call TestSupport.ExpectThrows(Of NotSupportedException)(
            Sub() Gpt2Config.FromHuggingFaceJson(json.Replace("""model_type"": ""gpt2""", """model_type"": ""bert""")),
            "非 gpt2 model_type 被拒绝"
        )

        Dim badHeads = TestSupport.NewGpt2Config(16)
        badHeads.NumHeads = 3
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() badHeads.Validate(), "EmbeddingSize 不能被头数整除时被拒绝")

        Dim badDropout = TestSupport.NewGpt2Config(16)
        badDropout.ResidDropout = 1.0
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() badDropout.Validate(), "dropout = 1 被拒绝")

        Dim badEps = TestSupport.NewGpt2Config(16)
        badEps.LayerNormEps = 0.0
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() badEps.Validate(), "零 LayerNormEps 被拒绝")
    End Sub

    Private Function AuditModelAndCausality() As Gpt2Model
        Call DebugAudit.Mark("gpt2 parameter count, shape and causality")

        Dim config = TestSupport.NewGpt2Config(16)
        Dim model As New Gpt2Model(config, weightDecay:=0.01, seed:=1234)

        Call DebugAudit.AreEqual(ExpectedParameters(config), model.TotalParameters, "GPT-2 参数总数与解析公式一致")
        Call DebugAudit.AreEqual(2 + config.NumLayers * 12 + 2, model.ParameterCount, "GPT-2 参数张量条目数正确")
        Call DebugAudit.Test(model.Parameters.Find("transformer.wte.weight") IsNot Nothing, "登记 wte 参数")
        Call DebugAudit.Test(model.Parameters.Find("transformer.h.1.mlp.c_proj.bias") IsNot Nothing, "登记逐层 MLP 偏置")
        Call DebugAudit.Test(model.Parameters.Find("transformer.ln_f.weight") IsNot Nothing, "登记最终 LayerNorm 参数")

        Dim idsA(1, 3) As Integer
        idsA(0, 0) = 1 : idsA(0, 1) = 2 : idsA(0, 2) = 3 : idsA(0, 3) = 4
        idsA(1, 0) = 5 : idsA(1, 1) = 6 : idsA(1, 2) = 7 : idsA(1, 3) = 8

        Dim idsB(1, 3) As Integer
        idsB(0, 0) = 1 : idsB(0, 1) = 2 : idsB(0, 2) = 3 : idsB(0, 3) = 4
        idsB(1, 0) = 5 : idsB(1, 1) = 6 : idsB(1, 2) = 7 : idsB(1, 3) = 9

        Dim logitsA = model.Forward(idsA, isTraining:=False)
        Dim logitsB = model.Forward(idsB, isTraining:=False)

        Call TestSupport.AssertSequenceEqual(New Integer() {2, 4, 16}, logitsA.Shape, "logits 形状为 [batch, time, vocab]")

        Dim vocab = config.VocabSize
        Dim prefixMaxDiff As Double = 0.0
        Dim changedMaxDiff As Double = 0.0
        Dim dataA = logitsA.Data
        Dim dataB = logitsB.Data

        For b As Integer = 0 To 1
            For t As Integer = 0 To 3
                Dim offset = (b * 4 + t) * vocab

                For v As Integer = 0 To vocab - 1
                    Dim diff = std.Abs(dataA(offset + v) - dataB(offset + v))

                    If b = 1 AndAlso t = 3 Then
                        changedMaxDiff = std.Max(changedMaxDiff, diff)
                    Else
                        prefixMaxDiff = std.Max(prefixMaxDiff, diff)
                    End If
                Next
            Next
        Next

        Call DebugAudit.Mark("gpt2.causal.prefix_max_diff", prefixMaxDiff)
        Call DebugAudit.Mark("gpt2.causal.changed_max_diff", changedMaxDiff)
        Call DebugAudit.Test(prefixMaxDiff <= 1.0E-12, "修改末尾 token 不影响任何前缀位置的 logits（因果掩码生效）")
        Call DebugAudit.Test(changedMaxDiff > 1.0E-9, "修改末尾 token 会改变该位置的 logits")

        Dim badToken(0, 1) As Integer
        badToken(0, 0) = 1
        badToken(0, 1) = 16
        Call TestSupport.ExpectThrows(Of ArgumentOutOfRangeException)(
            Sub() model.Forward(badToken, isTraining:=False),
            "越界 token id 被拒绝"
        )

        Dim tooLong(0, 16) As Integer
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() model.Forward(tooLong, isTraining:=False),
            "超过上下文长度的序列被拒绝"
        )

        Dim noCacheModel As New Gpt2Model(config, weightDecay:=0.01, seed:=9)
        Call noCacheModel.Forward(idsA, isTraining:=False)
        Call TestSupport.ExpectThrows(Of InvalidOperationException)(
            Sub() noCacheModel.Backward(New Tensor(2, 4, 16)),
            "非训练前向后调用 Backward 被拒绝"
        )

        Return model
    End Function

    Private Sub AuditGradients(model As Gpt2Model)
        Call DebugAudit.Mark("gpt2 finite-difference gradient check")

        Dim ids(1, 3) As Integer
        ids(0, 0) = 1 : ids(0, 1) = 2 : ids(0, 2) = 3 : ids(0, 3) = 4
        ids(1, 0) = 2 : ids(1, 1) = 5 : ids(1, 2) = 7 : ids(1, 3) = 1

        Dim targets As Integer() = {2, 3, 4, 6, 5, 7, 1, 8}
        Dim mask As Boolean() = {True, True, True, False, True, True, True, True}

        model.ZeroGradients()

        Dim logits = model.Forward(ids, isTraining:=True)
        Dim flat = Tensor.Wrap(logits.Data, 8, model.Config.VocabSize)
        Dim dLogits2D As Tensor = Nothing
        Dim loss = LLMTensorOps.MaskedCrossEntropy(flat, targets, mask, dLogits2D)
        Call model.Backward(Tensor.Wrap(dLogits2D.Data, 2, 4, model.Config.VocabSize))

        Call DebugAudit.Test(Double.IsFinite(loss) AndAlso loss > 0, "梯度检查前向损失有限且为正")

        Dim probes As New List(Of GradientProbe) From {
            New GradientProbe("transformer.wte.weight", 15 * 16 + 5),
            New GradientProbe("transformer.wte.weight", 2 * 16 + 5),
            New GradientProbe("transformer.wpe.weight", 1 * 16 + 7),
            New GradientProbe("transformer.h.0.ln_1.weight", 3),
            New GradientProbe("transformer.h.0.ln_1.bias", 2),
            New GradientProbe("transformer.h.0.attn.c_attn.weight", 4 * 48 + 20),
            New GradientProbe("transformer.h.0.attn.c_attn.bias", 20),
            New GradientProbe("transformer.h.0.attn.c_proj.weight", 2 * 16 + 3),
            New GradientProbe("transformer.h.1.ln_2.weight", 11),
            New GradientProbe("transformer.h.1.mlp.c_fc.weight", 5 * 64 + 10),
            New GradientProbe("transformer.h.1.mlp.c_proj.bias", 9),
            New GradientProbe("transformer.ln_f.weight", 6),
            New GradientProbe("transformer.ln_f.bias", 1)
        }

        Dim maxRelative As Double = 0.0

        For Each probe In probes
            Dim entry = model.Parameters.Find(probe.Name)

            If entry Is Nothing Then
                Call DebugAudit.Test(False, $"梯度探针参数不存在：{probe.Name}")
                Continue For
            End If

            Dim analytic = entry.Gradient.Data(probe.Index)
            Dim original = entry.Value.Data(probe.Index)
            Const eps As Double = 0.00001

            entry.Value.Data(probe.Index) = original + eps
            Call entry.Value.MarkHostModified()
            Dim plus = LossOnly(model, ids, targets, mask)

            entry.Value.Data(probe.Index) = original - eps
            Call entry.Value.MarkHostModified()
            Dim minus = LossOnly(model, ids, targets, mask)

            entry.Value.Data(probe.Index) = original
            Call entry.Value.MarkHostModified()

            Dim numeric = (plus - minus) / (2.0 * eps)
            Dim diff = std.Abs(analytic - numeric)
            Dim tol = 0.0001 * std.Max(1.0, std.Abs(numeric))
            Dim rel = diff / std.Max(1.0E-12, std.Abs(numeric))
            maxRelative = std.Max(maxRelative, rel)

            Call DebugAudit.Test(
                diff <= tol,
                $"{probe.Name}[{probe.Index}] 梯度一致：analytic={analytic:G6}, numeric={numeric:G6}, diff={diff:G3}"
            )
        Next

        Call DebugAudit.Mark("gpt2.grad.max_relative_error", maxRelative)
    End Sub

    Private Function LossOnly(model As Gpt2Model, ids As Integer(,), targets As Integer(), mask As Boolean()) As Double
        Dim logits = model.Forward(ids, isTraining:=False)
        Dim flat = Tensor.Wrap(logits.Data, ids.GetLength(0) * ids.GetLength(1), model.Config.VocabSize)
        Dim dLogits As Tensor = Nothing

        Return LLMTensorOps.MaskedCrossEntropyHost(flat, targets, mask, dLogits)
    End Function

    Private Sub AuditTraining(root As String)
        Call DebugAudit.Mark("gpt2 training integration and overfit")

        Dim config = TestSupport.NewGpt2Config(16)
        Dim model As New Gpt2Model(config, weightDecay:=0.01, seed:=11)
        Dim corpus = GptCorpus.FromTokenIds(New Integer() {1, 2, 3, 4, 5, 6, 1, 2, 3, 4, 5, 6}, eosId:=10)
        Dim batchOptions As New GptBatchOptions With {.SequenceLength = 5, .BatchSize = 2}

        Dim training As New TrainingConfig With {
            .LearningRate = 0.01,
            .WarmupSteps = 5,
            .TotalSteps = 30,
            .UseCosineDecay = False,
            .MaxGradNorm = 1.0
        }

        Dim trainer As New Gpt2Trainer(model, training)
        Dim before = trainer.Evaluate(corpus, batchOptions)

        Dim callbackCount As Integer = 0
        Dim fitOptions As New GptFitOptions With {
            .Epochs = 30,
            .Batch = New GptBatchOptions With {.SequenceLength = 5, .BatchSize = 2}
        }

        Dim summary = trainer.Fit(corpus, fitOptions, Sub(report As TrainingStepReport) callbackCount += 1)
        Dim after = trainer.Evaluate(corpus, batchOptions)

        Call DebugAudit.AreEqual(30, summary.Steps, "GPT-2 训练摘要记录 30 步")
        Call DebugAudit.AreEqual(30, summary.History.Count, "GPT-2 摘要保留逐步报告")
        Call DebugAudit.AreEqual(30, callbackCount, "GPT-2 每步回调被调用一次")
        Call DebugAudit.AreEqual(30, trainer.Step, "GPT-2 训练器步数推进")
        Call DebugAudit.AreEqual(30, trainer.History.Count, "GPT-2 训练历史完整")
        Call DebugAudit.AreEqual(0, summary.SkippedSteps, "GPT-2 训练没有被跳过的更新步")
        Call DebugAudit.Test(summary.Improved, "GPT-2 训练后损失低于首步")
        Call DebugAudit.Test(summary.LastLoss < summary.FirstLoss * 0.85, "GPT-2 30 步后损失相对首步下降至少 15%")
        Call DebugAudit.Test(after < before, "GPT-2 独立评估损失下降")

        Call DebugAudit.Mark("gpt2.loss.before", before)
        Call DebugAudit.Mark("gpt2.loss.after", after)
        Call DebugAudit.Mark("gpt2.loss.first_step", summary.FirstLoss)
        Call DebugAudit.Mark("gpt2.loss.last_step", summary.LastLoss)

        Dim allMasked = LMBatch.Create(
            New Integer()() {New Integer() {1, 2}},
            New Boolean()() {New Boolean() {False, False}}
        )
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() trainer.TrainStep(allMasked),
            "GPT-2 训练器拒绝没有监督目标的批次"
        )
    End Sub

    Private Sub AuditDropoutTraining(root As String)
        Call DebugAudit.Mark("gpt2 dropout training smoke")

        Dim config = TestSupport.NewGpt2Config(16)
        config.EmbedDropout = 0.1
        config.ResidDropout = 0.1
        config.AttentionDropout = 0.1

        Dim model As New Gpt2Model(config, weightDecay:=0.01, seed:=77)
        Dim tokenizer = TestSupport.NewTokenizer(root, withAddedSpecial:=True)
        Dim docs = New String() {"hello world foo bar", "hello world foo bar", "hello world foo bar"}
        Dim training As New TrainingConfig With {
            .LearningRate = 0.005,
            .WarmupSteps = 1,
            .TotalSteps = 5,
            .UseCosineDecay = False,
            .MaxGradNorm = 1.0
        }
        Dim batchOptions As New GptBatchOptions With {.SequenceLength = 7, .BatchSize = 2}
        Dim fitOptions As New GptFitOptions With {.Epochs = 5, .Batch = batchOptions}
        Dim trainer As New Gpt2Trainer(model, training)

        Dim summary = trainer.Fit(docs, tokenizer, fitOptions)

        Call DebugAudit.AreEqual(5, summary.Steps, "启用 dropout 的训练完整执行 5 步")
        Call DebugAudit.AreEqual(0, summary.SkippedSteps, "启用 dropout 的训练没有异常更新步")
        Call DebugAudit.Test(Double.IsFinite(summary.LastLoss), "启用 dropout 的训练损失有限")

        For Each report In summary.History
            Call DebugAudit.Test(
                Double.IsFinite(report.Loss) AndAlso Double.IsFinite(report.GradientNorm),
                $"第 {report.Step} 步损失与梯度范数有限"
            )
        Next

        Dim corpus = GptCorpus.FromDocuments(tokenizer, docs)
        Dim eval1 = trainer.Evaluate(corpus, batchOptions)
        Dim eval2 = trainer.Evaluate(corpus, batchOptions)

        Call DebugAudit.Test(Double.IsFinite(eval1), "启用 dropout 训练的模型可评估")
        Call TestSupport.AssertNear(eval1, eval2, 0.0, "评估阶段关闭 dropout，两次评估损失完全一致")
    End Sub

    Private Sub AuditCheckpoint(root As String)
        Call DebugAudit.Mark("gpt2 binary checkpoint round-trip")

        Dim config = TestSupport.NewGpt2Config(16)
        Dim model As New Gpt2Model(config, weightDecay:=0.01, seed:=21)
        Dim ids(0, 3) As Integer
        ids(0, 0) = 1 : ids(0, 1) = 2 : ids(0, 2) = 3 : ids(0, 3) = 4

        Dim before = model.Forward(ids, isTraining:=False).Data.ToArray()
        Dim path = SysIO.Path.Combine(root, "gpt2-" & Guid.NewGuid().ToString("N") & ".gpt2")
        Call model.Save(path)

        Call DebugAudit.Test(SysIO.File.Exists(path), "GPT-2 权重文件写入成功")

        Dim loaded = Gpt2Model.Load(path, seed:=99)
        Dim after = loaded.Forward(ids, isTraining:=False).Data.ToArray()
        Dim maxDiff = MaxAbsDiff(before, after)

        Call DebugAudit.AreEqual(config.NumLayers, loaded.Config.NumLayers, "恢复 GPT-2 层数")
        Call DebugAudit.AreEqual(config.EmbeddingSize, loaded.Config.EmbeddingSize, "恢复 GPT-2 宽度")
        Call DebugAudit.AreEqual(config.ContextLength, loaded.Config.ContextLength, "恢复 GPT-2 上下文长度")
        Call DebugAudit.AreEqual(model.TotalParameters, loaded.TotalParameters, "恢复相同参数数量")
        Call DebugAudit.Test(maxDiff <= 1.0E-12, $"GPT-2 检查点恢复后 logits 完全一致（max diff={maxDiff:G3}）")

        Dim badPath = SysIO.Path.Combine(root, "bad-" & Guid.NewGuid().ToString("N") & ".gpt2")
        Call SysIO.File.WriteAllText(badPath, "not a gpt2 model")
        Call TestSupport.ExpectThrows(Of InvalidDataException)(
            Sub() Gpt2Model.Load(badPath),
            "损坏的 GPT-2 文件被拒绝"
        )
    End Sub

    Private Function ExpectedParameters(config As Gpt2Config) As Long
        Dim c = config.EmbeddingSize
        Dim f = config.EffectiveFeedForwardSize
        Dim total As Long = CLng(config.VocabSize) * c + CLng(config.ContextLength) * c

        For layer As Integer = 0 To config.NumLayers - 1
            total += 2L * c
            total += CLng(c) * (3 * c) + 3L * c
            total += CLng(c) * c + c
            total += 2L * c
            total += CLng(c) * f + f
            total += CLng(f) * c + c
        Next

        total += 2L * c
        Return total
    End Function

    Private Function MaxAbsDiff(a As Double(), b As Double()) As Double
        Dim result As Double = 0.0

        For i As Integer = 0 To a.Length - 1
            result = std.Max(result, std.Abs(a(i) - b(i)))
        Next

        Return result
    End Function

End Module
