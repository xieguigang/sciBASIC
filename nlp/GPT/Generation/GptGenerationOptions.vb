' GptGenerationOptions —— 文本级 GPT 生成的参数。

Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Generation

    ''' <summary>文本生成的采样、停止与上下文参数。</summary>
    Public Class GptGenerationOptions

        ''' <summary>最多新生成的 token 数；必须小于模型上下文长度。</summary>
        Public Property MaxNewTokens As Integer = 64

        ''' <summary>是否使用 KV Cache（False 时每步重算前缀，用于正确性对照）。</summary>
        Public Property UseCache As Boolean = True

        ''' <summary>采样配置；默认贪心，便于复现。</summary>
        Public Property Sampling As SamplingConfig = SamplingConfig.GreedySampling()

        ''' <summary>
        ''' 停止 token 编号。为空（Nothing）时默认使用分词器 EOS；传空数组可禁用停止标记。
        ''' </summary>
        Public Property StopTokenIds As Integer() = Nothing

        ''' <summary>采样前的 logits 处理器：<c>(logits, stepIndex) → logits</c>。</summary>
        Public Property LogitsProcessor As Func(Of Double(), Integer, Double()) = Nothing

        ''' <summary>是否记录每一步的耗时。</summary>
        Public Property TrackTiming As Boolean = True

        ''' <summary>校验与模型无关的生成参数。</summary>
        Public Sub Validate()
            If MaxNewTokens <= 0 Then
                Throw New ArgumentException($"MaxNewTokens 必须为正数，实际 {MaxNewTokens}")
            End If
            If Sampling Is Nothing Then
                Throw New ArgumentException("Sampling 采样配置不能为空")
            End If
        End Sub

    End Class

End Namespace
