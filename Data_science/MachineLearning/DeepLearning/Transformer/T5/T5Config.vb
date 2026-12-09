' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5Config.vb
' /********************************************************************************/

Imports System.IO
Imports System.Text.Json

Namespace Transformer.T5

    ''' <summary>前馈网络的两种 T5 变体。</summary>
    Public Enum T5FeedForwardKind

        ''' <summary><c>relu(wi(x)) → wo</c>（ProtT5）。</summary>
        Relu

        ''' <summary><c>gelu(wi_0(x)) ⊙ wi_1(x) → wo</c>（T5-base / MolT5）。</summary>
        GatedGelu

    End Enum

    ''' <summary>
    ''' T5 的结构超参（编码器/解码器共用）；字段名与 HuggingFace <c>config.json</c> 对应。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 与旧版 <c>Embedding.T5.T5Config</c> 的差别：<c>DKv</c> 不再要求等于 <c>DModel / NHeads</c>。
    ''' HF 的 T5 把 <c>inner_dim = NHeads * DKv</c> 作为 Q/K/V 的投影宽度，它可以大于
    ''' <c>DModel</c>（ProtT5：32 × 128 = 4096，而 d_model = 1024）。
    ''' </para>
    ''' <para>
    ''' 默认值仍是"可训练的小模型"，官方权重通过 <see cref="T5Checkpoint"/> 覆盖。
    ''' </para>
    ''' </remarks>
    Public Class T5Config

        Public Property DModel As Integer = 1024
        Public Property DKv As Integer = 256
        Public Property NHeads As Integer = 4
        Public Property NLayers As Integer = 4

        ''' <summary>解码器层数；<c>0</c> 表示与 <see cref="NLayers"/> 相同。</summary>
        Public Property NDecoderLayers As Integer = 0

        Public Property Dff As Integer = 2048
        Public Property VocabSize As Integer = 32
        Public Property NumBuckets As Integer = 32
        Public Property MaxDistance As Integer = 128
        Public Property Eps As Double = 0.000001
        Public Property SeqLen As Integer = 128

        ''' <summary>前馈网络类型；默认门控（与 T5-base 一致）。</summary>
        Public Property FeedForward As T5FeedForwardKind = T5FeedForwardKind.GatedGelu

        Public Property Dropout As Double = 0.0

        ''' <summary>Q/K/V 的融合投影宽度 <c>NHeads * DKv</c>。</summary>
        Public ReadOnly Property InnerDim As Integer
            Get
                Return NHeads * DKv
            End Get
        End Property

        ''' <summary>
        ''' 实际使用的解码器层数；<c>NDecoderLayers &lt; 0</c> 表示"没有解码器"
        ''' （HF encoder-only 检查点，用于节省一半权重内存）。
        ''' </summary>
        Public ReadOnly Property DecoderLayers As Integer
            Get
                If NDecoderLayers < 0 Then Return 0
                Return If(NDecoderLayers = 0, NLayers, NDecoderLayers)
            End Get
        End Property

        ''' <summary>按目标维度创建蛋白 T5 配置（自训练默认值）。</summary>
        Public Shared Function ForProtein(Optional seqLen As Integer = 128) As T5Config
            Return New T5Config With {
                .DModel = 1024,
                .NHeads = 4,
                .DKv = 256,
                .NLayers = 4,
                .Dff = 2048,
                .SeqLen = seqLen
            }
        End Function

        ''' <summary>按目标维度创建 SMILES T5 配置（自训练默认值）。</summary>
        Public Shared Function ForSmiles(Optional seqLen As Integer = 128) As T5Config
            Return New T5Config With {
                .DModel = 768,
                .NHeads = 4,
                .DKv = 192,
                .NLayers = 4,
                .Dff = 2048,
                .SeqLen = seqLen
            }
        End Function

        Public Sub Validate()
            If DModel <= 0 OrElse NHeads <= 0 OrElse NLayers <= 0 OrElse Dff <= 0 OrElse DKv <= 0 Then
                Throw New InvalidOperationException("T5 配置的维度必须为正数")
            End If
            If DModel Mod NHeads <> 0 Then
                Throw New InvalidOperationException($"DModel({DModel}) 必须能被 NHeads({NHeads}) 整除")
            End If
            If NumBuckets < 2 Then
                Throw New InvalidOperationException($"NumBuckets({NumBuckets}) 至少为 2")
            End If
        End Sub

        Public Sub Save(path As String)
            Dim options As New JsonSerializerOptions With {.WriteIndented = True}

            File.WriteAllText(path, JsonSerializer.Serialize(Me, options))
        End Sub

        Public Shared Function Load(path As String) As T5Config
            Dim config As T5Config = JsonSerializer.Deserialize(Of T5Config)(File.ReadAllText(path))

            Call config.Validate()

            Return config
        End Function

    End Class

End Namespace
