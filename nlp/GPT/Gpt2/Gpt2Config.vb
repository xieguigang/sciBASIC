' Gpt2Config —— 原版 GPT-2 结构超参，以及 HuggingFace GPT-2 config.json 的读写。

Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports SysIO = System.IO

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Gpt2

    ''' <summary>
    ''' 原版 GPT-2（OpenAI GPT-2 / HuggingFace GPT2LMHeadModel）结构超参。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 本类型描述的是经典 GPT-2：token + 可学习位置嵌入、Pre-LayerNorm、因果多头自注意力、
    ''' tanh 近似 GELU 前馈网络、权重绑定的输出头。它不同于 <see cref="GptConfig"/> 所描述的
    ''' RoPE / RMSNorm / SwiGLU 现代 decoder-only 结构。
    ''' </para>
    ''' <para>
    ''' 默认值对应最小的 GPT-2 Small（124M）配置；使用 <see cref="Tiny"/> 可构造用于测试或
    ''' 小型实验的密集配置。
    ''' </para>
    ''' </remarks>
    Public Class Gpt2Config

        ''' <summary>词表大小，GPT-2 Small 为 50257。</summary>
        Public Property VocabSize As Integer = 50257

        ''' <summary>最大位置编码长度（n_positions / n_ctx）。</summary>
        Public Property ContextLength As Integer = 1024

        ''' <summary>嵌入与隐藏层宽度 n_embd。</summary>
        Public Property EmbeddingSize As Integer = 768

        ''' <summary>解码块层数 n_layer。</summary>
        Public Property NumLayers As Integer = 12

        ''' <summary>注意力头数 n_head。</summary>
        Public Property NumHeads As Integer = 12

        ''' <summary>
        ''' 前馈网络中间层宽度；&lt;= 0 表示原版默认的 4 × <see cref="EmbeddingSize"/>。
        ''' </summary>
        Public Property FeedForwardSize As Integer = 0

        ''' <summary>LayerNorm 的数值稳定项 layer_norm_epsilon。</summary>
        Public Property LayerNormEps As Double = 0.00001

        ''' <summary>词嵌入与位置嵌入相加后的 dropout 概率 embd_pdrop。</summary>
        Public Property EmbedDropout As Double = 0.1

        ''' <summary>注意力输出与 MLP 输出残差分支的 dropout 概率 resid_pdrop。</summary>
        Public Property ResidDropout As Double = 0.1

        ''' <summary>注意力权重上的 dropout 概率 attn_pdrop。</summary>
        Public Property AttentionDropout As Double = 0.1

        ''' <summary>实际生效的单头维度。</summary>
        <JsonIgnore>
        Public ReadOnly Property HeadDim As Integer
            Get
                If NumHeads <= 0 Then Return 0
                Return EmbeddingSize \ NumHeads
            End Get
        End Property

        ''' <summary>实际生效的前馈网络中间层宽度。</summary>
        <JsonIgnore>
        Public ReadOnly Property EffectiveFeedForwardSize As Integer
            Get
                If FeedForwardSize > 0 Then Return FeedForwardSize
                If EmbeddingSize <= 0 Then Return 0
                Return 4 * EmbeddingSize
            End Get
        End Property

        ''' <summary>校验结构超参是否自洽。</summary>
        Public Sub Validate()
            If VocabSize <= 0 Then Throw New ArgumentException($"VocabSize 必须为正数，实际 {VocabSize}")
            If ContextLength <= 0 Then Throw New ArgumentException($"ContextLength 必须为正数，实际 {ContextLength}")
            If EmbeddingSize <= 0 Then Throw New ArgumentException($"EmbeddingSize 必须为正数，实际 {EmbeddingSize}")
            If NumLayers <= 0 Then Throw New ArgumentException($"NumLayers 必须为正数，实际 {NumLayers}")
            If NumHeads <= 0 Then Throw New ArgumentException($"NumHeads 必须为正数，实际 {NumHeads}")
            If EmbeddingSize Mod NumHeads <> 0 Then
                Throw New ArgumentException($"EmbeddingSize({EmbeddingSize}) 必须能被 NumHeads({NumHeads}) 整除")
            End If
            If FeedForwardSize < 0 Then
                Throw New ArgumentException($"FeedForwardSize 不能为负数，实际 {FeedForwardSize}")
            End If
            If Double.IsNaN(LayerNormEps) OrElse Double.IsInfinity(LayerNormEps) OrElse LayerNormEps <= 0 Then
                Throw New ArgumentException($"LayerNormEps 必须为有限正数，实际 {LayerNormEps}")
            End If

            Call ValidateDropout(EmbedDropout, NameOf(EmbedDropout))
            Call ValidateDropout(ResidDropout, NameOf(ResidDropout))
            Call ValidateDropout(AttentionDropout, NameOf(AttentionDropout))
        End Sub

        Private Shared Sub ValidateDropout(rate As Double, name As String)
            If Double.IsNaN(rate) OrElse Double.IsInfinity(rate) OrElse rate < 0 OrElse rate >= 1 Then
                Throw New ArgumentException($"{name} 必须落在 [0, 1) 内，实际 {rate}")
            End If
        End Sub

        ''' <summary>GPT-2 Small（124M）预设。</summary>
        Public Shared Function Small(Optional vocabSize As Integer = 50257) As Gpt2Config
            Return New Gpt2Config With {
                .VocabSize = vocabSize,
                .ContextLength = 1024,
                .EmbeddingSize = 768,
                .NumLayers = 12,
                .NumHeads = 12
            }
        End Function

        ''' <summary>GPT-2 Medium（355M）预设。</summary>
        Public Shared Function Medium(Optional vocabSize As Integer = 50257) As Gpt2Config
            Return New Gpt2Config With {
                .VocabSize = vocabSize,
                .ContextLength = 1024,
                .EmbeddingSize = 1024,
                .NumLayers = 24,
                .NumHeads = 16
            }
        End Function

        ''' <summary>GPT-2 Large（774M）预设。</summary>
        Public Shared Function Large(Optional vocabSize As Integer = 50257) As Gpt2Config
            Return New Gpt2Config With {
                .VocabSize = vocabSize,
                .ContextLength = 1024,
                .EmbeddingSize = 1280,
                .NumLayers = 36,
                .NumHeads = 20
            }
        End Function

        ''' <summary>GPT-2 XL（1.5B）预设。</summary>
        Public Shared Function XL(Optional vocabSize As Integer = 50257) As Gpt2Config
            Return New Gpt2Config With {
                .VocabSize = vocabSize,
                .ContextLength = 1024,
                .EmbeddingSize = 1600,
                .NumLayers = 48,
                .NumHeads = 25
            }
        End Function

        ''' <summary>用于回归测试与小型实验的无 dropout 微型配置。</summary>
        Public Shared Function Tiny(vocabSize As Integer) As Gpt2Config
            Return New Gpt2Config With {
                .VocabSize = vocabSize,
                .ContextLength = 64,
                .EmbeddingSize = 32,
                .NumLayers = 2,
                .NumHeads = 4,
                .FeedForwardSize = 128,
                .EmbedDropout = 0.0,
                .ResidDropout = 0.0,
                .AttentionDropout = 0.0
            }
        End Function

        ''' <summary>
        ''' 从 HuggingFace GPT-2 的 config.json 解析结构配置。
        ''' </summary>
        ''' <remarks>
        ''' 仅支持 tied embedding（<c>tie_word_embeddings</c> 为真，缺省即真）与 tanh 近似 GELU；
        ''' 遇到未支持的结构会抛出 <see cref="NotSupportedException"/>，避免静默产生错误结果。
        ''' </remarks>
        Public Shared Function FromHuggingFaceJson(json As String) As Gpt2Config
            If String.IsNullOrWhiteSpace(json) Then Throw New ArgumentNullException(NameOf(json))

            Dim dto As HuggingFaceGpt2Config

            Try
                dto = JsonSerializer.Deserialize(Of HuggingFaceGpt2Config)(json, New JsonSerializerOptions With {
                    .PropertyNameCaseInsensitive = True
                })
            Catch ex As JsonException
                Throw New SysIO.InvalidDataException("GPT-2 config.json 不是有效的 JSON", ex)
            End Try

            If dto Is Nothing Then Throw New SysIO.InvalidDataException("GPT-2 config.json 为空")

            If Not String.IsNullOrEmpty(dto.ModelType) AndAlso
               Not String.Equals(dto.ModelType, "gpt2", StringComparison.OrdinalIgnoreCase) Then
                Throw New NotSupportedException($"仅支持 model_type = gpt2，实际为 {dto.ModelType}")
            End If

            If dto.TieWordEmbeddings.HasValue AndAlso Not dto.TieWordEmbeddings.Value Then
                Throw New NotSupportedException("原版 GPT-2 实现仅支持与 wte 共享权重的 tied embedding")
            End If

            Dim activation = If(dto.ActivationFunction, "gelu_new")

            If Not IsTanhGeluName(activation) Then
                Throw New NotSupportedException(
                    $"仅支持 tanh 近似 GELU（gelu_new / gelu_pytorch_tanh / gelu_fast），实际为 {activation}")
            End If

            Dim contextLength As Integer = 1024

            If dto.NPositions.HasValue AndAlso dto.NPositions.Value > 0 Then
                contextLength = dto.NPositions.Value
            ElseIf dto.NCtx.HasValue AndAlso dto.NCtx.Value > 0 Then
                contextLength = dto.NCtx.Value
            End If

            Dim config As New Gpt2Config With {
                .VocabSize = dto.VocabSize,
                .ContextLength = contextLength,
                .EmbeddingSize = dto.NEmbd,
                .NumLayers = dto.NLayer,
                .NumHeads = dto.NHead,
                .FeedForwardSize = If(dto.NInner.HasValue AndAlso dto.NInner.Value > 0, dto.NInner.Value, 0),
                .LayerNormEps = If(dto.LayerNormEpsilon.HasValue, dto.LayerNormEpsilon.Value, 0.00001),
                .EmbedDropout = If(dto.EmbdPdrop.HasValue, dto.EmbdPdrop.Value, 0.1),
                .ResidDropout = If(dto.ResidPdrop.HasValue, dto.ResidPdrop.Value, 0.1),
                .AttentionDropout = If(dto.AttnPdrop.HasValue, dto.AttnPdrop.Value, 0.1)
            }

            Call config.Validate()

            Return config
        End Function

        ''' <summary>输出等价于 HuggingFace GPT-2 config.json 的配置文本。</summary>
        Public Function ToHuggingFaceJson() As String
            Call Validate()

            Dim payload As New Dictionary(Of String, Object) From {
                {"architectures", New String() {"GPT2LMHeadModel"}},
                {"model_type", "gpt2"},
                {"vocab_size", VocabSize},
                {"n_positions", ContextLength},
                {"n_ctx", ContextLength},
                {"n_embd", EmbeddingSize},
                {"n_layer", NumLayers},
                {"n_head", NumHeads},
                {"n_inner", EffectiveFeedForwardSize},
                {"activation_function", "gelu_new"},
                {"layer_norm_epsilon", LayerNormEps},
                {"resid_pdrop", ResidDropout},
                {"embd_pdrop", EmbedDropout},
                {"attn_pdrop", AttentionDropout},
                {"tie_word_embeddings", True}
            }

            Return JsonSerializer.Serialize(payload, New JsonSerializerOptions With {.WriteIndented = True})
        End Function

        Private Shared Function IsTanhGeluName(name As String) As Boolean
            If String.IsNullOrEmpty(name) Then Return True

            Select Case name.Trim().ToLowerInvariant()
                Case "gelu_new", "gelu_pytorch_tanh", "gelu_fast", "gelu_approximate"
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        ''' <summary>输出结构摘要。</summary>
        Public Overrides Function ToString() As String
            Return $"GPT-2: vocab={VocabSize}, ctx={ContextLength}, n_embd={EmbeddingSize}, " &
                   $"n_layer={NumLayers}, n_head={NumHeads}, head_dim={HeadDim}, " &
                   $"ffn={EffectiveFeedForwardSize}, ln_eps={LayerNormEps}"
        End Function

        Private Class HuggingFaceGpt2Config

            <JsonPropertyName("model_type")>
            Public Property ModelType As String

            <JsonPropertyName("vocab_size")>
            Public Property VocabSize As Integer

            <JsonPropertyName("n_positions")>
            Public Property NPositions As Integer?

            <JsonPropertyName("n_ctx")>
            Public Property NCtx As Integer?

            <JsonPropertyName("n_embd")>
            Public Property NEmbd As Integer

            <JsonPropertyName("n_layer")>
            Public Property NLayer As Integer

            <JsonPropertyName("n_head")>
            Public Property NHead As Integer

            <JsonPropertyName("n_inner")>
            Public Property NInner As Integer?

            <JsonPropertyName("activation_function")>
            Public Property ActivationFunction As String

            <JsonPropertyName("layer_norm_epsilon")>
            Public Property LayerNormEpsilon As Double?

            <JsonPropertyName("resid_pdrop")>
            Public Property ResidPdrop As Double?

            <JsonPropertyName("embd_pdrop")>
            Public Property EmbdPdrop As Double?

            <JsonPropertyName("attn_pdrop")>
            Public Property AttnPdrop As Double?

            <JsonPropertyName("tie_word_embeddings")>
            Public Property TieWordEmbeddings As Boolean?

        End Class

    End Class

End Namespace
