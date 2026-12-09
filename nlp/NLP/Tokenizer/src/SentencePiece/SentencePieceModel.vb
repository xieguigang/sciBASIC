' /********************************************************************************/
'  Microsoft.VisualBasic.Data.NLP
'  nlp\NLP\Tokenizer\src\SentencePiece\SentencePieceModel.vb
' /********************************************************************************/

Imports System.IO
Imports System.Text

Namespace ChineseTokenizer.SentencePiece

    ''' <summary>一条 token 化结果：ids 与逐位置的有效掩码。</summary>
    Public Class T5TokenIds

        Public Property Ids As Integer()
        Public Property Mask As Boolean()

        Public ReadOnly Property Length As Integer
            Get
                Return If(Ids Is Nothing, 0, Ids.Length)
            End Get
        End Property

    End Class

    ''' <summary>SentencePiece 词表中的一个 piece。</summary>
    Public Class SentencePiecePiece

        Public Property Text As String
        Public Property Score As Double
        Public Property PieceType As Integer

        Public Overrides Function ToString() As String
            Return Text
        End Function

    End Class

    ''' <summary>
    ''' SentencePiece <c>.model</c> 的最小只读解析器（protobuf 线格式，无第三方依赖）。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 只读取 <c>ModelProto.pieces</c>（field 1）；<c>trainer_spec</c> / <c>normalizer_spec</c>
    ''' 暂不解析，因为 T5 的蛋白词表是"空格分隔的残基 → ▁X"，不需要子词 FST。
    ''' </para>
    ''' <para>
    ''' ProtT5 的词表只有 28 个 piece（<c>&lt;pad&gt;</c>、<c>&lt;/s&gt;</c>、<c>&lt;unk&gt;</c>
    ''' 与 <c>▁A</c>…<c>▁Z</c>），因此逐残基映射是精确的；MolT5 的 32k 词表请使用
    ''' <c>tokenizer.json</c> 与 <see cref="HuggingFace.HuggingFaceTokenizer"/>。
    ''' </para>
    ''' </remarks>
    Public Class SentencePieceModel

        ''' <summary>按 id 顺序排列的 piece。</summary>
        Public Property Pieces As New List(Of SentencePiecePiece)

        Private _index As Dictionary(Of String, Integer)

        Public ReadOnly Property Count As Integer
            Get
                Return Pieces.Count
            End Get
        End Property

        Public ReadOnly Property PadId As Integer
            Get
                Return idOf("<pad>")
            End Get
        End Property

        Public ReadOnly Property EosId As Integer
            Get
                Return idOf("</s>")
            End Get
        End Property

        Public ReadOnly Property UnkId As Integer
            Get
                Return idOf("<unk>")
            End Get
        End Property

        Private Function idOf(token As String) As Integer
            Dim id As Integer

            If _index IsNot Nothing AndAlso _index.TryGetValue(token, id) Then Return id

            Return 0
        End Function

        ''' <summary>按文本查找 piece id；失败返回 <see cref="UnkId"/>。</summary>
        Public Function TokenToId(token As String) As Integer
            Dim id As Integer

            If _index IsNot Nothing AndAlso _index.TryGetValue(token, id) Then Return id

            Return UnkId
        End Function

        ''' <summary>按 id 取 piece 文本。</summary>
        Public Function IdToToken(id As Integer) As String
            If id >= 0 AndAlso id < Pieces.Count Then Return Pieces(id).Text

            Return Nothing
        End Function

        ''' <summary>解析 <c>spiece.model</c>。</summary>
        Public Shared Function Load(path As String) As SentencePieceModel
            If Not File.Exists(path) Then Throw New FileNotFoundException($"SentencePiece 模型不存在：'{path}'", path)

            Return Parse(File.ReadAllBytes(path))
        End Function

        ''' <summary>解析 SentencePiece 的 protobuf 字节流。</summary>
        Public Shared Function Parse(data As Byte()) As SentencePieceModel
            If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))

            Dim result As New SentencePieceModel()
            Dim pos As Integer = 0

            While pos < data.Length
                Dim tag As ULong = readVarint(data, pos)
                Dim field As Integer = CInt(tag >> 3)
                Dim wire As Integer = CInt(tag And 7UL)

                If field = 1 AndAlso wire = 2 Then
                    Dim length As Integer = CInt(readVarint(data, pos))
                    Dim piece = readPiece(data, pos, pos + length)

                    result.Pieces.Add(piece)
                Else
                    Call skip(data, pos, wire)
                End If
            End While

            result.rebuildIndex()

            Return result
        End Function

        ''' <summary>
        ''' 蛋白序列 → token ids：逐残基映射为 <c>"▁" + AA</c>，末尾追加 <c>&lt;/s&gt;</c>。
        ''' </summary>
        ''' <remarks>
        ''' 与 CataPro 的预处理一致：长度 &gt; 1000 时截为前 500 + 后 500；<c>U/Z/O/B</c>
        ''' 替换为 <c>X</c>；空白字符被忽略。
        ''' </remarks>
        Public Function EncodeProtein(sequence As String) As T5TokenIds
            Dim text As String = If(sequence, "")

            If text.Length > 1000 Then
                text = text.Substring(0, 500) & text.Substring(text.Length - 500)
            End If

            Dim ids As New List(Of Integer)(text.Length + 1)

            For Each ch As Char In text
                If Char.IsWhiteSpace(ch) Then Continue For

                Dim residue As Char = If("UZOB".IndexOf(ch) >= 0, "X"c, ch)
                Dim id As Integer = TokenToId("▁" & residue.ToString())

                ids.Add(id)
            Next

            ids.Add(EosId)

            Return New T5TokenIds With {
                .Ids = ids.ToArray(),
                .Mask = Enumerable.Repeat(True, ids.Count).ToArray()
            }
        End Function

        Private Sub rebuildIndex()
            _index = New Dictionary(Of String, Integer)(StringComparer.Ordinal)

            For i As Integer = 0 To Pieces.Count - 1
                If Not String.IsNullOrEmpty(Pieces(i).Text) Then
                    _index(Pieces(i).Text) = i
                End If
            Next
        End Sub

        Private Shared Function readPiece(data As Byte(), ByRef pos As Integer, [end] As Integer) As SentencePiecePiece
            Dim piece As New SentencePiecePiece With {
                .PieceType = 1,
                .Text = Nothing,
                .Score = 0.0
            }

            While pos < [end]
                Dim tag As ULong = readVarint(data, pos)
                Dim field As Integer = CInt(tag >> 3)
                Dim wire As Integer = CInt(tag And 7UL)

                Select Case field
                    Case 1
                        Dim length As Integer = CInt(readVarint(data, pos))

                        piece.Text = Encoding.UTF8.GetString(data, pos, length)
                        pos += length
                    Case 2
                        piece.Score = BitConverter.ToSingle(data, pos)
                        pos += 4
                    Case 3
                        piece.PieceType = CInt(readVarint(data, pos))
                    Case Else
                        Call skip(data, pos, wire)
                End Select
            End While

            Return piece
        End Function

        Private Shared Function readVarint(data As Byte(), ByRef pos As Integer) As ULong
            Dim result As ULong = 0
            Dim shift As Integer = 0

            While pos < data.Length
                Dim b As Byte = data(pos)
                pos += 1
                result = result Or (CULng(b And &H7F) << shift)

                If (b And &H80) = 0 Then Return result

                shift += 7

                If shift >= 64 Then Throw New InvalidDataException("SentencePiece varint 溢出")
            End While

            Throw New InvalidDataException("SentencePiece varint 被截断")
        End Function

        Private Shared Sub skip(data As Byte(), ByRef pos As Integer, wire As Integer)
            Select Case wire
                Case 0
                    Call readVarint(data, pos)
                Case 1
                    pos += 8
                Case 2
                    Dim length As Integer = CInt(readVarint(data, pos))
                    pos += length
                Case 5
                    pos += 4
                Case Else
                    Throw New InvalidDataException($"不支持的 protobuf wire type：{wire}")
            End Select
        End Sub

    End Class

End Namespace
