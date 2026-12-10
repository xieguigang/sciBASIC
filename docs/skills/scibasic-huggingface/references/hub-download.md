# Hub Client: Download, Cache, Remote Header

Source: `Hub/HuggingFaceHub.vb`, `Hub/HubFileInfo.vb`. Namespace `Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Hub`.

`HuggingFaceHub` is a **read-only** client for `https://huggingface.co` (`HuggingFaceHub.HubBase`). It lists repository trees, downloads files/snapshots into a cache directory, and reads a remote safetensors header without downloading weights. It never uploads and never executes repository code.

## Construction

```vbnet
Dim hub As New HuggingFaceHub()                              ' token from HF_TOKEN, cache from HF_HOME / LocalAppData
Dim hub2 As New HuggingFaceHub(token:="hf_xxx", cacheRoot:="D:\hf-cache")
```

| Setting | Resolution |
|---|---|
| token | constructor argument, otherwise environment variable `HF_TOKEN`; sent as `Authorization: Bearer <token>` |
| cache root | constructor argument, otherwise `%HF_HOME%\hub`, otherwise `%LOCALAPPDATA%\huggingface\hub` |
| `CacheRoot` | read-only property exposing the resolved cache root |

`CacheDirectory(repoId, revision)` returns `<cacheRoot>\models--owner--name\snapshots\<revision>`, with invalid file-name characters in the revision replaced by `_`. This mirrors the Python `hf_hub_download` cache layout, so an existing Python cache is reused as-is.

## Listing Files

```vbnet
Dim files As HubFileInfo() = hub.ListFiles("prajjwal1/bert-tiny", "main").ToArray()

For Each info As HubFileInfo In files
    If info.IsFile Then
        Call Console.WriteLine($"{info.path}  {info.size} bytes")
    End If
Next
```

- Endpoint: `/api/models/{repoId}/tree/{revision}?recursive=true`, following `Link: <...>; rel="next"` pagination until exhausted.
- `repoId` must contain `/` and must not contain `..` (`ArgumentException` otherwise).
- `HttpRequestException` and `TaskCanceledException` are wrapped into `IOException`.
- Directory entries are returned too — always filter on `HubFileInfo.IsFile`.

`HubFileInfo` fields: `path`, `type` (`"file"` / `"directory"`), `size` (bytes), `oid` (git blob SHA-1 for ordinary files), `lfs` (`HubLfsInfo` or `Nothing`), `IsFile`. `HubLfsInfo` carries `oid` (SHA-256 of the LFS object), `size` and `pointer_size`.

## Downloading One File

```vbnet
Dim local As String = hub.DownloadFile("prajjwal1/bert-tiny", "config.json")
Dim shard As String = hub.DownloadFile(repoId, "model-00001-of-00002.safetensors",
                                       revision:="8f2a...c1", targetDir:="D:\models\bert-tiny")
```

Semantics:

1. `FindFile` walks `ListFiles` to locate the entry — **the whole tree is listed on every call**.
2. Missing entry or a directory → `FileNotFoundException`.
3. Cache hit: the local file exists, its length equals `info.size`, and the hash verifies → returns immediately.
4. Otherwise streams `GET /{repoId}/resolve/{revision}/{path}` into `<local>.part`.
5. Written bytes must equal `info.size` (when known), otherwise `IOException`.
6. Hash check: LFS files use SHA-256 vs `lfs.oid`; ordinary files use the **git blob** hash `SHA1("blob <byteCount>\0" + content)` vs `oid` — not a plain file SHA-1.
7. `File.Move(part, local, overwrite:=True)`; the return value is the local path.
8. On HTTP/timeout failure the `.part` is deleted and `IOException` is thrown. There is **no resume**: a retry starts at zero.

`targetDir` switches the destination away from the cache; nested repository paths are recreated underneath it, and paths that are rooted or contain `..` are rejected.

## Downloading a Snapshot

```vbnet
Dim paths As String() = hub.DownloadSnapshot(
    "prajjwal1/bert-tiny", "main", "D:\models\bert-tiny",
    allowPatterns:={"*.json", "tokenizer*", "*.safetensors"},
    denyPatterns:={"*.bin"})
```

- `revision` and `targetDir` are required (no defaults); `targetDir` must not be empty.
- Lists the tree **once**, then downloads every matching file entry.
- Pattern matching is a full-string regex built from the glob: `*` → `.*`, `?` → `.`, case-insensitive. `allowPatterns` empty/`Nothing` means "everything"; `denyPatterns` is applied after `allowPatterns`.
- Returns the downloaded local paths.
- This is the right API for "mirror a repository" and for multi-file downloads; `DownloadFile` per file re-lists the tree each time.

Patterns worth reusing:

| Goal | `allowPatterns` |
|---|---|
| Config + tokenizer only | `{"*.json", "tokenizer*"}` |
| Everything needed for `FromDirectory` | `{"*.json", "tokenizer*", "*.safetensors", "*.bin", "*.onnx"}` |
| One safetensors shard set | `{"*.safetensors", "*.json"}` |
| Skip pickle weights | allow `{"*.safetensors", "*.json"}`, deny `{"*.bin"}` |

## Reading a Remote safetensors Header

```vbnet
Dim header As SafeTensorHeader = hub.ReadSafeTensorHeader(repoId, "model.safetensors")
Dim count As Integer = header.Tensors.Count

For Each item As SafeTensorTensorInfo In header.Tensors.Values
    Call Console.WriteLine($"{item.Name} {SafeTensorTypes.Name(item.DType)} [{String.Join(", ", item.Shape)}]")
Next
```

Two HTTP Range requests: bytes `0..7` for the header length, then the header JSON itself. No weight bytes are transferred, so this is the cheap way to learn parameter names, dtypes and shapes of a remote checkpoint.

Caveat: the code does not assert a `206 Partial Content` status. A server that ignores `Range` and replies `200` makes the second request pull the whole file into memory.

## HTTP Behaviour (proxy, UA, timeout)

`HuggingFaceHub` does not create its own `HttpClient`; every request goes through the shared `HttpClientFactory.Client` from `Microsoft.VisualBasic.Net.Http`. Configure the proxy **once, before the first Hub call**:

```vbnet
Imports Microsoft.VisualBasic.Net.Http

' 本地代理（Clash / V2Ray 默认混合端口）；必须在第一次 HTTP 请求之前调用
Call HttpClientFactory.SetProxy("http://127.0.0.1:10809")

Dim hub As New HuggingFaceHub()
Dim files = hub.ListFiles("hf-internal-testing/tiny-random-bert").ToArray()
```

Ordering matters: `Client` is created lazily on first use and cached in a module-level field. `SetProxy(url)` assigns `Proxy` and calls `Reset()`, which disposes the cached client so the next request picks up the new handler. Setting `HttpClientFactory.Proxy` / `UserAgent` directly does **not** take effect until you call `Reset()` yourself:

```vbnet
HttpClientFactory.UserAgent = "MyApp/1.0"
Call HttpClientFactory.Reset()
```

Semantics:

- `SetProxy("http://127.0.0.1:10809")` → all Hub (and any other framework HTTP) traffic uses that proxy.
- `SetProxy("")` or `SetProxy(Nothing)` → clears the proxy and falls back to the system default (usually a direct connection).
- The proxy is process-wide because the client is shared; other sciBASIC# HTTP code in the same process is affected too.
- `HuggingFaceHub` never reads `HTTP_PROXY` / `HTTPS_PROXY` / `HF_PROXY`. `HF_PROXY` is only a convention used by the sample asset and `test\Program.vb`, which translate it into `SetProxy`:

```vbnet
Dim proxy As String = Environment.GetEnvironmentVariable("HF_PROXY")

If proxy Is Nothing Then
    proxy = "http://127.0.0.1:10809"     ' 本机默认值；HF_PROXY 设为空字符串表示直连
End If

Call HttpClientFactory.SetProxy(proxy)
```

Other client settings:

- The client timeout is **30 minutes** (`HttpClient.Timeout`), shared by every request in the process.
- Downloads use `HttpCompletionOption.ResponseHeadersRead` and an 80 KB copy buffer.
- Server certificate validation is always accepted by this shared client; the Hub client relies on HTTPS plus the size/hash checks instead.
- The user agent defaults to a `GCModeller/HttpClient` string; some mirrors reject unknown agents, so set your own when needed.

### Verifying the proxy before running code

```bash
# should print a JSON array of file entries
curl -s -x http://127.0.0.1:10809 "https://huggingface.co/api/models/hf-internal-testing/tiny-random-bert/tree/main?recursive=true" | head -c 200
```

- `000` / connection refused → nothing is listening on that port, or the port is a SOCKS-only endpoint (`SetProxy` uses `System.Net.WebProxy`, which speaks HTTP proxies only — point it at the HTTP port such as `10809`).
- `407` → the proxy requires authentication; use `http://user:pass@host:port`.
- `200` → the proxy path works, and `HuggingFaceHub` will use the same route once `SetProxy` has been called.

## Limits and Safety

- Read-only: no upload, no delete, no branch creation.
- Repository code is never executed — no `modeling.py` / `configuration.py` path exists, so `trust_remote_code` has no analogue.
- No retry policy, no concurrency limit, no resume, no ETag revalidation; caching is purely path + size + hash.
- Treat the cache as immutable: writing into `CacheDirectory` breaks later hash checks for every consumer sharing `HF_HOME`.
- `ListFiles` paging depends on the `Link` header; an intermediate proxy that strips it silently truncates the listing.

## Common Recipes

```vbnet
' 1) Cache a model without opening it
Dim hub As New HuggingFaceHub()
Call hub.DownloadSnapshot(repoId, revision, hub.CacheDirectory(repoId, revision),
                          {"*.json", "tokenizer*", "*.safetensors"})

' 2) Check whether a repository ships safetensors before downloading weights
Dim hasSafe As Boolean = hub.ListFiles(repoId).
    Any(Function(f) f.IsFile AndAlso f.path.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase))

' 3) Download into a normal project folder instead of the cache
Dim files = hub.DownloadSnapshot(repoId, "main", "D:\models\my-model", {"*.json", "tokenizer*", "*.safetensors"})

' 4) Estimate download size before starting
Dim total As Long = hub.ListFiles(repoId).
    Where(Function(f) f.IsFile AndAlso f.path.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase)).
    Sum(Function(f) f.size)
```
