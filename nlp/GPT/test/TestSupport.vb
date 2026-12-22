Imports System.IO
Imports SysIO = System.IO
Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.ChineseTokenizer.HuggingFace
Imports Microsoft.VisualBasic.Data.NLP.GPT
Imports Microsoft.VisualBasic.Data.NLP.GPT.Gpt2
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization

Module TestSupport

    Private ReadOnly FixturesDirectory As String = SysIO.Path.Combine(AppContext.BaseDirectory, "fixtures")

    Public Function ReadFixture(name As String) As String
        Return SysIO.File.ReadAllText(SysIO.Path.Combine(FixturesDirectory, name))
    End Function

    Public Function CreateTokenizerDirectory(root As String, Optional withAddedSpecial As Boolean = True) As String
        Dim directory = SysIO.Path.Combine(root, "tokenizer-" & Guid.NewGuid().ToString("N"))
        Call SysIO.Directory.CreateDirectory(directory)

        Dim sourceName = If(withAddedSpecial, "tokenizer.json", "tokenizer_base.json")
        Call SysIO.File.Copy(SysIO.Path.Combine(FixturesDirectory, sourceName), SysIO.Path.Combine(directory, "tokenizer.json"))
        Call SysIO.File.Copy(SysIO.Path.Combine(FixturesDirectory, "tokenizer_config.json"), SysIO.Path.Combine(directory, "tokenizer_config.json"))

        Return directory
    End Function

    Public Function NewTokenizer(root As String, Optional withAddedSpecial As Boolean = True) As GptTokenizer
        Return GptTokenizer.FromPretrained(CreateTokenizerDirectory(root, withAddedSpecial))
    End Function

    Public Function NewMemoryTokenizer(Optional withAddedSpecial As Boolean = True) As GptTokenizer
        Dim sourceName = If(withAddedSpecial, "tokenizer.json", "tokenizer_base.json")
        Dim tokenizer = HuggingFaceTokenizer.FromJson(
            ReadFixture(sourceName),
            ReadFixture("tokenizer_config.json")
        )

        Return GptTokenizer.FromTokenizer(tokenizer)
    End Function

    Public Function NewConfig(vocabSize As Integer) As GptConfig
        Return New GptConfig With {
            .VocabSize = vocabSize,
            .ContextLength = 16,
            .EmbeddingSize = 16,
            .NumLayers = 1,
            .NumHeads = 2,
            .NumKvHeads = 1,
            .HeadDim = 8,
            .FeedForwardSize = 64
        }
    End Function

    Public Function NewModel(tokenizer As GptTokenizer) As GptModel
        Return GptModel.Create(NewConfig(tokenizer.TotalVocabSize), tokenizer)
    End Function

    Public Function NewGpt2Config(Optional vocabSize As Integer = 16) As Gpt2Config
        Return New Gpt2Config With {
            .VocabSize = vocabSize,
            .ContextLength = 16,
            .EmbeddingSize = 16,
            .NumLayers = 2,
            .NumHeads = 2,
            .FeedForwardSize = 64,
            .LayerNormEps = 0.00001,
            .EmbedDropout = 0.0,
            .ResidDropout = 0.0,
            .AttentionDropout = 0.0
        }
    End Function

    Public Function NewModel(root As String, Optional withAddedSpecial As Boolean = True) As GptModel
        Return NewModel(NewTokenizer(root, withAddedSpecial))
    End Function

    Public Sub AssertSequenceEqual(Of T)(expected As IEnumerable(Of T), actual As IEnumerable(Of T), message As String)
        Dim e = expected.ToArray()
        Dim a = actual.ToArray()

        If e.SequenceEqual(a) Then
            Call DebugAudit.Test(True, message)
        Else
            Call DebugAudit.Test(False, $"{message}；期望 [{String.Join(", ", e)}]，实际 [{String.Join(", ", a)}]")
        End If
    End Sub

    Public Sub AssertNear(expected As Double, actual As Double, tolerance As Double, message As String)
        Dim ok = Not Double.IsNaN(actual) AndAlso Not Double.IsInfinity(actual) AndAlso
                 Math.Abs(expected - actual) <= tolerance

        If ok Then
            Call DebugAudit.Test(True, message)
        Else
            Call DebugAudit.Test(False, $"{message}；期望 {expected:G8}，实际 {actual:G8}，容差 {tolerance:G4}")
        End If
    End Sub

    Public Sub ExpectThrows(Of T As Exception)(action As Action, message As String)
        Try
            action()
            Call DebugAudit.Test(False, $"{message}；但没有抛出异常")
        Catch ex As Exception
            If GetType(T).IsAssignableFrom(ex.GetType()) Then
                Call DebugAudit.Test(True, message)
            Else
                Call DebugAudit.Test(False, $"{message}；期望 {GetType(T).Name}，实际 {ex.GetType().Name}: {ex.Message}")
            End If
        End Try
    End Sub

End Module
