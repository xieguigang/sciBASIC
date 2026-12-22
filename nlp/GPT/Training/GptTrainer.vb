' GptTrainer —— 把 GPT 语料/批次接到现有 LMTrainer 的训练循环封装。

Imports Microsoft.VisualBasic.Data.NLP.GPT.Corpus
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer
Imports System.Collections.Generic
Imports System.Linq

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Training

    ''' <summary>
    ''' GPT 训练器。学习率计划、梯度裁剪、AdamW 更新与异常步跳过全部复用
    ''' <see cref="LMTrainer"/>，本类只负责语料→批次→轮次循环的编排。
    ''' </summary>
    Public Class GptTrainer

        Private ReadOnly _model As GptModel
        Private ReadOnly _trainer As LMTrainer

        ''' <summary>为模型创建训练器。</summary>
        ''' <param name="model">被训练模型。</param>
        ''' <param name="training">训练超参；为空时使用 <see cref="LMTrainer"/> 默认值。</param>
        Public Sub New(model As GptModel, Optional training As TrainingConfig = Nothing)
            If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))

            _model = model
            _trainer = New LMTrainer(model.Engine, training)
        End Sub

        ''' <summary>被训练模型。</summary>
        Public ReadOnly Property Model As GptModel
            Get
                Return _model
            End Get
        End Property

        ''' <summary>底层训练器，供高级用法访问。</summary>
        Public ReadOnly Property UnderlyingTrainer As LMTrainer
            Get
                Return _trainer
            End Get
        End Property

        ''' <summary>底层训练器的累计历史。</summary>
        Public ReadOnly Property History As IList(Of TrainingStepReport)
            Get
                Return _trainer.History
            End Get
        End Property

        ''' <summary>底层训练器已执行的全局步数。</summary>
        Public ReadOnly Property [Step] As Integer
            Get
                Return _trainer.Step
            End Get
        End Property

        ''' <summary>底层训练器累计跳过的异常更新步数。</summary>
        Public ReadOnly Property SkippedSteps As Integer
            Get
                Return _trainer.SkippedSteps
            End Get
        End Property

        ''' <summary>
        ''' 编码文档并在其上训练。
        ''' </summary>
        ''' <param name="documents">训练文档。</param>
        ''' <param name="options">轮数与批次参数。</param>
        ''' <param name="addBos">是否在每篇文档前追加 BOS。</param>
        ''' <param name="addEos">是否在每篇文档末尾追加 EOS。</param>
        ''' <param name="onStep">每一步完成后的回调。</param>
        Public Function Fit(documents As IEnumerable(Of String),
                            Optional options As GptFitOptions = Nothing,
                            Optional addBos As Boolean = False,
                            Optional addEos As Boolean = True,
                            Optional onStep As Action(Of TrainingStepReport) = Nothing) As GptTrainingSummary

            If documents Is Nothing Then Throw New ArgumentNullException(NameOf(documents))

            Dim corpus = GptCorpus.FromDocuments(_model.Tokenizer, documents, addBos, addEos)
            Dim opt = If(options, New GptFitOptions())

            Return Fit(corpus, opt, onStep)
        End Function

        ''' <summary>在已编码的语料上训练。</summary>
        Public Function Fit(corpus As GptCorpus,
                            Optional options As GptFitOptions = Nothing,
                            Optional onStep As Action(Of TrainingStepReport) = Nothing) As GptTrainingSummary

            If corpus Is Nothing Then Throw New ArgumentNullException(NameOf(corpus))

            Dim opt = If(options, New GptFitOptions())
            Call opt.Validate()

            Dim batches = GptBatchBuilder.Build(corpus, opt.Batch, _model.Config, _model.Tokenizer.PadId)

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

        ''' <summary>在单个批次上执行一次参数更新。</summary>
        Public Function TrainStep(batch As LMBatch) As TrainingStepReport
            Call ValidateBatch(batch)
            Return _trainer.TrainStep(batch)
        End Function

        ''' <summary>
        ''' 在语料上计算平均交叉熵（按参与损失的 token 数加权），不更新参数。
        ''' </summary>
        Public Function Evaluate(corpus As GptCorpus, Optional batchOptions As GptBatchOptions = Nothing) As Double
            If corpus Is Nothing Then Throw New ArgumentNullException(NameOf(corpus))

            Dim opt = If(batchOptions, New GptBatchOptions())
            Dim batches = GptBatchBuilder.Build(corpus, opt, _model.Config, _model.Tokenizer.PadId)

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

                Dim loss = _trainer.Evaluate(batch)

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
            Return _trainer.Evaluate(batch)
        End Function

        Private Function FitBatchesCore(batches As IReadOnlyList(Of LMBatch),
                                        epochs As Integer,
                                        onStep As Action(Of TrainingStepReport)) As GptTrainingSummary

            If batches.Count = 0 Then
                Throw New ArgumentException("训练批次不能为空")
            End If
            If epochs <= 0 Then
                Throw New ArgumentException($"epochs 必须为正数，实际 {epochs}", NameOf(epochs))
            End If

            For Each batch In batches
                Call ValidateBatch(batch)
            Next

            Dim skippedBefore = _trainer.SkippedSteps
            Dim firstStep = _trainer.Step + 1
            Dim reports As New List(Of TrainingStepReport)()

            For epoch As Integer = 1 To epochs
                For Each batch In batches
                    Dim report = _trainer.TrainStep(batch)
                    reports.Add(report)
                    onStep?.Invoke(report)
                Next
            Next

            Return New GptTrainingSummary(
                reports,
                epochs,
                _trainer.SkippedSteps - skippedBefore,
                firstStep,
                _trainer.Step
            )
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
        End Sub

    End Class

End Namespace
