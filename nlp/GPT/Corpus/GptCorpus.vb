' GptCorpus —— 把文本文档编码为语言模型训练使用的扁平 token 流。

Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports System.Collections.Generic

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Corpus

    ''' <summary>
    ''' 供因果语言模型训练使用的 token 流。文档之间默认以 EOS 分隔。
    ''' </summary>
    Public Class GptCorpus

        Private ReadOnly _tokenIds As Integer()

        Private Sub New(tokenIds As Integer(), documentCount As Integer, eosId As Integer)
            _tokenIds = tokenIds
            Me.DocumentCount = documentCount
            Me.EosId = eosId
        End Sub

        ''' <summary>扁平 token 流；调用方不应修改返回的数组。</summary>
        Public ReadOnly Property TokenIds As Integer()
            Get
                Return _tokenIds
            End Get
        End Property

        ''' <summary>token 总数。</summary>
        Public ReadOnly Property TokenCount As Integer
            Get
                Return _tokenIds.Length
            End Get
        End Property

        ''' <summary>参与编码的文档数量。</summary>
        Public ReadOnly Property DocumentCount As Integer

        ''' <summary>文档分隔使用的 EOS 编号；未知时为 -1。</summary>
        Public ReadOnly Property EosId As Integer

        ''' <summary>
        ''' 编码若干文档。
        ''' </summary>
        ''' <param name="tokenizer">编码器。</param>
        ''' <param name="documents">文档集合。</param>
        ''' <param name="addBos">是否为每个文档追加 BOS；分词器未定义 BOS 时抛异常。</param>
        ''' <param name="addEos">是否在每个文档末尾追加 EOS，用作文档分隔与生成停止标记。</param>
        Public Shared Function FromDocuments(tokenizer As GptTokenizer,
                                             documents As IEnumerable(Of String),
                                             Optional addBos As Boolean = False,
                                             Optional addEos As Boolean = True) As GptCorpus

            If tokenizer Is Nothing Then Throw New ArgumentNullException(NameOf(tokenizer))
            If documents Is Nothing Then Throw New ArgumentNullException(NameOf(documents))

            If addBos AndAlso tokenizer.BosId < 0 Then
                Throw New InvalidOperationException("分词器未定义 BOS token，无法按 addBos=True 编码")
            End If
            If addEos AndAlso tokenizer.EosId < 0 Then
                Throw New InvalidOperationException("分词器未定义 EOS token，无法按 addEos=True 分隔文档")
            End If

            Dim stream As New List(Of Integer)()
            Dim documentCount As Integer = 0

            For Each document As String In documents
                If addBos Then stream.Add(tokenizer.BosId)

                Dim ids = tokenizer.Encode(If(document, String.Empty))

                For Each id As Integer In ids
                    If id < 0 OrElse id >= tokenizer.TotalVocabSize Then
                        Throw New System.IO.InvalidDataException($"分词器输出了越界 token id {id}")
                    End If
                    stream.Add(id)
                Next

                If addEos Then stream.Add(tokenizer.EosId)

                documentCount += 1
            Next

            If documentCount = 0 Then
                Throw New ArgumentException("至少需要一个文档才能构造语料", NameOf(documents))
            End If
            If stream.Count = 0 Then
                Throw New ArgumentException("语料没有产生任何 token；请检查文档内容与 addBos/addEos 设置", NameOf(documents))
            End If

            Return New GptCorpus(stream.ToArray(), documentCount, tokenizer.EosId)
        End Function

        ''' <summary>从已有 token 编号构造语料，便于数据管线或测试使用。</summary>
        Public Shared Function FromTokenIds(tokenIds As IEnumerable(Of Integer),
                                            Optional documentCount As Integer = 0,
                                            Optional eosId As Integer = -1) As GptCorpus

            If tokenIds Is Nothing Then Throw New ArgumentNullException(NameOf(tokenIds))

            Dim stream As New List(Of Integer)()

            For Each id As Integer In tokenIds
                If id < 0 Then Throw New ArgumentException($"token id 不能为负数：{id}", NameOf(tokenIds))
                stream.Add(id)
            Next

            If stream.Count = 0 Then
                Throw New ArgumentException("token 流不能为空", NameOf(tokenIds))
            End If

            Return New GptCorpus(stream.ToArray(), documentCount, eosId)
        End Function

        ''' <summary>输出语料规模摘要。</summary>
        Public Overrides Function ToString() As String
            Return $"documents={DocumentCount}, tokens={TokenCount}, eos_id={EosId}"
        End Function

    End Class

End Namespace
