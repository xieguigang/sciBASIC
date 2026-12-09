' HuggingFace 模型文件 IO 的控制台审计入口，使用 DebugAudit 生成测试报告。

Imports System.IO
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Hub
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Metadata
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Weights
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Microsoft.VisualBasic.Net.Http

Module Program

    Private Const ReportName As String = "huggingface-audit-report.json"

    Function Main() As Integer
        Dim report As String = Path.Combine(AppContext.BaseDirectory, ReportName)
        Dim root As String = Path.Combine(AppContext.BaseDirectory, "hf-io-audit-" & Guid.NewGuid().ToString("N"))

        Call DebugAudit.Reset()
        DebugAudit.MaxEvents = 4096
        Call DebugAudit.Mark("huggingface io audit started")

        Try
            Call Directory.CreateDirectory(root)
            Call TestSafeTensors(root)
            Call TestShards(root)
            Call TestPytorch(root)
            Call TestOnnx(root)
            Call TestMetadata(root)
            Call TestFacade(root)
            Call TestHub(root)
        Catch ex As Exception
            Call DebugAudit.Test(False, $"审计套件不应抛出未处理异常：{ex.Message}")
            Call DebugAudit.Mark("audit.crash", ex.ToString())
        Finally
            Try
                If Directory.Exists(root) Then
                    Call Directory.Delete(root, recursive:=True)
                End If
            Catch
                ' 临时目录清理失败不影响审计结果
            End Try
        End Try

        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"report saved to: {report}")
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Return DebugAudit.FailureCount
    End Function

    Private Sub TestSafeTensors(root As String)
        Call DebugAudit.Mark("safetensors round-trip")
        Dim weights As New HuggingFaceWeightSet()
        Dim types As SafeTensorDType() = {
            SafeTensorDType.BOOL, SafeTensorDType.U8, SafeTensorDType.I8,
            SafeTensorDType.I16, SafeTensorDType.I32, SafeTensorDType.I64,
            SafeTensorDType.F16, SafeTensorDType.BF16, SafeTensorDType.F32, SafeTensorDType.F64}

        For Each dtype As SafeTensorDType In types
            Dim raw As Byte() = PtDataType.Encode(New Double() {1.5, -2.25}, SafeTensorTypes.ToPtType(dtype))
            Call weights.Add("w_" & SafeTensorTypes.Name(dtype), raw, dtype, 2)
        Next

        Dim file As String = Path.Combine(root, "model.safetensors")
        Call SafeTensorFile.Save(file, weights, New Dictionary(Of String, String) From {{"format", "pt"}})

        Dim header As SafeTensorHeader = SafeTensorFile.LoadHeader(file)
        Call DebugAudit.AreEqual(10, header.Tensors.Count, "header 包含全部张量")
        Call DebugAudit.AreEqual("pt", header.Metadata("format"), "header 保留 __metadata__")
        Call DebugAudit.AreEqual("F32", SafeTensorTypes.Name(header.Tensors("w_F32").DType), "dtype 正确写入")

        Dim loaded As HuggingFaceWeightSet = SafeTensorFile.Load(file)

        For Each name As String In weights.Names
            Call CheckBytes(weights.GetRawBytes(name), loaded.GetRawBytes(name), $"{name} 原始字节一致")
            Dim expected As Double() = weights.GetTensor(name).Data
            Dim actual As Double() = loaded.GetTensor(name).Data
            Call DebugAudit.AreEqual(expected.Length, actual.Length, $"{name} 张量长度一致")
            Call DebugAudit.AreEqual(expected(0), actual(0), $"{name} 张量首元素一致")
        Next

        Dim selected As HuggingFaceWeightSet = SafeTensorFile.Load(file, New String() {"w_F32"})
        Call DebugAudit.AreEqual(1, selected.Count, "按名称部分读取")
        Call DebugAudit.AreEqual("w_F32", selected.Names(0), "部分读取名称正确")

        Call ExpectThrow(Of InvalidDataException)(Sub() SafeTensorFile.ReadHeaderRange(New Byte() {1, 2, 3}),
                                                  "损坏的远程头部被拒绝")
        Call ExpectThrow(Of InvalidDataException)(Sub() SafeTensorHeader.Parse("{ broken json"),
                                                  "非法 JSON header 被拒绝")
    End Sub

    Private Sub TestShards(root As String)
        Call DebugAudit.Mark("sharded index")
        Dim folder As String = Path.Combine(root, "shards")
        Dim weights As New HuggingFaceWeightSet()

        For i As Integer = 0 To 3
            Call weights.Add($"layer.{i}.weight", New Byte(63) {}, SafeTensorDType.F32, 16)
        Next

        Dim index As WeightIndex = WeightIndex.WriteShards(weights, folder, "model.safetensors", "safetensors", 100)
        Call DebugAudit.Test(index IsNot Nothing, "生成分片索引")
        Call DebugAudit.AreEqual(4, index.WeightMap.Count, "索引覆盖全部参数")

        Dim store As ModelWeightStore = ModelWeightStore.Open(folder)
        Call DebugAudit.Test(store.HasIndex, "模型目录识别分片索引")
        Call DebugAudit.AreEqual(4, store.ShardFiles.Length, "发现 4 个分片")
        Call CheckBytes(weights.GetRawBytes("layer.2.weight"),
                        store.LoadWeights(New String() {"layer.2.weight"}).GetRawBytes("layer.2.weight"),
                        "按索引跨片读取")
    End Sub

    Private Sub TestPytorch(root As String)
        Call DebugAudit.Mark("pytorch .bin adapter")
        Dim weights As New HuggingFaceWeightSet()
        Call weights.Add("linear.weight", PtDataType.Encode(New Double() {1, 2, 3, 4}, PtElementType.Float32),
                         SafeTensorDType.F32, 4)
        Dim file As String = Path.Combine(root, "weights", "pytorch_model.bin")
        Call PytorchWeightAdapter.Save(file, weights)
        Dim loaded As HuggingFaceWeightSet = PytorchWeightAdapter.Load(file)
        Call CheckBytes(weights.GetRawBytes("linear.weight"), loaded.GetRawBytes("linear.weight"),
                        ".bin 权重往返字节一致")
    End Sub

    Private Sub TestOnnx(root As String)
        Call DebugAudit.Mark("onnx initializer adapter")
        Dim weights As New HuggingFaceWeightSet()
        Call weights.Add("W", PtDataType.Encode(New Double() {1, 2, 3, 4}, PtElementType.Float32),
                         SafeTensorDType.F32, 2, 2)
        Dim file As String = Path.Combine(root, "onnx", "model.onnx")
        Call OnnxWeightAdapter.Save(file, weights)
        Dim loaded As HuggingFaceWeightSet = OnnxWeightAdapter.Load(file)
        Call DebugAudit.AreEqual(1, loaded.Count, "ONNX initializer 被读取")
        Call CheckBytes(weights.GetRawBytes("W"), loaded.GetRawBytes("W"), "ONNX 权重往返字节一致")
    End Sub

    Private Sub TestMetadata(root As String)
        Call DebugAudit.Mark("json metadata")
        Dim folder As String = Path.Combine(root, "meta")
        Call Directory.CreateDirectory(folder)
        Call File.WriteAllText(Path.Combine(folder, "config.json"),
                               "{""model_type"":""bert"",""hidden_size"":768,""future_field"":123}",
                               New UTF8Encoding(False))
        Call File.WriteAllText(Path.Combine(folder, "generation_config.json"),
                               "{""do_sample"":true,""temperature"":0.8}",
                               New UTF8Encoding(False))

        Dim metadata As ModelMetadata = ModelMetadata.Load(folder)
        Call DebugAudit.AreEqual("bert", metadata.Config.model_type, "config.json 读取")
        Call DebugAudit.AreEqual(768, metadata.Config.hidden_size, "隐藏维度读取")
        Call DebugAudit.AreEqual(0.8R, metadata.Generation.temperature.Value, "generation_config 读取")

        Dim raw As Dictionary(Of String, Object) = ModelMetadata.ReadRawConfig(folder)
        Call DebugAudit.Test(raw.ContainsKey("future_field"), "原始 JSON 保留未知字段")

        Dim outFolder As String = Path.Combine(root, "meta-out")
        Call metadata.Save(outFolder)
        Call DebugAudit.Test(File.Exists(Path.Combine(outFolder, "config.json")), "元数据写回")
    End Sub

    Private Sub TestFacade(root As String)
        Call DebugAudit.Mark("model facade")
        Dim folder As String = Path.Combine(root, "shards")
        Dim model As HuggingFaceModel = HuggingFaceModel.FromDirectory(folder)
        Call DebugAudit.AreEqual(4, model.LoadWeights().Count, "门面读取全部权重")
        Call DebugAudit.Test(model.Metadata IsNot Nothing, "门面加载元数据")

        Call ExpectThrow(Of FileNotFoundException)(Sub() model.LoadTokenizer(),
                                                   "缺少 tokenizer.json 时给出明确异常")
    End Sub

    Private Sub TestHub(root As String)
        If Environment.GetEnvironmentVariable("HF_TEST_HUB") <> "1" Then
            Call DebugAudit.Mark("hub test skipped", "set HF_TEST_HUB=1 to enable")
            Return
        End If

        Dim repo As String = Environment.GetEnvironmentVariable("HF_TEST_REPO")

        If String.IsNullOrEmpty(repo) Then
            repo = "prajjwal1/bert-tiny"
        End If

        Dim downloadWeights As Boolean = Environment.GetEnvironmentVariable("HF_TEST_DOWNLOAD_WEIGHTS") = "1"
        Dim loadAllWeights As Boolean = Environment.GetEnvironmentVariable("HF_TEST_LOAD_ALL") = "1"
        Dim downloadAllFiles As Boolean = Environment.GetEnvironmentVariable("HF_TEST_ALL_FILES") = "1"
        Dim target As String = Environment.GetEnvironmentVariable("HF_TEST_TARGET_DIR")

        If String.IsNullOrEmpty(target) Then
            target = Path.Combine(root, "hub-snapshot")
        End If

        Call DebugAudit.Mark("huggingface hub", repo)

        Try
            Dim proxy As String = Environment.GetEnvironmentVariable("HF_PROXY")

            If Not String.IsNullOrEmpty(proxy) Then
                Call HttpClientFactory.SetProxy(proxy)
                Call DebugAudit.Mark("http proxy", proxy)
            End If

            Dim hub As New HuggingFaceHub(cacheRoot:=Path.Combine(root, "hub-cache"))
            Dim files As HubFileInfo() = hub.ListFiles(repo).ToArray()
            Call DebugAudit.Test(files.Length > 0, $"Hub tree API 列举 {repo} 的文件")

            Dim wanted As New List(Of String) From {"config.json", "special_tokens_map.json", "tokenizer_config.json"}

            For Each info As HubFileInfo In files
                If Not info.IsFile Then
                    Continue For
                End If

                If downloadAllFiles OrElse
                   (downloadWeights AndAlso (info.path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) OrElse
                                             info.path.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase))) Then
                    If Not wanted.Contains(info.path) Then
                        Call wanted.Add(info.path)
                    End If
                End If
            Next

            For Each name As String In wanted
                If files.Any(Function(f) f.IsFile AndAlso String.Equals(f.path, name, StringComparison.OrdinalIgnoreCase)) Then
                    Dim local As String = hub.DownloadFile(repo, name, targetDir:=target)
                    Call DebugAudit.Test(File.Exists(local), $"下载 {name}")
                End If
            Next

            Dim metadata As ModelMetadata = ModelMetadata.Load(target)
            Call DebugAudit.Test(metadata.Config IsNot Nothing, "Hub 模型 config.json 加载")

            If Environment.GetEnvironmentVariable("HF_TEST_TOKENIZER") = "1" AndAlso
               File.Exists(Path.Combine(target, "tokenizer.json")) Then

                Try
                    Dim model As HuggingFaceModel = HuggingFaceModel.FromDirectory(target)
                    Dim tokenizer = model.LoadTokenizer()
                    Call DebugAudit.Test(tokenizer IsNot Nothing, "tokenizer.json 加载")
                    Dim ids As Integer() = tokenizer.EncodeToIds("CCO")
                    Call DebugAudit.Test(ids.Length > 0, "分词器编码")
                    Call DebugAudit.Mark("tokenizer ids", String.Join(",", ids))
                Catch ex As Exception
                    Call DebugAudit.Test(False, $"分词器加载失败：{ex.Message}")
                End Try
            End If

            If downloadWeights AndAlso Directory.GetFiles(target, "*.bin").Length + Directory.GetFiles(target, "*.safetensors").Length > 0 Then
                Dim store As ModelWeightStore = ModelWeightStore.Open(target)
                Dim names As String() = store.WeightNames()
                Call DebugAudit.Test(names.Length > 0, "Hub 模型权重名称列表")
                Dim sample As String() = If(loadAllWeights, names, names.Take(Math.Min(3, names.Length)).ToArray())
                Dim weights As HuggingFaceWeightSet = store.LoadWeights(sample)
                Call DebugAudit.AreEqual(sample.Length, weights.Count, "Hub 模型权重加载")

                Dim decoded As Long = 0
                Dim elements As Long = 0
                Dim badTensor As String = Nothing

                For Each name As String In sample
                    Dim tensor As Microsoft.VisualBasic.MachineLearning.TensorFlow.Tensor = weights.GetTensor(name)

                    If tensor.Data.Length <= 0 Then
                        badTensor = name
                        Exit For
                    End If

                    decoded += 1
                    elements += tensor.Data.Length
                Next

                Call DebugAudit.Test(badTensor Is Nothing, $"全部 {sample.Length} 个权重张量可解码，异常项：{badTensor}")
                Call DebugAudit.Mark("decoded tensors", $"{decoded}/{sample.Length}, {elements} doubles")

            End If
        Catch ex As Exception
            Call DebugAudit.Test(False, $"Hub 下载/加载 {repo} 失败：{ex.Message}")
            Call DebugAudit.Mark("hub.error", ex.ToString())
        End Try
    End Sub

    Private Function BytesEqual(a As Byte(), b As Byte()) As Boolean
        If a Is Nothing OrElse b Is Nothing Then
            Return a Is b
        End If

        If a.Length <> b.Length Then
            Return False
        End If

        For i As Integer = 0 To a.Length - 1
            If a(i) <> b(i) Then
                Return False
            End If
        Next

        Return True
    End Function

    Private Function CheckBytes(expected As Byte(), actual As Byte(), msg As String) As Boolean
        Return DebugAudit.Test(BytesEqual(expected, actual), msg)
    End Function

    Private Function ExpectThrow(Of T As Exception)(code As Action, msg As String) As Boolean
        Try
            Call code()
        Catch ex As Exception
            Return DebugAudit.Test(TypeOf ex Is T, $"{msg}（实际 {ex.GetType().Name}）")
        End Try

        Return DebugAudit.Test(False, $"{msg}（未抛出异常）")
    End Function

End Module
