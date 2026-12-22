Imports System.Collections.Generic
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT.Corpus
Imports Microsoft.VisualBasic.Data.NLP.GPT.Training
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer

Module TrainingAudit

    Public Sub Run(root As String)
        Call DebugAudit.Mark("training integration with LMTrainer")

        Dim model = TestSupport.NewModel(root)
        Dim corpus = GptCorpus.FromTokenIds(New Integer() {1, 2, 3, 4, 5, 6, 1, 2, 3, 4, 5, 6}, eosId:=10)
        Dim batchOptions As New GptBatchOptions With {.SequenceLength = 5, .BatchSize = 2}
        Dim batches = GptBatchBuilder.Build(corpus, batchOptions, model.Config, model.Tokenizer.PadId)

        Call DebugAudit.AreEqual(1, batches.Count, "微型过拟合语料产生一个训练批次")

        Dim training As New TrainingConfig With {
            .LearningRate = 0.01,
            .WarmupSteps = 5,
            .TotalSteps = 30,
            .UseCosineDecay = False,
            .MaxGradNorm = 1.0
        }

        Dim trainer = model.CreateTrainer(training)
        Dim allMasked = LMBatch.Create(
            New Integer()() {New Integer() {1, 2}},
            New Boolean()() {New Boolean() {False, False}}
        )
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() trainer.TrainStep(allMasked),
            "没有任何监督目标的批次在训练前被拒绝"
        )

        Dim before = trainer.Evaluate(corpus, batchOptions)

        Dim callbackCount As Integer = 0
        Dim fitOptions As New GptFitOptions With {
            .Epochs = 30,
            .Batch = New GptBatchOptions With {.SequenceLength = 5, .BatchSize = 2}
        }

        Dim summary = trainer.Fit(corpus, fitOptions, Sub(report As TrainingStepReport) callbackCount += 1)
        Dim after = trainer.Evaluate(corpus, batchOptions)

        Call DebugAudit.AreEqual(30, summary.Steps, "训练摘要记录实际执行步数")
        Call DebugAudit.AreEqual(30, summary.Epochs, "训练摘要记录轮数")
        Call DebugAudit.AreEqual(30, summary.History.Count, "摘要保留本次调用的全部逐步报告")
        Call DebugAudit.AreEqual(30, callbackCount, "每步回调被调用一次")
        Call DebugAudit.AreEqual(30, trainer.Step, "底层训练器全局步数推进")
        Call DebugAudit.AreEqual(30, trainer.History.Count, "底层训练器累计历史完整")
        Call DebugAudit.AreEqual(1, summary.FirstStep, "首步编号为 1")
        Call DebugAudit.AreEqual(30, summary.LastStep, "末步编号为 30")
        Call DebugAudit.AreEqual(0, summary.SkippedSteps, "正常训练没有被跳过的更新步")
        Call DebugAudit.Test(Double.IsFinite(summary.FirstLoss) AndAlso summary.FirstLoss > 0, "首步交叉熵为有限正数")
        Call DebugAudit.Test(summary.Improved, "训练后损失低于首步")
        Call DebugAudit.Test(summary.LastLoss < summary.FirstLoss * 0.85, "30 步后损失相对首步下降至少 15%")
        Call DebugAudit.Test(summary.BestLoss <= summary.LastLoss, "最低损失不高于末步损失")
        Call DebugAudit.Test(summary.LastPerplexity < summary.FirstPerplexity, "困惑度随损失下降")
        Call DebugAudit.Test(Double.IsFinite(before) AndAlso Double.IsFinite(after), "训练前后评估损失有限")
        Call DebugAudit.Test(after < before, "训练后独立评估损失下降")

        Call DebugAudit.Mark("loss.before", before)
        Call DebugAudit.Mark("loss.after", after)
        Call DebugAudit.Mark("loss.first_step", summary.FirstLoss)
        Call DebugAudit.Mark("loss.last_step", summary.LastLoss)
        Call DebugAudit.Mark("loss.best_step", summary.BestLoss)

        Dim zeroEpochs As New GptFitOptions With {.Epochs = 0}
        Call TestSupport.ExpectThrows(Of ArgumentException)(Sub() zeroEpochs.Validate(), "零训练轮数被拒绝")

        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() trainer.FitBatches(batches, epochs:=0),
            "FitBatches 拒绝零轮数"
        )

        Dim emptyBatches As New List(Of LMBatch)()
        Call TestSupport.ExpectThrows(Of ArgumentException)(
            Sub() trainer.FitBatches(emptyBatches, epochs:=1),
            "FitBatches 拒绝空批次集合"
        )
    End Sub

End Module
