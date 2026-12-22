' GptBatchOptions —— 语言模型训练批次的构造参数。

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Corpus

    ''' <summary>固定长度因果语言模型批次的构造参数。</summary>
    Public Class GptBatchOptions

        ''' <summary>每条样本输入侧的序列长度；目标为右移一位后的同一长度。</summary>
        Public Property SequenceLength As Integer = 32

        ''' <summary>每个批次的样本数。</summary>
        Public Property BatchSize As Integer = 4

        ''' <summary>是否按窗口打乱顺序。</summary>
        Public Property Shuffle As Boolean = False

        ''' <summary>打乱窗口时使用的随机种子；为空时使用系统随机数。</summary>
        Public Property Seed As Integer? = Nothing

        ''' <summary>
        ''' 填充 token 编号；&lt; 0 时依次回退到调用方提供的默认填充 token、语料 EOS。
        ''' </summary>
        Public Property PadTokenId As Integer = -1

        ''' <summary>校验批次参数。</summary>
        Public Sub Validate()
            If SequenceLength <= 0 Then
                Throw New ArgumentException($"SequenceLength 必须为正数，实际 {SequenceLength}")
            End If
            If BatchSize <= 0 Then
                Throw New ArgumentException($"BatchSize 必须为正数，实际 {BatchSize}")
            End If
        End Sub

        ''' <summary>输出批次参数摘要。</summary>
        Public Overrides Function ToString() As String
            Return $"seq={SequenceLength}, batch={BatchSize}, shuffle={Shuffle}, seed={If(Seed, -1)}"
        End Function

    End Class

End Namespace
