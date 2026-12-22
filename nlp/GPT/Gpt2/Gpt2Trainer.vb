' Gpt2Trainer —— 原版 GPT-2 的训练循环，复用 ParameterSet 的 AdamW 与梯度裁剪。

Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualBasic.Data.NLP.GPT.Corpus
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports Microsoft.VisualBasic.Data.NLP.GPT.Training
Imports Microsoft.VisualBasic.DeepLearning.LLM
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Diagnostics = System.Diagnostics
Imports std = System.Math

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Gpt2

    ''' <summary>
    ''' 原版 GPT-2 训练器：前向 → 掩码交叉熵 → 反向 → 全局梯度裁剪 → AdamW。
    ''' </summary>
    ''' <remarks>
    ''' 学习率计划与 <c>TrainingConfig</c>、逐步报告与 <c>TrainingStepReport</c>、批次布局与
    ''' <c>LMBatch</c> 均复用现有 LLM 训练组件；参数更新由 <see cref="Gpt2Model.Parameters"/>
    ''' 中的 <see cref="ParameterSet"/> 完成。
    ''' </remarks>
    Public Class Gpt2Trainer

        Private ReadOnly _model As Gpt2Model
        Private ReadOnly _history As New List(Of TrainingStepReport)()
        Private _step As Integer
        Private _skipped As Integer

        ''' <summary>为 GPT-2 模型创建训练器。</summary>
        Public Sub New(model As Gpt2Model, Optional config As TrainingConfig = Nothing)
            If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))

            _model = model
            Me.Config = If(config, New TrainingConfig())
        End Sub

        ''' <summary>被训练模型。</summary>
        Public ReadOnly Property Model As Gpt2Model
            Get
                Return _model
            End Get
        End Property

        ''' <summary>训练超参。</summary>
        Public Property Config As TrainingConfig

        ''' <summary>已经执行的优化步数。</summary>
        Public ReadOnly Property [Step] As Integer
            Get
                Return _step
            End Get
        End Property

        ''' <summary>因梯度失控而跳过的更新步数。</summary>
        Public ReadOnly Property SkippedSteps As Integer
            Get
                Return _skipped
            End Get
        End Property

        ''' <summary>逐步训练报告。</summary>
        Public ReadOnly Property History As IList(Of TrainingStepReport)
            Get
                Return _history
            End Get
        End Property

        ''' <summary>warmup + cosine 学习率调度（与 <c>LMTrainer</c> 一致）。</summary>
        Public Function LearningRateAt(stepIndex As Integer) As Double
            Dim baseLr = Config.LearningRate

            If Config.WarmupSteps > 0 AndAlso stepIndex <= Config.WarmupSteps Then
                Return baseLr * stepIndex / Config.WarmupSteps
            End If

            If Not Config.UseCosineDecay Then Return baseLr

            Dim decaySteps = std.Max(1, Config.TotalSteps - Config.WarmupSteps)
            Dim progress = (stepIndex - Config.WarmupSteps) / CDbl(decaySteps)

            progress = std.Min(1.0, std.Max(0.0, progress))

            Dim minLr = Config.MinLearningRate
            Return minLr + 0.5 * (baseLr - minLr) * (1.0 + std.Cos(std.PI * progress))
        End Function

        ''' <summary>执行一个完整的训练步并返回报告。</summary>
        Public Function TrainStep(batch As LMBatch) As TrainingStepReport
            Call ValidateBatch(batch)

            Dim watch = Diagnostics.Stopwatch.StartNew()
            _step += 1

            Dim lr = LearningRateAt(_step)
            Dim vocab = _model.Config.VocabSize
            Dim ids = ToIdsMatrix(batch)

            _model.ZeroGradients()

            Dim logits = _model.Forward(ids, isTraining:=True)
            Dim logits2D = Tensor.Wrap(logits.Data, batch.BatchSize * batch.SeqLen, vocab)
            Dim dLogits2D As Tensor = Nothing
            Dim loss = LLMTensorOps.MaskedCrossEntropy(logits2D, batch.Targets, batch.LossMask, dLogits2D)
            Dim dLogits = Tensor.Wrap(dLogits2D.Data, batch.BatchSize, batch.SeqLen, vocab)

            _model.Backward(dLogits)

            Dim gradNorm = _model.Parameters.ClipGradients(Config.MaxGradNorm)
            Dim trusted = Not Double.IsNaN(gradNorm) AndAlso
                          Not Double.IsInfinity(gradNorm) AndAlso
                          gradNorm <= Config.MaxTrustedGradientNorm

            If trusted Then
                _model.Parameters.ApplyUpdate(lr, _step)
            Else
                _model.ZeroGradients()
                _skipped += 1
            End If

            watch.Stop()

            Dim report As New TrainingStepReport With {
                .[Step] = _step,
                .Loss = loss,
                .Perplexity = std.Exp(std.Min(loss, 50.0)),
                .LearningRate = lr,
                .GradientNorm = gradNorm,
                .ElapsedMilliseconds = watch.Elapsed.TotalMilliseconds,
                .MoEMaxLoadRatio = 0.0,
                .Skipped = Not trusted
            }

            _history.Add(report)

            Return report
        End Function

        ''' <summary>编码文档并在其上训练若干轮。</summary>
        Public Function Fit(documents As IEnumerable(Of String),
                            tokenizer As GptTokenizer,
                            Optional options As GptFitOptions = Nothing,
                            Optional addBos As Boolean = False,
                            Optional addEos As Boolean = True,
                            Optional onStep As Action(Of TrainingStepReport) = Nothing) As GptTrainingSummary

            If documents Is Nothing Then Throw New ArgumentNullException(NameOf(documents))
            If tokenizer Is Nothing Then Throw New ArgumentNullException(NameOf(tokenizer))

            Dim corpus = GptCorpus.FromDocuments(tokenizer, documents, addBos, addEos)

            Return Fit(corpus, options, onStep)
        End Function

        ''' <summary>在已编码的语料上训练若干轮。</summary>
        Public Function Fit(corpus As GptCorpus,
                            Optional options As GptFitOptions = Nothing,
                            Optional onStep As Action(Of TrainingStepReport) = Nothing) As GptTrainingSummary

            If corpus Is Nothing Then Throw New ArgumentNullException(NameOf(corpus))

            Dim opt = If(options, New GptFitOptions())
            Call opt.Validate()

            Dim batches = GptBatchBuilder.Build(
                corpus, opt.Batch, _model.Config.VocabSize, _model.Config.ContextLength)

            Return FitBatchesCore(batches, opt.Epochs, onStep)
        End Function

        ''' <summary>在调用方已经构造好的批次上训练若干轮。</summary>
        Public Function FitBatches(batches As IEnumerable(Of LMBatch),
                                   Optional epochs As Integer = 1,
                                   Optional onStep As Action(Of TrainingStepReport) = Nothing) As GptTrainingSummary

            If batches Is Nothing Then Throw New ArgumentNullException(NameOf(batches))
            If epochs <= 0 Then Throw New ArgumentException($"epochs 必须为正数，实际 {epochs}", NameOf(epochs))

            Dim materialized = batches.ToList()

            Return FitBatchesCore(materialized, epochs, onStep)
        End Function

        ''' <summary>在语料上计算按监督 token 加权的平均交叉熵，不更新参数。</summary>
        Public Function Evaluate(corpus As GptCorpus, Optional batchOptions As GptBatchOptions = Nothing) As Double
            If corpus Is Nothing Then Throw New ArgumentNullException(NameOf(corpus))

            Dim opt = If(batchOptions, New GptBatchOptions())
            Dim batches = GptBatchBuilder.Build(
                corpus, opt, _model.Config.VocabSize, _model.Config.ContextLength)

            Return Evaluate(batches)
        End Function

        ''' <summary>在批次集合上计算加权平均损失，不更新参数。</summary>
        Public Function Evaluate(batches As IEnumerable(Of LMBatch)) As Double
            If batches Is Nothing Then Throw New ArgumentNullException(NameOf(batches))

            Dim weightedLoss As Double = 0.0
            Dim supervisedTokens As Long = 0
            Dim any As Boolean = False

            For Each batch In batches
                Call ValidateBatch(batch)

                Dim count = batch.SupervisedTokens

                If count <= 0 Then Continue For

                Dim loss = Evaluate(batch)

                weightedLoss += loss * count
                supervisedTokens += count
                any = True
            Next

            If Not any OrElse supervisedTokens = 0 Then
                Throw New ArgumentException("评估批次中没有任何参与损失的 token", NameOf(batches))
            End If

            Return weightedLoss / supervisedTokens
        End Function

        ''' <summary>在单个批次上计算损失，不更新参数。</summary>
        Public Function Evaluate(batch As LMBatch) As Double
            Call ValidateBatch(batch)

            Dim vocab = _model.Config.VocabSize
            Dim ids = ToIdsMatrix(batch)

            _model.ZeroGradients()

            Dim logits = _model.Forward(ids, isTraining:=False)
            Dim logits2D = Tensor.Wrap(logits.Data, batch.BatchSize * batch.SeqLen, vocab)
            Dim dLogits As Tensor = Nothing
            Dim loss = LLMTensorOps.MaskedCrossEntropy(logits2D, batch.Targets, batch.LossMask, dLogits)

            _model.ZeroGradients()

            Return loss
        End Function

        Private Function FitBatchesCore(batches As IReadOnlyList(Of LMBatch),
                                        epochs As Integer,
                                        onStep As Action(Of TrainingStepReport)) As GptTrainingSummary

            If batches.Count = 0 Then Throw New ArgumentException("训练批次不能为空")
            If epochs <= 0 Then Throw New ArgumentException($"epochs 必须为正数，实际 {epochs}", NameOf(epochs))

            For Each batch In batches
                Call ValidateBatch(batch)
            Next

            Dim skippedBefore = _skipped
            Dim firstStep = _step + 1
            Dim reports As New List(Of TrainingStepReport)()

            For epoch As Integer = 1 To epochs
                For Each batch In batches
                    Dim report = TrainStep(batch)
                    reports.Add(report)
                    onStep?.Invoke(report)
                Next
            Next

            Return New GptTrainingSummary(reports, epochs, _skipped - skippedBefore, firstStep, _step)
        End Function

        Private Function ToIdsMatrix(batch As LMBatch) As Integer(,)
            Dim ids(batch.BatchSize - 1, batch.SeqLen - 1) As Integer

            For b As Integer = 0 To batch.BatchSize - 1
                For t As Integer = 0 To batch.SeqLen - 1
                    ids(b, t) = batch.TokenIds(b * batch.SeqLen + t)
                Next
            Next

            Return ids
        End Function

        Private Sub ValidateBatch(batch As LMBatch)
            If batch Is Nothing Then Throw New ArgumentNullException(NameOf(batch))
            If batch.BatchSize <= 0 Then Throw New ArgumentException("LMBatch.BatchSize 必须为正数")
            If batch.SeqLen <= 0 Then Throw New ArgumentException("LMBatch.SeqLen 必须为正数")
            If batch.SeqLen > _model.Config.ContextLength Then
                Throw New ArgumentException(
                    $"批次序列长度 {batch.SeqLen} 超过模型上下文长度 {_model.Config.ContextLength}")
            End If

            Dim expected = batch.BatchSize * batch.SeqLen

            If batch.TokenIds Is Nothing OrElse batch.TokenIds.Length <> expected Then
                Throw New ArgumentException("LMBatch.TokenIds 长度与 BatchSize × SeqLen 不一致")
            End If
            If batch.Targets Is Nothing OrElse batch.Targets.Length <> expected Then
                Throw New ArgumentException("LMBatch.Targets 长度与 BatchSize × SeqLen 不一致")
            End If
            If batch.LossMask IsNot Nothing AndAlso batch.LossMask.Length <> expected Then
                Throw New ArgumentException("LMBatch.LossMask 长度与 BatchSize × SeqLen 不一致")
            End If
            If batch.SupervisedTokens <= 0 Then
                Throw New ArgumentException("LMBatch 没有任何参与损失的监督 token")
            End If

            Dim vocab = _model.Config.VocabSize

            For i As Integer = 0 To expected - 1
                If batch.TokenIds(i) < 0 OrElse batch.TokenIds(i) >= vocab Then
                    Throw New ArgumentException($"LMBatch.TokenIds({i}) = {batch.TokenIds(i)} 超出词表范围")
                End If

                Dim supervised = batch.LossMask Is Nothing OrElse batch.LossMask(i)

                If supervised AndAlso (batch.Targets(i) < 0 OrElse batch.Targets(i) >= vocab) Then
                    Throw New ArgumentException($"LMBatch.Targets({i}) = {batch.Targets(i)} 超出词表范围")
                End If
            Next
        End Sub

    End Class

End Namespace
