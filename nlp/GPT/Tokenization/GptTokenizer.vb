' GptTokenizer —— 把 nlp 的 HuggingFace 分词器适配为 LLM 算法层的文本编解码契约。

Imports Microsoft.VisualBasic.Data.NLP.ChineseTokenizer.HuggingFace
Imports Microsoft.VisualBasic.DeepLearning.LLM.Text
Imports SysIO = System.IO

Namespace Tokenization

    ''' <summary>
    ''' GPT 文本与 token 的编解码桥接，实现 <see cref="ITextCodec"/>。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 该类型只做适配，不重新实现分词算法：BPE / WordPiece / Unigram、归一化、后处理
    ''' 都由 <see cref="HuggingFaceTokenizer"/> 完成。
    ''' </para>
    ''' <para>
    ''' 与约束解码/训练/生成相关的一个重要点是词表大小必须使用 <see cref="TotalVocabSize"/>：
    ''' HuggingFace 的 <c>added_tokens</c> 可能拥有超出基础模型词表的编号。
    ''' </para>
    ''' </remarks>
    Public Class GptTokenizer
        Implements ITextCodec

        Private ReadOnly _tokenizer As HuggingFaceTokenizer
        Private ReadOnly _totalVocabSize As Integer
        Private ReadOnly _vocabulary As TokenizerVocabulary
        Private ReadOnly _specialMask As Boolean()
        Private ReadOnly _specialIds As Integer()
        Private ReadOnly _bosId As Integer
        Private ReadOnly _eosId As Integer
        Private ReadOnly _padId As Integer
        Private ReadOnly _tokenizerFile As String
        Private ReadOnly _configFile As String

        Private Sub New(tokenizer As HuggingFaceTokenizer,
                        sourceTokenizerFile As String,
                        sourceConfigFile As String)

            If tokenizer Is Nothing Then Throw New ArgumentNullException(NameOf(tokenizer))

            _tokenizer = tokenizer
            _totalVocabSize = tokenizer.TotalVocabSize
            _tokenizerFile = sourceTokenizerFile
            _configFile = sourceConfigFile

            If _totalVocabSize <= 0 Then
                Throw New SysIO.InvalidDataException("分词器没有可用的词表编号")
            End If

            _bosId = ResolveTokenId(tokenizer, tokenizer.BosToken)
            _eosId = ResolveTokenId(tokenizer, tokenizer.EosToken)
            _padId = ResolveTokenId(tokenizer, tokenizer.PadToken)

            If _padId < 0 Then _padId = _eosId

            Dim explicitSpecial As New HashSet(Of Integer)

            Call AddIfValid(explicitSpecial, _bosId)
            Call AddIfValid(explicitSpecial, _eosId)
            Call AddIfValid(explicitSpecial, _padId)
            Call AddIfValid(explicitSpecial, ResolveTokenId(tokenizer, tokenizer.Config.UnkToken))

            Dim idToText(_totalVocabSize - 1) As String
            Dim special(_totalVocabSize - 1) As Boolean
            Dim specialIds As New List(Of Integer)

            For id As Integer = 0 To _totalVocabSize - 1
                Dim text As String = tokenizer.IdToToken(id)
                Dim flag As Boolean = tokenizer.IsSpecialToken(id) OrElse explicitSpecial.Contains(id)

                idToText(id) = If(text, String.Empty)
                special(id) = flag

                If flag Then specialIds.Add(id)
            Next

            _specialMask = special
            _specialIds = specialIds.ToArray()
            _vocabulary = New TokenizerVocabulary(idToText, special)
        End Sub

        ''' <summary>底层 HuggingFace 分词器，供高级用法访问。</summary>
        Public ReadOnly Property Underlying As HuggingFaceTokenizer
            Get
                Return _tokenizer
            End Get
        End Property

        ''' <summary>完整词表容量，包含追加词。</summary>
        Public ReadOnly Property TotalVocabSize As Integer
            Get
                Return _totalVocabSize
            End Get
        End Property

        ''' <summary>句首 token 编号；不存在时为 -1。</summary>
        Public ReadOnly Property BosId As Integer
            Get
                Return _bosId
            End Get
        End Property

        ''' <summary>句尾 token 编号；不存在时为 -1。</summary>
        Public ReadOnly Property EosId As Integer
            Get
                Return _eosId
            End Get
        End Property

        ''' <summary>填充 token 编号；配置缺失时回退到 <see cref="EosId"/>。</summary>
        Public ReadOnly Property PadId As Integer
            Get
                Return _padId
            End Get
        End Property

        ''' <summary>全部保留特殊 token 的编号。</summary>
        Public ReadOnly Property SpecialIds As Integer()
            Get
                Return CType(_specialIds.Clone(), Integer())
            End Get
        End Property

        ''' <summary>词表的文本视图，供约束解码与检查点信息使用。</summary>
        Public ReadOnly Property Vocabulary As TokenizerVocabulary Implements ITextCodec.Vocabulary
            Get
                Return _vocabulary
            End Get
        End Property

        ''' <summary>分词器文件所在的原始目录；内存构造时为空。</summary>
        Public ReadOnly Property SourceDirectory As String
            Get
                If String.IsNullOrEmpty(_tokenizerFile) Then Return Nothing
                Return SysIO.Path.GetDirectoryName(_tokenizerFile)
            End Get
        End Property

        ''' <summary>是否可以把原始分词器文件复制到检查点中。</summary>
        Public ReadOnly Property CanExportTokenizer As Boolean
            Get
                Return Not String.IsNullOrEmpty(_tokenizerFile) AndAlso SysIO.File.Exists(_tokenizerFile)
            End Get
        End Property

        ''' <summary>从包含 <c>tokenizer.json</c> 的目录加载。</summary>
        Public Shared Function FromPretrained(directory As String) As GptTokenizer
            If String.IsNullOrWhiteSpace(directory) Then Throw New ArgumentNullException(NameOf(directory))

            Dim fullDirectory = SysIO.Path.GetFullPath(directory)
            Dim tokenizer = HuggingFaceTokenizer.FromPretrained(fullDirectory)
            Dim tokenizerFile = SysIO.Path.Combine(fullDirectory, "tokenizer.json")
            Dim configFile = SysIO.Path.Combine(fullDirectory, "tokenizer_config.json")

            Return New GptTokenizer(
                tokenizer,
                tokenizerFile,
                If(SysIO.File.Exists(configFile), configFile, Nothing)
            )
        End Function

        ''' <summary>从指定的分词器文件加载。</summary>
        Public Shared Function FromFile(modelFile As String,
                                        Optional configFile As String = Nothing) As GptTokenizer

            If String.IsNullOrEmpty(modelFile) Then Throw New ArgumentNullException(NameOf(modelFile))
            If Not SysIO.File.Exists(modelFile) Then Throw New SysIO.FileNotFoundException("找不到分词器文件", modelFile)

            Dim fullModel = SysIO.Path.GetFullPath(modelFile)
            Dim fullConfig As String = Nothing

            If Not String.IsNullOrEmpty(configFile) Then
                If SysIO.File.Exists(configFile) Then
                    fullConfig = SysIO.Path.GetFullPath(configFile)
                Else
                    Throw New SysIO.FileNotFoundException("找不到分词器配置文件", configFile)
                End If
            End If

            Dim tokenizer = HuggingFaceTokenizer.FromFile(fullModel, fullConfig)

            Return New GptTokenizer(tokenizer, fullModel, fullConfig)
        End Function

        ''' <summary>
        ''' 包装一个已加载的 <see cref="HuggingFaceTokenizer"/>。
        ''' </summary>
        ''' <remarks>
        ''' 这种方式没有原始文件信息，因此不能随检查点自动导出分词器。
        ''' </remarks>
        Public Shared Function FromTokenizer(tokenizer As HuggingFaceTokenizer) As GptTokenizer
            Return New GptTokenizer(tokenizer, Nothing, Nothing)
        End Function

        ''' <summary>
        ''' 编码为 token 编号；按 <see cref="ITextCodec"/> 契约不自动追加 BOS/EOS。
        ''' </summary>
        Public Function Encode(text As String) As Integer() Implements ITextCodec.Encode
            Return _tokenizer.EncodeToIds(text, addSpecialTokens:=False)
        End Function

        ''' <summary>按分词器配置与后处理器规则编码，并在适用时追加特殊 token。</summary>
        Public Function EncodeWithSpecialTokens(text As String) As Integer()
            Return _tokenizer.EncodeToIds(text, addSpecialTokens:=True)
        End Function

        ''' <summary>解码 token 编号，默认跳过特殊 token。</summary>
        Public Function Decode(ids As IEnumerable(Of Integer)) As String Implements ITextCodec.Decode
            Return _tokenizer.Decode(ids, skipSpecialTokens:=True)
        End Function

        ''' <summary>解码 token 编号，可显式保留特殊 token 的文本。</summary>
        Public Function Decode(ids As IEnumerable(Of Integer), skipSpecialTokens As Boolean) As String
            Return _tokenizer.Decode(ids, skipSpecialTokens)
        End Function

        ''' <summary>查询标记或 token 文本对应的编号；缺失时返回 -1。</summary>
        Public Function TokenIdOf(marker As String) As Integer Implements ITextCodec.TokenIdOf
            Return ResolveTokenId(_tokenizer, marker)
        End Function

        ''' <summary>判断编号是否为保留特殊 token；越界返回 False。</summary>
        Public Function IsSpecial(id As Integer) As Boolean
            If id < 0 OrElse id >= _specialMask.Length Then Return False
            Return _specialMask(id)
        End Function

        ''' <summary>
        ''' 把分词器文件复制到目标目录，文件名规范化为 <c>tokenizer.json</c> 与
        ''' <c>tokenizer_config.json</c>。
        ''' </summary>
        ''' <exception cref="InvalidOperationException">分词器没有可导出的文件来源。</exception>
        Public Sub CopyTokenizerFiles(destination As String)
            If Not CanExportTokenizer Then
                Throw New InvalidOperationException("当前分词器不是从文件加载的，无法导出 tokenizer.json；请在加载检查点时显式提供分词器")
            End If
            If String.IsNullOrEmpty(destination) Then Throw New ArgumentNullException(NameOf(destination))

            Call SysIO.Directory.CreateDirectory(destination)
            Call SysIO.File.Copy(_tokenizerFile, SysIO.Path.Combine(destination, "tokenizer.json"), overwrite:=True)

            If Not String.IsNullOrEmpty(_configFile) AndAlso SysIO.File.Exists(_configFile) Then
                Call SysIO.File.Copy(_configFile, SysIO.Path.Combine(destination, "tokenizer_config.json"), overwrite:=True)
            End If
        End Sub

        Private Shared Function ResolveTokenId(tokenizer As HuggingFaceTokenizer, token As String) As Integer
            If String.IsNullOrEmpty(token) Then Return -1

            Dim id As Integer? = tokenizer.TokenToId(token)

            Return If(id.HasValue, id.Value, -1)
        End Function

        Private Shared Sub AddIfValid(ids As HashSet(Of Integer), id As Integer)
            If id >= 0 Then Call ids.Add(id)
        End Sub

    End Class

End Namespace
