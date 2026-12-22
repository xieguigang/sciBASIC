' GptTrainingSummary —— 一次 Fit 调用的结果摘要。

Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer
Imports System.Collections.Generic
Imports System.Linq

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Training

    ''' <summary>一次连续训练调用的汇总信息。</summary>
    Public Class GptTrainingSummary

        Friend Sub New(reports As IList(Of TrainingStepReport),
                       epochs As Integer,
                       skippedSteps As Integer,
                       firstStep As Integer,
                       lastStep As Integer)

            Dim copy As New List(Of TrainingStepReport)(reports)

            Me.History = copy.AsReadOnly()
            Me.Steps = copy.Count
            Me.Epochs = epochs
            Me.SkippedSteps = skippedSteps
            Me.FirstStep = firstStep
            Me.LastStep = lastStep

            If copy.Count = 0 Then Return

            Dim first = copy(0)
            Dim last = copy(copy.Count - 1)
            Dim best = first

            For Each report In copy.Skip(1)
                If Double.IsNaN(report.Loss) Then Continue For
                If Double.IsNaN(best.Loss) OrElse report.Loss < best.Loss Then best = report
            Next

            _FirstLoss = first.Loss
            _LastLoss = last.Loss
            _BestLoss = best.Loss
            _FirstPerplexity = first.Perplexity
            _LastPerplexity = last.Perplexity
            _BestPerplexity = best.Perplexity
            _HasLoss = True
        End Sub

        Private ReadOnly _FirstLoss As Double
        Private ReadOnly _LastLoss As Double
        Private ReadOnly _BestLoss As Double
        Private ReadOnly _FirstPerplexity As Double
        Private ReadOnly _LastPerplexity As Double
        Private ReadOnly _BestPerplexity As Double
        Private ReadOnly _HasLoss As Boolean

        ''' <summary>本次调用实际执行的训练步数。</summary>
        Public ReadOnly Property Steps As Integer

        ''' <summary>本次调用覆盖的轮数。</summary>
        Public ReadOnly Property Epochs As Integer

        ''' <summary>本次调用中被安全网跳过的更新步数。</summary>
        Public ReadOnly Property SkippedSteps As Integer

        ''' <summary>底层训练器的首个全局步号（1 基）。</summary>
        Public ReadOnly Property FirstStep As Integer

        ''' <summary>底层训练器的最后一个全局步号（1 基）。</summary>
        Public ReadOnly Property LastStep As Integer

        ''' <summary>本次调用的第一步损失。</summary>
        Public ReadOnly Property FirstLoss As Double
            Get
                Return _FirstLoss
            End Get
        End Property

        ''' <summary>本次调用最后一步的损失。</summary>
        Public ReadOnly Property LastLoss As Double
            Get
                Return _LastLoss
            End Get
        End Property

        ''' <summary>本次调用中的最低损失。</summary>
        Public ReadOnly Property BestLoss As Double
            Get
                Return _BestLoss
            End Get
        End Property

        ''' <summary>第一步的困惑度。</summary>
        Public ReadOnly Property FirstPerplexity As Double
            Get
                Return _FirstPerplexity
            End Get
        End Property

        ''' <summary>最后一步的困惑度。</summary>
        Public ReadOnly Property LastPerplexity As Double
            Get
                Return _LastPerplexity
            End Get
        End Property

        ''' <summary>最低损失对应步的困惑度。</summary>
        Public ReadOnly Property BestPerplexity As Double
            Get
                Return _BestPerplexity
            End Get
        End Property

        ''' <summary>最后一步损失是否低于第一步。</summary>
        Public ReadOnly Property Improved As Boolean
            Get
                Return _HasLoss AndAlso _LastLoss < _FirstLoss
            End Get
        End Property

        ''' <summary>本次调用的逐步报告。</summary>
        Public ReadOnly Property History As IReadOnlyList(Of TrainingStepReport)

        ''' <summary>输出训练摘要。</summary>
        Public Overrides Function ToString() As String
            If Not _HasLoss Then Return $"steps={Steps}, epochs={Epochs}"
            Return $"steps={Steps}, epochs={Epochs}, loss {_FirstLoss:F4} -> {_LastLoss:F4} (min {_BestLoss:F4}), " &
                   $"ppl {_FirstPerplexity:F3} -> {_LastPerplexity:F3}, skipped={SkippedSteps}"
        End Function

    End Class

End Namespace
