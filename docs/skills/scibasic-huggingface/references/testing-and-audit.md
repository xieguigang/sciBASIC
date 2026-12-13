# Testing and the Audit Harness

Repository rule: console-style test programs record results through `DebugAudit` and emit a report. Canonical implementation: `Microsoft.VisualBasic.Core/src/ApplicationServices/Debugger/DebugAudit.vb` (pixelArtist tree: `g:\pixelArtist\src\framework\Microsoft.VisualBasic.Core\src\ApplicationServices\Debugger\DebugAudit.vb`).

The Hugging Face project ships its own harness: `test\HuggingFaceAudits.vbproj` (console `Exe`, `RootNamespace` = `test`, entry point auto-detected from `Function Main() As Integer`) referencing `Core.vbproj`, `PyTorch.vbproj`, `TensorFlow.vbproj` and `HuggingFace.vbproj`. `HuggingFace.vbproj` excludes the folder with `<Compile Remove="test\**" />` plus the matching `EmbeddedResource` / `None` removals.

## Runner Shape

```vbnet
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
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Return DebugAudit.FailureCount
    End Function
End Module
```

The exit code is the failure count, the JSON report lands next to the executable, and a single `Try/Catch` around the suite turns an unexpected exception into one failing assertion instead of a crash.

## Coverage Map of the Reference Suite

| Suite | What it pins down |
|---|---|
| `TestSafeTensors` | round-trip of all 10 dtypes (bytes + decoded doubles), `__metadata__` preservation, partial load, corrupted remote header and malformed JSON rejected |
| `TestShards` | `WriteShards` with a 100-byte cap produces an index, `ModelWeightStore.Open` detects it, cross-shard `LoadWeights` |
| `TestPytorch` | `PytorchWeightAdapter.Save`/`Load` byte equality |
| `TestOnnx` | `OnnxWeightAdapter.Save`/`Load` on a non-existent path (minimal model) |
| `TestMetadata` | `config.json` / `generation_config.json` parsing, unknown fields kept by `ReadRawConfig`, `Save` writes back |
| `TestFacade` | `FromDirectory` weight count, metadata presence, missing `tokenizer.json` raises `FileNotFoundException` |
| `TestHub` | live listing/download/weight decoding, gated by environment variables |

## Hub Test Switches

| Variable | Effect |
|---|---|
| `HF_TEST_HUB` | must be `1` to run `TestHub`; otherwise the suite marks it skipped and returns |
| `HF_TEST_REPO` | repository id, default `prajjwal1/bert-tiny` |
| `HF_TEST_DOWNLOAD_WEIGHTS` | `1` also downloads `*.bin` / `*.safetensors` |
| `HF_TEST_ALL_FILES` | `1` downloads every file in the repository |
| `HF_TEST_LOAD_ALL` | `1` decodes all weights instead of the first three |
| `HF_TEST_TARGET_DIR` | download destination, default `<temp>\hub-snapshot` |
| `HF_TEST_TOKENIZER` | `1` also loads `tokenizer.json` and encodes a probe string |
| `HF_PROXY` | proxy URL applied through `HttpClientFactory.SetProxy` before any request, e.g. `http://127.0.0.1:10809`; empty means direct |

Offline skip pattern:

```vbnet
Private Sub TestHub(root As String)
    If Environment.GetEnvironmentVariable("HF_TEST_HUB") <> "1" Then
        Call DebugAudit.Mark("hub test skipped", "set HF_TEST_HUB=1 to enable")
        Return
    End If
    ...
End Sub
```

Keep network access behind such a switch: the suite must pass with no connectivity, and CI must not depend on Hub availability.

## Proxy for the Hub Suite

The suite applies the proxy at the top of `TestHub`, before `New HuggingFaceHub()` and before any `ListFiles` call — the shared client is cached after the first request:

```vbnet
Dim proxy As String = Environment.GetEnvironmentVariable("HF_PROXY")

If Not String.IsNullOrEmpty(proxy) Then
    Call HttpClientFactory.SetProxy(proxy)
    Call DebugAudit.Mark("http proxy", proxy)
End If
```

Run the live suite through a local proxy:

```bash
HF_TEST_HUB=1 \
HF_TEST_REPO=hf-internal-testing/tiny-random-bert \
HF_PROXY=http://127.0.0.1:10809 \
dotnet run --project Data_science/MachineLearning/HuggingFace/test/HuggingFaceAudits.vbproj
```

Check the route first; `200` means the proxy forwards to the Hub:

```bash
curl -s -o /dev/null -w "%{http_code}\n" -x http://127.0.0.1:10809 \
     https://huggingface.co/api/models/hf-internal-testing/tiny-random-bert
```

Notes:

- `SetProxy` is process-wide and also resets the client, so apply it once and before any other framework HTTP call.
- A `407` response means the proxy needs credentials (`http://user:pass@host:port`); `000` means nothing is listening on that port.
- `SetProxy` wraps the URL in `System.Net.WebProxy`, which only speaks HTTP(S) proxies. Point it at the HTTP port (e.g. `10809`) rather than a SOCKS-only port, or run an HTTP-to-SOCKS bridge.

## Fixtures

Build every format locally instead of downloading:

```vbnet
' safetensors: encode a known vector per dtype
Dim weights As New HuggingFaceWeightSet()

For Each dtype As SafeTensorDType In {SafeTensorDType.F16, SafeTensorDType.F32, SafeTensorDType.F64}
    Dim raw As Byte() = PtDataType.Encode(New Double() {1.5, -2.25}, SafeTensorTypes.ToPtType(dtype))
    Call weights.Add("w_" & SafeTensorTypes.Name(dtype), raw, dtype, 2)
Next

Call SafeTensorFile.Save(Path.Combine(root, "model.safetensors"), weights,
                         New Dictionary(Of String, String) From {{"format", "pt"}})

' force sharding with a tiny cap
Dim index = WeightIndex.WriteShards(weights, Path.Combine(root, "shards"), "model.safetensors", "safetensors", 100)

' metadata-only directory
Call File.WriteAllText(Path.Combine(folder, "config.json"),
                       "{""model_type"":""bert"",""hidden_size"":768,""future_field"":123}",
                       New UTF8Encoding(False))
```

Assertion helpers used by the suite:

```vbnet
Private Function BytesEqual(a As Byte(), b As Byte()) As Boolean
    If a Is Nothing OrElse b Is Nothing Then Return a Is b
    If a.Length <> b.Length Then Return False

    For i As Integer = 0 To a.Length - 1
        If a(i) <> b(i) Then Return False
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
```

## Assertion Strategy

- **Compare raw bytes for exactness** (`GetRawBytes`) — that is what gets written back.
- For `F16` / `BF16`, decoded doubles are rounded representations; compare decoded values with a tolerance instead of asserting exact equality with the original doubles.
- Assert `Count` explicitly after `LoadWeights` on `.bin` / `.onnx`, because missing names are silently skipped there while safetensors throws.
- Use `DebugAudit.Mark` with an area prefix (`safetensors`, `shards`, `onnx`, `hub`) so `captures` reads like a summary.
- Always delete the temporary model root in `Finally`; downloads into `CacheDirectory` are intentionally left in place.

## Running

```bash
dotnet run --project Data_science/MachineLearning/HuggingFace/test/HuggingFaceAudits.vbproj
```

Offline run is the default. To exercise the Hub client:

```bash
HF_TEST_HUB=1 HF_TEST_REPO=prajjwal1/bert-tiny dotnet run --project .../HuggingFaceAudits.vbproj
```
