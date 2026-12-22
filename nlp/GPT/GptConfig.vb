' GptConfig —— GPT 结构超参，以及到现有 decoder-only 引擎配置的映射。

Imports Microsoft.VisualBasic.DeepLearning.LLM
Imports System.Text.Json.Serialization

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT

    ''' <summary>
    ''' 稠密 GPT decoder-only 模型的结构超参。
    ''' </summary>
    ''' <remarks>
    ''' 本库复用 <see cref="LLMModel"/> 的 RoPE / RMSNorm / SwiGLU 解码块，因此这里的 GPT
    ''' 是 decoder-only 语言模型的统称，并不与经典 GPT-2 的 learned position embedding /
    ''' LayerNorm / GELU 权重逐位兼容。
    ''' </remarks>
    Public Class GptConfig

        ''' <summary>词表大小（输出层与词嵌入的行数）。</summary>
        Public Property VocabSize As Integer = 1024

        ''' <summary>最大上下文长度（训练窗口上限与 KV Cache 容量）。</summary>
        Public Property ContextLength As Integer = 256

        ''' <summary>模型宽度 d_model。</summary>
        Public Property EmbeddingSize As Integer = 128

        ''' <summary>解码层数。</summary>
        Public Property NumLayers As Integer = 4

        ''' <summary>Query 注意力头数。</summary>
        Public Property NumHeads As Integer = 4

        ''' <summary>K/V 头数；&lt;= 0 表示与 <see cref="NumHeads"/> 相同（标准 MHA）。</summary>
        Public Property NumKvHeads As Integer = 0

        ''' <summary>单头维度；&lt;= 0 表示由 <c>EmbeddingSize / NumHeads</c> 推导。</summary>
        Public Property HeadDim As Integer = 0

        ''' <summary>FFN 中间层宽度；&lt;= 0 表示自动取对齐到 64 的 4·d_model。</summary>
        Public Property FeedForwardSize As Integer = 0

        ''' <summary>RoPE 的旋转基数 θ。</summary>
        Public Property RopeTheta As Double = LLMTensorOps.DefaultRopeTheta

        ''' <summary>实际生效的 K/V 头数。</summary>
        <JsonIgnore>
        Public ReadOnly Property EffectiveKvHeads As Integer
            Get
                If NumKvHeads <= 0 Then Return NumHeads
                Return NumKvHeads
            End Get
        End Property

        ''' <summary>实际生效的单头维度。</summary>
        <JsonIgnore>
        Public ReadOnly Property EffectiveHeadDim As Integer
            Get
                If HeadDim > 0 Then Return HeadDim
                If NumHeads <= 0 Then Return 0
                Return EmbeddingSize \ NumHeads
            End Get
        End Property

        ''' <summary>实际生效的 FFN 中间层宽度。</summary>
        <JsonIgnore>
        Public ReadOnly Property EffectiveFeedForwardSize As Integer
            Get
                If FeedForwardSize > 0 Then Return FeedForwardSize
                If EmbeddingSize <= 0 Then Return 0
                Return AlignUp(4 * EmbeddingSize, 64)
            End Get
        End Property

        ''' <summary>
        ''' 校验结构超参是否自洽；不合法时抛出 <see cref="ArgumentException"/>。
        ''' </summary>
        Public Sub Validate()
            If VocabSize <= 0 Then Throw New ArgumentException($"VocabSize 必须为正数，实际 {VocabSize}")
            If ContextLength <= 0 Then Throw New ArgumentException($"ContextLength 必须为正数，实际 {ContextLength}")
            If EmbeddingSize <= 0 Then Throw New ArgumentException($"EmbeddingSize 必须为正数，实际 {EmbeddingSize}")
            If NumLayers <= 0 Then Throw New ArgumentException($"NumLayers 必须为正数，实际 {NumLayers}")
            If NumHeads <= 0 Then Throw New ArgumentException($"NumHeads 必须为正数，实际 {NumHeads}")
            If FeedForwardSize < 0 Then Throw New ArgumentException($"FeedForwardSize 不能为负数，实际 {FeedForwardSize}")
            If Double.IsNaN(RopeTheta) OrElse Double.IsInfinity(RopeTheta) OrElse RopeTheta <= 0 Then
                Throw New ArgumentException($"RopeTheta 必须为有限正数，实际 {RopeTheta}")
            End If

            Dim headDim = EffectiveHeadDim

            If headDim <= 0 OrElse headDim * NumHeads <> EmbeddingSize Then
                Throw New ArgumentException(
                    $"EffectiveHeadDim({headDim}) × NumHeads({NumHeads}) 必须等于 EmbeddingSize({EmbeddingSize})")
            End If

            If headDim Mod 2 <> 0 Then
                Throw New ArgumentException($"RoPE 要求 HeadDim 为偶数，实际 {headDim}")
            End If

            Dim kvHeads = EffectiveKvHeads

            If kvHeads <= 0 Then
                Throw New ArgumentException($"EffectiveKvHeads 必须为正数，实际 {kvHeads}")
            End If

            If kvHeads > NumHeads Then
                Throw New ArgumentException($"NumKvHeads({kvHeads}) 不能大于 NumHeads({NumHeads})")
            End If

            If NumHeads Mod kvHeads <> 0 Then
                Throw New ArgumentException($"NumHeads({NumHeads}) 必须能被 NumKvHeads({kvHeads}) 整除")
            End If
        End Sub

        ''' <summary>转换为现有 decoder-only 引擎的结构配置（固定关闭 MoE）。</summary>
        Public Function ToEngineConfig() As LLMModelConfig
            Call Validate()

            Dim config As New LLMModelConfig With {
                .VocabSize = VocabSize,
                .DModel = EmbeddingSize,
                .NumLayers = NumLayers,
                .NumHeads = NumHeads,
                .NumKvHeads = EffectiveKvHeads,
                .HeadDim = EffectiveHeadDim,
                .MaxSeqLen = ContextLength,
                .RopeTheta = RopeTheta,
                .DenseFfnHidden = EffectiveFeedForwardSize,
                .UseMoE = False
            }

            Call config.Validate()

            Return config
        End Function

        ''' <summary>测试与示例使用的小型配置。</summary>
        Public Shared Function Tiny(vocabSize As Integer) As GptConfig
            Return New GptConfig With {
                .VocabSize = vocabSize,
                .ContextLength = 64,
                .EmbeddingSize = 32,
                .NumLayers = 2,
                .NumHeads = 4,
                .NumKvHeads = 2,
                .FeedForwardSize = 128
            }
        End Function

        ''' <summary>小规模训练的起始配置，不代表 GPT-2 的任何参数档位。</summary>
        Public Shared Function Small(vocabSize As Integer) As GptConfig
            Return New GptConfig With {
                .VocabSize = vocabSize,
                .ContextLength = 256,
                .EmbeddingSize = 128,
                .NumLayers = 4,
                .NumHeads = 4,
                .NumKvHeads = 4,
                .FeedForwardSize = 512
            }
        End Function

        ''' <summary>中等规模训练的起始配置，不代表 GPT-2 的任何参数档位。</summary>
        Public Shared Function Medium(vocabSize As Integer) As GptConfig
            Return New GptConfig With {
                .VocabSize = vocabSize,
                .ContextLength = 512,
                .EmbeddingSize = 256,
                .NumLayers = 6,
                .NumHeads = 8,
                .NumKvHeads = 8,
                .FeedForwardSize = 1024
            }
        End Function

        Private Shared Function AlignUp(value As Integer, alignment As Integer) As Integer
            If alignment <= 1 Then Return System.Math.Max(value, 1)
            Return System.Math.Max(((value + alignment - 1) \ alignment) * alignment, alignment)
        End Function

        ''' <summary>输出结构摘要。</summary>
        Public Overrides Function ToString() As String
            Return $"vocab={VocabSize}, ctx={ContextLength}, d_model={EmbeddingSize}, layers={NumLayers}, " &
                   $"heads={NumHeads}/{EffectiveKvHeads}, head_dim={EffectiveHeadDim}, " &
                   $"ffn={EffectiveFeedForwardSize}, rope_theta={RopeTheta}"
        End Function

    End Class

End Namespace
