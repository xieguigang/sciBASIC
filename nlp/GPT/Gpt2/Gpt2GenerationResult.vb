' Gpt2GenerationResult —— 原版 GPT-2 文本生成结果。

Imports System.Collections.Generic

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Gpt2

    ''' <summary>原版 GPT-2 的一次文本生成结果。</summary>
    Public Class Gpt2GenerationResult

        Friend Sub New(text As String,
                       generatedText As String,
                       promptTokens As Integer(),
                       droppedPromptTokens As Integer,
                       generatedTokens As List(Of Integer),
                       stoppedByStopToken As Boolean,
                       useCache As Boolean,
                       cacheBytes As Long)

            Me.Text = text
            Me.GeneratedText = generatedText
            Me.PromptTokens = promptTokens
            Me.DroppedPromptTokens = droppedPromptTokens
            Me.GeneratedTokens = New List(Of Integer)(generatedTokens).AsReadOnly()
            Me.StoppedByStopToken = stoppedByStopToken
            Me.UseCache = useCache
            Me.CacheBytes = cacheBytes
        End Sub

        ''' <summary>保留的 prompt 与生成 token 一起解码后的完整文本（跳过特殊 token）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>仅新生成 token 解码后的续写文本（跳过特殊 token）。</summary>
        Public ReadOnly Property GeneratedText As String

        ''' <summary>实际送入模型的 prompt token（已按上下文窗口从左侧截断）。</summary>
        Public ReadOnly Property PromptTokens As Integer()

        ''' <summary>为容纳 <see cref="Generation.GptGenerationOptions.MaxNewTokens"/> 而从左侧丢弃的 prompt token 数。</summary>
        Public ReadOnly Property DroppedPromptTokens As Integer

        ''' <summary>生成的 token 编号（包含触发停止标记的那个 token）。</summary>
        Public ReadOnly Property GeneratedTokens As IReadOnlyList(Of Integer)

        ''' <summary>是否因遇到停止 token 而提前结束。</summary>
        Public ReadOnly Property StoppedByStopToken As Boolean

        ''' <summary>本次生成是否使用了 KV Cache。</summary>
        Public ReadOnly Property UseCache As Boolean

        ''' <summary>KV Cache 缓冲占用的字节数；未使用缓存时为 0。</summary>
        Public ReadOnly Property CacheBytes As Long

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

    End Class

End Namespace
