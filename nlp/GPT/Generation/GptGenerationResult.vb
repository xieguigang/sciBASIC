' GptGenerationResult —— 文本级生成结果。

Imports Microsoft.VisualBasic.DeepLearning.LLM.Generator
Imports System.Collections.Generic

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Generation

    ''' <summary>一次文本生成的结果，同时保留底层 token 级报告。</summary>
    Public Class GptGenerationResult

        Friend Sub New(text As String,
                       generatedText As String,
                       promptTokens As Integer(),
                       droppedPromptTokens As Integer,
                       engineResult As GenerationResult)

            Me.Text = text
            Me.GeneratedText = generatedText
            Me.PromptTokens = promptTokens
            Me.DroppedPromptTokens = droppedPromptTokens
            Me.EngineResult = engineResult
            Me.GeneratedTokens = New List(Of Integer)(engineResult.GeneratedTokens).AsReadOnly()
        End Sub

        ''' <summary>保留的 prompt 与生成 token 一起解码后的完整文本（跳过特殊 token）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>仅新生成 token 解码后的续写文本（跳过特殊 token）。</summary>
        Public ReadOnly Property GeneratedText As String

        ''' <summary>实际送入模型的 prompt token（已按上下文窗口从左侧截断）。</summary>
        Public ReadOnly Property PromptTokens As Integer()

        ''' <summary>为容纳 <see cref="GptGenerationOptions.MaxNewTokens"/> 而从左侧丢弃的 prompt token 数。</summary>
        Public ReadOnly Property DroppedPromptTokens As Integer

        ''' <summary>生成的 token 编号（包含触发停止标记的那个 token）。</summary>
        Public ReadOnly Property GeneratedTokens As IReadOnlyList(Of Integer)

        ''' <summary>是否因遇到停止 token 而提前结束。</summary>
        Public ReadOnly Property StoppedByStopToken As Boolean
            Get
                Return EngineResult.StoppedByStopToken
            End Get
        End Property

        ''' <summary>新生成的 token 数量。</summary>
        Public ReadOnly Property NewTokens As Integer
            Get
                Return GeneratedTokens.Count
            End Get
        End Property

        ''' <summary>实际送入模型的 prompt 与生成 token 总数，不会超过模型上下文长度。</summary>
        Public ReadOnly Property ContextTokens As Integer
            Get
                Return PromptTokens.Length + GeneratedTokens.Count
            End Get
        End Property

        ''' <summary>底层 LLM 生成报告（耗时、Cache 占用、计算路径等）。</summary>
        Public ReadOnly Property EngineResult As GenerationResult

    End Class

End Namespace
