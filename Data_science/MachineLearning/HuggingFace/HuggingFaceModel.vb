' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\HuggingFaceModel.vb
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.Data.NLP.ChineseTokenizer.HuggingFace
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Hub
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Metadata
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Weights
Imports IOPath = System.IO.Path

''' <summary>
''' 一个本地 Hugging Face 模型仓库的门面：统一暴露配置、权重与分词器。
''' </summary>
''' <remarks>
''' <para>
''' 从本地目录打开时不会联网；<see cref="FromHub"/> 会先通过 <see cref="HuggingFaceHub"/>
''' 下载所需文件到本地缓存（或指定目录），随后按本地目录处理。
''' </para>
''' <para>
''' 权重以 <see cref="HuggingFaceWeightSet"/> 表示，既可取原始字节，也可取框架张量视图。
''' </para>
''' </remarks>
Public Class HuggingFaceModel

    Private ReadOnly m_root As String
    Private ReadOnly m_weights As ModelWeightStore
    Private m_metadata As ModelMetadata
    Private m_tokenizer As HuggingFaceTokenizer

    Private Sub New(root As String, metadata As ModelMetadata, weights As ModelWeightStore)
        m_root = root
        m_metadata = metadata
        m_weights = weights
    End Sub

    ''' <summary>模型目录。</summary>
    Public ReadOnly Property Root As String
        Get
            Return m_root
        End Get
    End Property

    ''' <summary>JSON 元数据。</summary>
    Public Property Metadata As ModelMetadata
        Get
            Return m_metadata
        End Get
        Set(value As ModelMetadata)
            m_metadata = value
        End Set
    End Property

    ''' <summary>权重存储。</summary>
    Public ReadOnly Property Weights As ModelWeightStore
        Get
            Return m_weights
        End Get
    End Property

    ''' <summary>从本地模型目录打开。</summary>
    Public Shared Function FromDirectory(directory As String) As HuggingFaceModel
        If String.IsNullOrEmpty(directory) Then
            Throw New ArgumentException("模型目录不能为空", NameOf(directory))
        End If

        If Not System.IO.Directory.Exists(directory) Then
            Throw New DirectoryNotFoundException($"模型目录不存在：'{directory}'")
        End If

        Dim metadata As ModelMetadata = ModelMetadata.Load(directory)
        Dim weights As ModelWeightStore = ModelWeightStore.Open(directory)

        Return New HuggingFaceModel(directory, metadata, weights)
    End Function

    ''' <summary>
    ''' 从 Hub 下载模型文件到本地缓存后打开；不会执行仓库内的自定义 Python 代码。
    ''' </summary>
    Public Shared Function FromHub(repoId As String,
                                   Optional revision As String = "main",
                                   Optional token As String = Nothing,
                                   Optional cacheRoot As String = Nothing,
                                   Optional localDir As String = Nothing) As HuggingFaceModel
        Dim hub As New HuggingFaceHub(token, cacheRoot)
        Dim target As String = If(localDir, hub.CacheDirectory(repoId, revision))

        If Not Directory.Exists(target) Then
            Call Directory.CreateDirectory(target)
        End If

        Call hub.DownloadSnapshot(repoId, revision, target,
                                  New String() {"*.json", "tokenizer*", "*.safetensors", "*.bin", "*.onnx"})

        Return FromDirectory(target)
    End Function

    ''' <summary>
    ''' 加载分词器；复用 <c>nlp/NLP</c> 中的 HuggingFaceTokenizer 实现。
    ''' </summary>
    Public Function LoadTokenizer(Optional verbose As Boolean = False) As HuggingFaceTokenizer
        Dim tokenizerFile As String = IOPath.Combine(m_root, "tokenizer.json")

        If Not File.Exists(tokenizerFile) Then
            Throw New FileNotFoundException($"模型目录缺少 tokenizer.json：'{tokenizerFile}'", tokenizerFile)
        End If

        If m_tokenizer Is Nothing Then
            m_tokenizer = HuggingFaceTokenizer.FromPretrained(m_root, verbose)
        End If

        Return m_tokenizer
    End Function

    ''' <summary>读取权重；为空时读取全部参数。</summary>
    Public Function LoadWeights(Optional names As IEnumerable(Of String) = Nothing) As HuggingFaceWeightSet
        Return m_weights.LoadWeights(names)
    End Function

    ''' <summary>
    ''' 保存模型到目标目录：写 JSON 元数据与权重，并可选复制分词器文件。
    ''' </summary>
    Public Sub Save(directory As String,
                    Optional format As WeightFormat = WeightFormat.SafeTensors,
                    Optional maxShardSize As Long = ModelWeightStore.DefaultMaxShardSize,
                    Optional saveTokenizer As Boolean = False)
        If String.IsNullOrEmpty(directory) Then
            Throw New ArgumentException("目标目录不能为空", NameOf(directory))
        End If

        If Not System.IO.Directory.Exists(directory) Then
            Call System.IO.Directory.CreateDirectory(directory)
        End If

        If m_metadata IsNot Nothing Then
            Call m_metadata.Save(directory)
        End If

        Call ModelWeightStore.SaveWeights(LoadWeights(), directory, format, maxShardSize)

        If saveTokenizer Then
            For Each name As String In New String() {
                "tokenizer.json", "tokenizer_config.json", "special_tokens_map.json", "added_tokens.json"}

                Dim source As String = IOPath.Combine(m_root, name)

                If File.Exists(source) Then
                    Call File.Copy(source, IOPath.Combine(directory, name), overwrite:=True)
                End If
            Next
        End If
    End Sub

End Class
