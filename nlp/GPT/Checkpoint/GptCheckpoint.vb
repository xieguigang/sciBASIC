' GptCheckpoint —— 模型配置、权重与可选分词器的保存/加载。

Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports System.Text
Imports System.Text.Json
Imports SysIO = System.IO

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Checkpoint

    ''' <summary>
    ''' GPT 检查点读写。检查点目录包含 <c>gpt-config.json</c>、权重文件，以及可选的
    ''' <c>tokenizer/</c> 子目录。
    ''' </summary>
    ''' <remarks>
    ''' 检查点只保存模型参数，不保存优化器动量或训练步数；需要断点续训时应另行保存
    ''' 训练状态，本类从恢复的模型权重重开训练。
    ''' </remarks>
    Public NotInheritable Class GptCheckpoint

        Private Const ManifestFileName As String = "gpt-config.json"
        Private Const DefaultWeightsFile As String = "model.llm"
        Private Const DefaultTokenizerDirectory As String = "tokenizer"

        Private Shared ReadOnly JsonOptions As New JsonSerializerOptions With {
            .WriteIndented = True,
            .PropertyNameCaseInsensitive = True
        }

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 把模型保存到目录。
        ''' </summary>
        ''' <param name="model">要保存的模型。</param>
        ''' <param name="directory">检查点目录；不存在时创建。</param>
        ''' <param name="includeTokenizer">
        ''' 是否复制文件型分词器。内存构造的分词器不能导出，此时应传 False 并在加载时显式提供分词器。
        ''' </param>
        Public Shared Sub Save(model As GptModel,
                               directory As String,
                               Optional includeTokenizer As Boolean = True)

            If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
            If String.IsNullOrWhiteSpace(directory) Then Throw New ArgumentException("检查点目录不能为空", NameOf(directory))

            Dim root = SysIO.Path.GetFullPath(directory)
            Dim tokenizerDir = SysIO.Path.Combine(root, DefaultTokenizerDirectory)

            Call SysIO.Directory.CreateDirectory(root)

            ' 权重先落盘，清单最后写入；读取到清单即代表前面的文件已经写完。
            model.Engine.Save(SysIO.Path.Combine(root, DefaultWeightsFile))

            If includeTokenizer Then
                Dim sourceDirectory = model.Tokenizer.SourceDirectory

                If IsSameDirectory(sourceDirectory, tokenizerDir) Then
                    ' 从该检查点加载后又原地保存：分词器文件已经位于目标目录，不能先删后复制。
                Else
                    If SysIO.Directory.Exists(tokenizerDir) Then
                        Call SysIO.Directory.Delete(tokenizerDir, recursive:=True)
                    End If

                    model.Tokenizer.CopyTokenizerFiles(tokenizerDir)
                End If
            End If

            Dim manifest As New GptCheckpointManifest With {
                .Format = GptCheckpointManifest.FormatName,
                .FormatVersion = GptCheckpointManifest.CurrentVersion,
                .WeightsFile = DefaultWeightsFile,
                .Config = model.Config,
                .Tokenizer = New GptTokenizerManifest With {
                    .TotalVocabSize = model.Tokenizer.TotalVocabSize,
                    .BosId = model.Tokenizer.BosId,
                    .EosId = model.Tokenizer.EosId,
                    .PadId = model.Tokenizer.PadId,
                    .SpecialIds = model.Tokenizer.SpecialIds,
                    .Exported = includeTokenizer,
                    .DirectoryName = DefaultTokenizerDirectory
                }
            }

            Dim json = JsonSerializer.Serialize(manifest, JsonOptions)

            SysIO.File.WriteAllText(
                SysIO.Path.Combine(root, ManifestFileName),
                json,
                New UTF8Encoding(encoderShouldEmitUTF8Identifier:=False)
            )
        End Sub

        ''' <summary>
        ''' 从检查点目录恢复模型。
        ''' </summary>
        ''' <param name="directory">检查点目录。</param>
        ''' <param name="tokenizer">
        ''' 外部提供的分词器。为空时尝试加载检查点自带的 <c>tokenizer/tokenizer.json</c>。
        ''' </param>
        Public Shared Function Load(directory As String,
                                    Optional tokenizer As GptTokenizer = Nothing) As GptModel

            If String.IsNullOrWhiteSpace(directory) Then Throw New ArgumentException("检查点目录不能为空", NameOf(directory))

            Dim root = SysIO.Path.GetFullPath(directory)

            If Not SysIO.Directory.Exists(root) Then
                Throw New SysIO.DirectoryNotFoundException($"检查点目录不存在：{root}")
            End If

            Dim manifestPath = SysIO.Path.Combine(root, ManifestFileName)

            If Not SysIO.File.Exists(manifestPath) Then
                Throw New SysIO.FileNotFoundException($"检查点缺少清单文件 {ManifestFileName}", manifestPath)
            End If

            Dim manifest As GptCheckpointManifest

            Try
                Dim json = SysIO.File.ReadAllText(manifestPath)
                manifest = JsonSerializer.Deserialize(Of GptCheckpointManifest)(json, JsonOptions)
            Catch ex As JsonException
                Throw New SysIO.InvalidDataException("检查点清单不是有效的 JSON", ex)
            End Try

            If manifest Is Nothing Then
                Throw New SysIO.InvalidDataException("检查点清单为空")
            End If

            If Not String.Equals(manifest.Format, GptCheckpointManifest.FormatName, StringComparison.Ordinal) Then
                Throw New SysIO.InvalidDataException($"不支持的检查点格式：{manifest.Format}")
            End If

            If manifest.FormatVersion <> GptCheckpointManifest.CurrentVersion Then
                Throw New SysIO.InvalidDataException($"不支持的检查点版本：{manifest.FormatVersion}")
            End If

            If manifest.Config Is Nothing Then
                Throw New SysIO.InvalidDataException("检查点缺少模型配置")
            End If

            Try
                Call manifest.Config.Validate()
            Catch ex As ArgumentException
                Throw New SysIO.InvalidDataException("检查点中的模型配置不合法", ex)
            End Try

            If manifest.Tokenizer Is Nothing Then
                Throw New SysIO.InvalidDataException("检查点缺少分词器元数据")
            End If

            Dim resolvedTokenizer = ResolveTokenizer(root, manifest, tokenizer)

            Call ValidateTokenizer(manifest.Tokenizer, resolvedTokenizer)

            Dim model = GptModel.CreateCore(manifest.Config, resolvedTokenizer, weightDecay:=0.01)
            Dim weightsPath = ResolveInside(root, manifest.WeightsFile)

            If Not SysIO.File.Exists(weightsPath) Then
                Throw New SysIO.FileNotFoundException("检查点缺少权重文件", weightsPath)
            End If

            Dim loaded As Integer

            Try
                loaded = model.Engine.Load(weightsPath)
            Catch ex As SysIO.InvalidDataException
                Throw New SysIO.InvalidDataException("检查点权重与模型配置不匹配", ex)
            Catch ex As SysIO.EndOfStreamException
                Throw New SysIO.InvalidDataException("检查点权重文件被截断", ex)
            End Try

            If loaded <> model.Engine.ParameterCount Then
                Throw New SysIO.InvalidDataException(
                    $"检查点只恢复了 {loaded} / {model.Engine.ParameterCount} 个参数，权重文件不完整")
            End If

            Return model
        End Function

        Private Shared Function ResolveTokenizer(root As String,
                                                 manifest As GptCheckpointManifest,
                                                 externalTokenizer As GptTokenizer) As GptTokenizer

            If externalTokenizer IsNot Nothing Then Return externalTokenizer

            If Not manifest.Tokenizer.Exported Then
                Throw New ArgumentException("该检查点没有导出分词器，请在加载时显式传入 tokenizer 参数")
            End If

            Dim tokenizerDir = ResolveInside(root, manifest.Tokenizer.DirectoryName)
            Dim tokenizerFile = SysIO.Path.Combine(tokenizerDir, "tokenizer.json")

            If Not SysIO.File.Exists(tokenizerFile) Then
                Throw New SysIO.FileNotFoundException("检查点声明导出了分词器，但缺少 tokenizer.json", tokenizerFile)
            End If

            Return GptTokenizer.FromPretrained(tokenizerDir)
        End Function

        Private Shared Sub ValidateTokenizer(expected As GptTokenizerManifest, actual As GptTokenizer)
            If expected.TotalVocabSize <> actual.TotalVocabSize Then
                Throw New SysIO.InvalidDataException(
                    $"分词器词表大小 {actual.TotalVocabSize} 与检查点的 {expected.TotalVocabSize} 不一致")
            End If

            If expected.BosId <> actual.BosId OrElse expected.EosId <> actual.EosId OrElse expected.PadId <> actual.PadId Then
                Throw New SysIO.InvalidDataException(
                    $"分词器特殊 token 编号 (BOS={actual.BosId}, EOS={actual.EosId}, PAD={actual.PadId}) " &
                    $"与检查点 (BOS={expected.BosId}, EOS={expected.EosId}, PAD={expected.PadId}) 不一致")
            End If

            Dim expectedSpecial = If(expected.SpecialIds, Array.Empty(Of Integer)())
            Dim actualSpecial = actual.SpecialIds

            If Not expectedSpecial.SequenceEqual(actualSpecial) Then
                Throw New SysIO.InvalidDataException("分词器特殊 token 集合与检查点记录不一致")
            End If
        End Sub

        Private Shared Function IsSameDirectory(a As String, b As String) As Boolean
            If String.IsNullOrEmpty(a) OrElse String.IsNullOrEmpty(b) Then Return False

            Dim left = SysIO.Path.GetFullPath(a).TrimEnd(SysIO.Path.DirectorySeparatorChar, SysIO.Path.AltDirectorySeparatorChar)
            Dim right = SysIO.Path.GetFullPath(b).TrimEnd(SysIO.Path.DirectorySeparatorChar, SysIO.Path.AltDirectorySeparatorChar)

            Return String.Equals(left, right, StringComparison.OrdinalIgnoreCase)
        End Function

        Private Shared Function ResolveInside(root As String, relativePath As String) As String
            If String.IsNullOrWhiteSpace(relativePath) Then
                Throw New SysIO.InvalidDataException("检查点清单包含空的相对路径")
            End If

            If SysIO.Path.IsPathRooted(relativePath) Then
                Throw New SysIO.InvalidDataException($"检查点清单不允许绝对路径：{relativePath}")
            End If

            Dim fullPath = SysIO.Path.GetFullPath(SysIO.Path.Combine(root, relativePath))
            Dim prefix = root.TrimEnd(SysIO.Path.DirectorySeparatorChar, SysIO.Path.AltDirectorySeparatorChar) &
                         SysIO.Path.DirectorySeparatorChar

            If Not fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                Throw New SysIO.InvalidDataException($"检查点路径越出根目录：{relativePath}")
            End If

            Return fullPath
        End Function

    End Class

End Namespace
