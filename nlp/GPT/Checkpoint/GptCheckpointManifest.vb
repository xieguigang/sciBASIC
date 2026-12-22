' GptCheckpointManifest —— 检查点目录中 gpt-config.json 的结构。

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Checkpoint

    ''' <summary>检查点内记录的分词器元数据。</summary>
    Public Class GptTokenizerManifest

        ''' <summary>完整词表容量（含 added tokens）。</summary>
        Public Property TotalVocabSize As Integer

        ''' <summary>句首 token 编号；缺失为 -1。</summary>
        Public Property BosId As Integer = -1

        ''' <summary>句尾 token 编号；缺失为 -1。</summary>
        Public Property EosId As Integer = -1

        ''' <summary>填充 token 编号；可能回退为 EOS。</summary>
        Public Property PadId As Integer = -1

        ''' <summary>保留特殊 token 的编号集合。</summary>
        Public Property SpecialIds As Integer() = Array.Empty(Of Integer)()

        ''' <summary>检查点是否自带 tokenizer.json。</summary>
        Public Property Exported As Boolean

        ''' <summary>相对于检查点根目录的分词器目录名。</summary>
        Public Property DirectoryName As String = "tokenizer"

    End Class

    ''' <summary>GPT 检查点的清单文件。</summary>
    Public Class GptCheckpointManifest

        Public Const FormatName As String = "scibasic.gpt.checkpoint"
        Public Const CurrentVersion As Integer = 1

        ''' <summary>格式标识。</summary>
        Public Property Format As String = FormatName

        ''' <summary>清单格式版本。</summary>
        Public Property FormatVersion As Integer = CurrentVersion

        ''' <summary>相对于检查点根目录的权重文件名。</summary>
        Public Property WeightsFile As String = "model.llm"

        ''' <summary>模型结构配置。</summary>
        Public Property Config As GptConfig

        ''' <summary>分词器元数据。</summary>
        Public Property Tokenizer As GptTokenizerManifest

    End Class

End Namespace
