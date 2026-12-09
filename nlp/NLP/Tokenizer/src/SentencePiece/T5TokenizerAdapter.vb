' /********************************************************************************/
'  Microsoft.VisualBasic.Data.NLP
'  nlp\NLP\Tokenizer\src\SentencePiece\T5TokenizerAdapter.vb
' /********************************************************************************/

Namespace ChineseTokenizer.SentencePiece

    ''' <summary>
    ''' MolT5 的分词适配：复用 <c>tokenizer.json</c> 的 Unigram/Metaspace 流水线，
    ''' 并保证末尾存在 <c>&lt;/s&gt;</c>。
    ''' </summary>
    Public Class MolT5Tokenizer

        Private ReadOnly _tokenizer As HuggingFace.HuggingFaceTokenizer
        Private ReadOnly _eos As Integer

        Public Sub New(modelDirectory As String)
            _tokenizer = HuggingFace.HuggingFaceTokenizer.FromPretrained(modelDirectory)

            Dim id As Integer? = _tokenizer.TokenToId("</s>")
            _eos = If(id.HasValue, id.Value, 1)
        End Sub

        ''' <summary>SMILES → token ids（含末尾 EOS）。</summary>
        Public Function Encode(smiles As String) As T5TokenIds
            Dim encoding = _tokenizer.Encode(smiles, addSpecialTokens:=True)
            Dim ids As New List(Of Integer)(encoding.Ids)

            If ids.Count = 0 OrElse ids(ids.Count - 1) <> _eos Then
                ids.Add(_eos)
            End If

            Dim mask(ids.Count - 1) As Boolean

            For i As Integer = 0 To mask.Length - 1
                mask(i) = True
            Next

            Return New T5TokenIds With {
                .Ids = ids.ToArray(),
                .Mask = mask
            }
        End Function

    End Class

End Namespace
