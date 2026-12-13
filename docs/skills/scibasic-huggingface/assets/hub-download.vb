' /********************************************************************************/
'  Hub demo: list a repository, download selected files, read the remote
'  safetensors header, then load a few weights from the downloaded snapshot.
'
'  Network access is opt-in: set HF_DEMO_REPO=<owner/name> to run the download.
'  Optional: HF_PROXY (default http://127.0.0.1:10809, empty string disables the proxy),
'            HF_DEMO_DIR (target folder), HF_TOKEN (private repos).
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Hub
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Weights
Imports Microsoft.VisualBasic.Net.Http
Imports std = System.Math

''' <summary>
''' Downloads a small model repository and inspects it without decoding every tensor.
''' </summary>
Public Module HubDownloadDemo

    ''' <summary>
    ''' 本地默认代理（Clash / V2Ray 常见端口）。用 HF_PROXY 覆盖；设为空字符串表示直连。
    ''' </summary>
    Private Const DefaultProxy As String = "http://127.0.0.1:10809"

    Public Sub Main(args As String())
        Call DebugAudit.Reset()

        Dim repo As String = Environment.GetEnvironmentVariable("HF_DEMO_REPO")
        Dim target As String = Environment.GetEnvironmentVariable("HF_DEMO_DIR")

        If String.IsNullOrEmpty(target) Then
            target = Path.Combine(Path.GetTempPath(), "hf-demo-" & Guid.NewGuid().ToString("N"))
        End If

        If String.IsNullOrEmpty(repo) Then
            Call DebugAudit.Mark("hub demo skipped", "set HF_DEMO_REPO=<owner/name> to enable the download")
            Call Console.WriteLine("  [skip] set HF_DEMO_REPO=<owner/name> to run the download demo")
            Environment.ExitCode = 0
            Return
        End If

        Try
            ' 代理必须在第一次 HTTP 请求之前设置：HttpClientFactory.Client 惰性创建并被缓存，
            ' SetProxy 内部会 Reset() 掉旧的 handler。空字符串表示清除代理（直连）。
            Dim proxy As String = Environment.GetEnvironmentVariable("HF_PROXY")

            If proxy Is Nothing Then
                proxy = DefaultProxy
            End If

            Call HttpClientFactory.SetProxy(proxy)
            Call DebugAudit.Mark("http proxy", If(proxy.Length = 0, "<none>", proxy))
            Call Console.WriteLine($"  proxy: {If(proxy.Length = 0, "<none>", proxy)}")

            Dim hub As New HuggingFaceHub()
            Dim files As HubFileInfo() = hub.ListFiles(repo, "main").ToArray()

            Call DebugAudit.Test(files.Length > 0, $"tree API should list '{repo}'")
            Call Console.WriteLine($"  {files.Count(Function(f) f.IsFile)} file(s) in {repo}")

            For Each info As HubFileInfo In files.Where(Function(f) f.IsFile)
                Call Console.WriteLine($"    {info.path,-48}{info.size,12} B")
            Next

            ' 只下载构建本地模型目录所需的文件；deny 掉不需要的格式
            Dim downloaded As String() = hub.DownloadSnapshot(
                repo, "main", target,
                allowPatterns:={"*.json", "tokenizer*", "*.safetensors", "*.bin"},
                denyPatterns:={"*.onnx"})

            Call DebugAudit.Test(downloaded.Length > 0, "snapshot should download at least one file")
            Call DebugAudit.Test(downloaded.All(Function(p) File.Exists(p)), "every returned path should exist")

            ' 远程 header：两次 Range 请求，不下载权重
            Dim shard As HubFileInfo = files.FirstOrDefault(
                Function(f) f.IsFile AndAlso f.path.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase))

            If shard IsNot Nothing Then
                Dim header As SafeTensorHeader = hub.ReadSafeTensorHeader(repo, shard.path)

                Call DebugAudit.Test(header.Tensors.Count > 0, "remote header should list tensors")
                Call Console.WriteLine($"  {shard.path}: {header.Tensors.Count} tensor(s)")

                Dim sample As SafeTensorTensorInfo = header.Tensors.Values.First()

                Call Console.WriteLine($"    {sample.Name} {SafeTensorTypes.Name(sample.DType)} " &
                                       $"[{String.Join(", ", sample.Shape)}]")
                Call DebugAudit.Mark("remote header", $"{header.Tensors.Count} tensors")
            End If

            ' 打开下载后的目录并按需读取少量权重
            Dim store As ModelWeightStore = ModelWeightStore.Open(target)

            Call DebugAudit.Test(store.WeightNames().Length > 0, "downloaded directory should expose weights")

            Dim names As String() = store.WeightNames().Take(3).ToArray()
            Dim weights As HuggingFaceWeightSet = store.LoadWeights(names)

            Call DebugAudit.AreEqual(names.Length, weights.Count,
                                     "every requested weight should be loaded")

            For Each name As String In weights.Names
                Dim tensor = weights.GetTensor(name)

                Call Console.WriteLine($"    {name,-48}[{String.Join(", ", tensor.Shape)}] " &
                                       $"{weights.GetEntry(name).DType}")
            Next

            Call DebugAudit.Mark("[hub] snapshot", $"{downloaded.Length} files, {store.Format}, {names.Length} tensors")

        Catch ex As Exception
            Call DebugAudit.Test(False, $"hub demo threw {ex.GetType().Name}: {ex.Message}")
            Call Console.WriteLine($"  [fail] {ex.Message}")
        Finally
            Try
                If Directory.Exists(target) Then
                    Call Directory.Delete(target, recursive:=True)
                End If
            Catch
                ' 清理失败不影响审计结果
            End Try
        End Try

        Dim report As String = Path.Combine(AppContext.BaseDirectory, "hub-download-report.json")

        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Environment.ExitCode = If(DebugAudit.FailureCount = 0, 0, 1)
    End Sub

End Module
