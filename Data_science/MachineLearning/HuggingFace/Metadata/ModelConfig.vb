' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\Metadata\ModelConfig.vb
' /********************************************************************************/

Imports System.IO
Imports System.Text
Imports Microsoft.VisualBasic.Serialization.JSON
Imports IOPath = System.IO.Path

Namespace Metadata

    ''' <summary>
    ''' <c>config.json</c> 的强类型视图；未列出的字段会被 JSON 反序列化器忽略，不会丢失在磁盘上。
    ''' </summary>
    Public Class ModelConfig

        Public Property model_type As String
        Public Property architectures As String()
        Public Property hidden_size As Integer
        Public Property num_hidden_layers As Integer
        Public Property num_attention_heads As Integer
        Public Property intermediate_size As Integer
        Public Property vocab_size As Integer
        Public Property torch_dtype As String
        Public Property dtype As String
        Public Property use_cache As Boolean
        Public Property bos_token_id As Integer?
        Public Property eos_token_id As Integer?
        Public Property pad_token_id As Integer?

    End Class

    ''' <summary><c>generation_config.json</c> 的强类型视图。</summary>
    Public Class GenerationConfig

        Public Property bos_token_id As Integer?
        Public Property eos_token_id As Integer?
        Public Property pad_token_id As Integer?
        Public Property max_length As Integer?
        Public Property max_new_tokens As Integer?
        Public Property do_sample As Boolean?
        Public Property temperature As Double?
        Public Property top_p As Double?
        Public Property top_k As Integer?
        Public Property repetition_penalty As Double?

    End Class

    ''' <summary>
    ''' 一个模型目录中的 JSON 元数据集合。
    ''' </summary>
    Public Class ModelMetadata

        ''' <summary><c>config.json</c> 的内容；文件不存在时为 <c>Nothing</c>。</summary>
        Public Property Config As ModelConfig

        ''' <summary><c>generation_config.json</c> 的内容；文件不存在时为 <c>Nothing</c>。</summary>
        Public Property Generation As GenerationConfig

        ''' <summary><c>special_tokens_map.json</c> 的原始映射。</summary>
        Public Property SpecialTokens As Dictionary(Of String, Object)

        ''' <summary>读取模型目录中的 JSON 元数据。</summary>
        Public Shared Function Load(root As String) As ModelMetadata
            If String.IsNullOrEmpty(root) Then
                Throw New ArgumentException("模型目录不能为空", NameOf(root))
            End If

            Dim result As New ModelMetadata()
            Dim configFile As String = IOPath.Combine(root, "config.json")

            If File.Exists(configFile) Then
                result.Config = File.ReadAllText(configFile, Encoding.UTF8).LoadJSON(Of ModelConfig)()
            End If

            Dim generationFile As String = IOPath.Combine(root, "generation_config.json")

            If File.Exists(generationFile) Then
                result.Generation = File.ReadAllText(generationFile, Encoding.UTF8).LoadJSON(Of GenerationConfig)()
            End If

            Dim specialFile As String = IOPath.Combine(root, "special_tokens_map.json")

            If File.Exists(specialFile) Then
                result.SpecialTokens = File.ReadAllText(specialFile, Encoding.UTF8) _
                    .LoadJSON(Of Dictionary(Of String, Object))()
            End If

            Return result
        End Function

        ''' <summary>把已加载的元数据写回模型目录；为 <c>Nothing</c> 的条目不会生成文件。</summary>
        Public Sub Save(root As String)
            If String.IsNullOrEmpty(root) Then
                Throw New ArgumentException("模型目录不能为空", NameOf(root))
            End If

            If Not Directory.Exists(root) Then
                Call Directory.CreateDirectory(root)
            End If

            If Config IsNot Nothing Then
                Call File.WriteAllText(IOPath.Combine(root, "config.json"), Config.GetJson(indent:=True), New UTF8Encoding(False))
            End If

            If Generation IsNot Nothing Then
                Call File.WriteAllText(IOPath.Combine(root, "generation_config.json"), Generation.GetJson(indent:=True), New UTF8Encoding(False))
            End If

            If SpecialTokens IsNot Nothing Then
                Call File.WriteAllText(IOPath.Combine(root, "special_tokens_map.json"), SpecialTokens.GetJson(indent:=True), New UTF8Encoding(False))
            End If
        End Sub

        ''' <summary>
        ''' 以原始字典形式读取 <c>config.json</c>，用于访问强类型 DTO 未覆盖的新字段。
        ''' </summary>
        Public Shared Function ReadRawConfig(root As String) As Dictionary(Of String, Object)
            Dim configFile As String = IOPath.Combine(root, "config.json")

            If Not File.Exists(configFile) Then
                Throw New FileNotFoundException($"模型配置文件不存在：'{configFile}'", configFile)
            End If

            Return File.ReadAllText(configFile, Encoding.UTF8).LoadJSON(Of Dictionary(Of String, Object))()
        End Function

    End Class

End Namespace
