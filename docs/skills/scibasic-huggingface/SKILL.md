---
name: scibasic-huggingface
description: Download, cache, inspect and load Hugging Face model repositories in the sciBASIC# / GCModeller VB.NET ecosystem with HuggingFace.vbproj (Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace). This skill should be used when a task involves the read-only Hub client (HuggingFaceHub.ListFiles / DownloadFile / DownloadSnapshot, HF_TOKEN, HF_HOME cache, proxy), safetensors header/file reading and writing (SafeTensorFile, SafeTensorHeader, SafeTensorDType, HuggingFaceWeightSet), sharded weight indexes (WeightIndex, model.safetensors.index.json), legacy pytorch_model.bin and ONNX initializer adapters (ModelWeightStore, PytorchWeightAdapter, OnnxWeightAdapter), or the HuggingFaceModel facade that loads config.json, generation_config.json, tokenizer.json and model weights from a local directory or straight from the Hub. Trigger on Imports ...DataStorage.HuggingFace, HuggingFace.vbproj, HuggingFaceAudits.vbproj, or calls to FromHub / FromDirectory / LoadWeights / DownloadSnapshot in .vb files.
---

# sciBASIC# Hugging Face Model IO

## Overview

`Data_science/MachineLearning/HuggingFace/HuggingFace.vbproj` (`g:\GCModeller\src\runtime\sciBASIC#\Data_science\MachineLearning\HuggingFace\`), root namespace `Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace`, targets `net10.0` and references `Core.vbproj`, `binarydata-netcore5.vbproj`, `TensorFlow.vbproj`, `PyTorch.vbproj`, `ONNX.vbproj` and `NLP.NET.vbproj`.

It is a **model repository IO layer**, not an inference engine. Three layers:

| Layer | Types | Responsibility |
|---|---|---|
| Hub client (network) | `Hub.HuggingFaceHub`, `Hub.HubFileInfo`, `Hub.HubLfsInfo` | list repository files, download files or whole snapshots into a cache, read a remote safetensors header over HTTP Range |
| Weight files (disk) | `SafeTensors.SafeTensorFile` / `SafeTensorHeader` / `SafeTensorDType` / `HuggingFaceWeightSet`, `Weights.WeightIndex`, `Weights.ModelWeightStore`, `Weights.PytorchWeightAdapter`, `Weights.OnnxWeightAdapter` | read/write `.safetensors`, shard indexes, legacy `.bin`, ONNX initializers behind one weight set |
| Model facade | `HuggingFaceModel`, `Metadata.ModelMetadata` / `ModelConfig` / `GenerationConfig` | open a model directory (or download then open) and expose config, weights and tokenizer |

Weights are always represented as `SafeTensors.HuggingFaceWeightSet`: the authoritative raw little-endian bytes plus a lazily cached `Microsoft.VisualBasic.MachineLearning.TensorFlow.Tensor` (double precision) view. `HuggingFaceModel.LoadTokenizer` delegates to `Microsoft.VisualBasic.Data.NLP.ChineseTokenizer.HuggingFace.HuggingFaceTokenizer` from `NLP.NET.vbproj`.

What it deliberately does not do: no inference, no upload, no `trust_remote_code` equivalent (repository Python is never executed), no download resume, no memory-mapped tensors (weights are read into memory per tensor), no GGUF/TF/Flax readers.

## Choosing an Entry Point (Decision Tree)

1. **Fetch a whole model and start reading weights?** → `HuggingFaceModel.FromHub(repoId, revision, token, cacheRoot, localDir)`. See `references/hub-download.md`.
2. **Fetch selected files only (config + tokenizer, or a single shard)?** → `New HuggingFaceHub(...)` + `DownloadSnapshot(repoId, revision, targetDir, allowPatterns, denyPatterns)` or `DownloadFile`. See `references/hub-download.md`.
3. **Inspect a repository before downloading (file list, sizes, parameter names)?** → `ListFiles` and `ReadSafeTensorHeader`. See `references/hub-download.md`.
4. **Open an already local model directory?** → `HuggingFaceModel.FromDirectory(dir)` (never touches the network). See `references/model-directory.md`.
5. **Only weights, no metadata/tokenizer?** → `ModelWeightStore.Open(dir)` + `WeightNames()` + `LoadWeights(names)`. See `references/model-directory.md`.
6. **A single `.safetensors` file, or just its header?** → `SafeTensorFile.Load(path[, names])` / `LoadHeader(path)`. See `references/safetensors.md`.
7. **Only `config.json` / `generation_config.json`?** → `ModelMetadata.Load(dir)` or `ReadRawConfig(dir)` for unknown fields. See `references/model-directory.md`.
8. **Convert or re-shard weights (`bin` → `safetensors`, `safetensors` → ONNX)?** → `ModelWeightStore.SaveWeights(weights, dir, format, maxShardSize)` or `WeightIndex.WriteShards`. See `references/model-directory.md`.
9. **Text → token ids?** → `model.LoadTokenizer()` then `EncodeToIds` / `Decode`.

## Project Setup

```xml
<ProjectReference Include="..\..\runtime\sciBASIC#\Data_science\MachineLearning\HuggingFace\HuggingFace.vbproj" />
```

The test project `test\HuggingFaceAudits.vbproj` is a console `Exe` that additionally references `Core.vbproj`, `PyTorch.vbproj` and `TensorFlow.vbproj` because it touches `PtDataType`, `PtElementType` and `Tensor` directly. Do the same when the code uses those types.

```vbnet
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Hub
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Metadata
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Weights
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT          ' PtDataType / PtElementType
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow          ' Tensor
Imports Microsoft.VisualBasic.Net.Http                            ' HttpClientFactory (proxy)
```

Hub traffic goes through the shared `HttpClientFactory.Client`, so a local proxy is configured once, before the first request:

```vbnet
' Clash / V2Ray style local proxy. Must run before the first Hub call:
' HttpClientFactory.Client is lazily created and cached; SetProxy() resets it.
Call HttpClientFactory.SetProxy("http://127.0.0.1:10809")

Dim model = HuggingFaceModel.FromHub("hf-internal-testing/tiny-random-bert")
```

`HuggingFaceHub` itself never reads proxy environment variables — only the sample code and the audit harness translate `HF_PROXY` into `SetProxy`. Pass an empty string to `SetProxy` to fall back to the system default (direct connection).

## Quick Start: Download a Model, Then Read Weights

```vbnet
Dim model As HuggingFaceModel = HuggingFaceModel.FromHub("prajjwal1/bert-tiny", revision:="main")

Dim config = model.Metadata.Config
Call Console.WriteLine($"{config.model_type}, hidden={config.hidden_size}, layers={config.num_hidden_layers}")

Dim names As String() = model.Weights.WeightNames()
Dim weights As HuggingFaceWeightSet = model.LoadWeights(names.Take(3))

For Each name As String In weights.Names
    Dim tensor As Tensor = weights.GetTensor(name)

    Call Console.WriteLine($"{name} [{String.Join(", ", tensor.Shape)}] {weights.GetEntry(name).DType}")
Next
```

`FromHub` downloads into the Hub cache (`HF_HOME\hub` or `%LOCALAPPDATA%\huggingface\hub`) using `CacheDirectory(repoId, revision)`, or into `localDir` when supplied, then behaves exactly like `FromDirectory`.

## Quick Start: Open a Local Model Directory

```vbnet
Dim model As HuggingFaceModel = HuggingFaceModel.FromDirectory("D:\models\bert-tiny")

Call Console.WriteLine(model.Weights.Format)          ' SafeTensors / PyTorch / ONNX
Call Console.WriteLine(model.Weights.HasIndex)        ' sharded via index.json
Call Console.WriteLine(String.Join(", ", model.Weights.ShardFiles))

Dim raw = ModelMetadata.ReadRawConfig("D:\models\bert-tiny")   ' unknown fields

Dim all As HuggingFaceWeightSet = model.LoadWeights()          ' every parameter
Dim one As Tensor = all.GetTensor("bert.embeddings.word_embeddings.weight")
```

`FromDirectory` requires at least one discoverable weight file; a config-only directory must be read with `ModelMetadata.Load`.

## Core Concepts

**A repository is a directory.** `config.json` defines the architecture, weights define the values, `tokenizer.json` defines text → ids. The facade exposes all three; each can also be used alone.

**Weight discovery order** (`ModelWeightStore.Open`, non-recursive): `model.safetensors.index.json` → `model.safetensors` → any `*.safetensors` → `pytorch_model.bin.index.json` → `pytorch_model.bin` → any `*.bin` → `model.onnx` → any `*.onnx` → `FileNotFoundException`. safetensors therefore wins whenever both formats exist. Nested folders such as `onnx/model.onnx` must be opened as their own root.

**One weight set, two views.** `HuggingFaceWeightSet` stores `SafeTensorEntry` objects with `Name`, `DType` (`SafeTensorDType`), `Shape`, `ByteLength` and `RawBytes`. `GetTensor(name)` decodes to `Tensor` on first use and caches it; `GetRawBytes(name)` is what gets written back.

**Sharding.** Multi-file checkpoints use `model-00001-of-0000N.safetensors` plus `model.safetensors.index.json` (`metadata.total_size` + `weight_map`). `WeightIndex` reads/writes that file; `LoadWeights` groups requested names by shard so only the needed files are opened.

**dtype coverage.** `SafeTensorDType` = `BOOL, U8, I8, I16, I32, I64, F16, BF16, F32, F64`; conversion to/from `PtElementType` and ONNX `TensorDataType` lives in `SafeTensorTypes`, and the actual byte codec is reused from `PtDataType` (see the `scibasic-pytorch` skill).

## Pitfalls

- **`DownloadFile(repoId, path)` lists the whole repository tree on every call** (`FindFile` → `ListFiles`). Downloading N files that way costs N tree listings; use `DownloadSnapshot` (lists once) or `FromHub` instead.
- **`DownloadSnapshot` has no default revision** and requires an explicit `targetDir`; it returns the downloaded local paths.
- **No resume support.** Every download streams into `<file>.part`, checks size and hash, then atomically renames. A failure deletes the `.part` and rethrows `IOException`; a retry starts from zero.
- **Two different hash algorithms.** LFS entries verify SHA-256 against `lfs.oid`; ordinary files verify the **git blob** SHA-1 (`SHA1("blob <len>\0" + content)`), not the plain file SHA-1. A cache hit also requires the byte size to match.
- **`ReadSafeTensorHeader` assumes HTTP Range support** (two requests: 8 bytes, then the header). Against a server that ignores `Range` and answers `200`, the response body is the entire file.
- **Configure the proxy before the first Hub call.** `HttpClientFactory.Client` is created lazily and cached; `SetProxy(url)` rebuilds it, but changing `Proxy` / `UserAgent` properties directly does nothing until `Reset()`. The library does not read `HTTP_PROXY` / `HF_PROXY` — call `SetProxy` yourself (the sample code defaults to `http://127.0.0.1:10809`).
- **`FromHub` downloads `*.json`, `tokenizer*`, `*.safetensors`, `*.bin` and `*.onnx`** — including duplicate formats and every shard. Use the Hub client directly when only part of a large repo is needed.
- **Cache is shared and must not be mutated.** `CacheDirectory` is `models--owner--name/snapshots/<revision>`; editing files there corrupts the cache for later loads.
- **Missing names behave differently per format:** `LoadWeights` on safetensors throws `KeyNotFoundException`, while the `.bin` / `.onnx` paths silently skip names they do not find. Compare `weights.Count` with the requested count.
- **`WeightNames()` on `.bin` / `.onnx` loads the entire file** just to list names; on safetensors it reads only the header.
- **`SafeTensorFile.Load` needs a seekable stream** and holds one `Byte()` per tensor; a single tensor cannot exceed `Integer.MaxValue` bytes (2 GB).
- **`GetTensor` is a cached view, not a live handle.** After mutating the tensor call `HuggingFaceWeightSet.UpdateFromTensor(name)`, otherwise the file is written from the old bytes.
- **F16/BF16 are promoted to double** in the tensor view and re-quantized on write; BOOL/U8/I8 stay 1 byte per element.
- **`SafeTensorHeader` enforces a contiguous, aligned data region** (no gaps, offsets multiple of the element size, `finish - start = elementCount * elementSize`). Hand-built headers that violate this throw `InvalidDataException`.
- **The `.bin` adapter reads modern zip archives only** (`PtFile`). A pre-1.6 legacy `torch.save` file needs `PtLegacyFile` from `PyTorch.vbproj`.
- **Pickle risk is real.** `pytorch_model.bin` executes serialization instructions on load; only read trusted files, and prefer safetensors.
- **ONNX external data is unsupported** (`DataLocation.External` throws `NotSupportedException`); only graph initializers are read.
- **Writing a single shard deletes any stale `*.index.json`**, and `maxShardSize` defaults to `ModelWeightStore.DefaultMaxShardSize` (5 GB).
- **`HuggingFaceModel.Save` rewrites `config.json` from the typed DTO**, so fields the DTO does not model (`future_field`, `auto_map`, quantisation blocks) are lost. Copy the original `config.json` when the target must stay byte-faithful.
- **Scalars use an empty shape array** (`Shape = {}` → one element); do not assume `Shape.Length >= 1`.
- **`TensorFlow.Math` shadows `System.Math`** once the TensorFlow namespace is imported — use `Imports std = System.Math` and `std.Min` / `std.Abs` (same convention as the rest of the library).

## Development Workflow

1. Pick the layer with the decision tree; prefer `FromDirectory` for anything already on disk (it never opens a socket).
2. Pin `revision` to a commit hash for reproducible downloads; `"main"` moves.
3. Download with `allowPatterns` that include `*.json` and `tokenizer*` — weights alone cannot rebuild a working model directory.
4. Verify before parsing: `ListFiles` sizes, `ReadSafeTensorHeader` for parameter names/dtypes without downloading weights.
5. Open the model, print `Weights.Format`, `HasIndex`, `ShardFiles`, `WeightNames()` and `Metadata.Config` to confirm the layout.
6. Load only the parameters you need (`LoadWeights(names)`), then `GetTensor` for numerics or `GetRawBytes` for byte-exact copies.
7. Persist conversions with `HuggingFaceModel.Save(dir, format, maxShardSize, saveTokenizer)` and reopen the result to prove the round-trip.
8. Cover it with the `DebugAudit` audit harness described in `references/testing-and-audit.md`; keep Hub access behind an environment-variable switch so the suite runs offline.

## Resources

### references/

| File | Contents |
|---|---|
| `hub-download.md` | `HuggingFaceHub` construction (token, cache root), `ListFiles` pagination, `DownloadFile` / `DownloadSnapshot` semantics, glob patterns, size + hash verification, `.part` behaviour, `CacheDirectory`, `ReadSafeTensorHeader`, proxy/UA/timeout, `HubFileInfo` fields, security and limits. |
| `safetensors.md` | File layout, `SafeTensorDType` ↔ `PtElementType` ↔ ONNX mapping, `SafeTensorHeader` / `SafeTensorTensorInfo` validation rules, `SafeTensorFile` load/save/partial load, `HuggingFaceWeightSet` and `SafeTensorEntry` API, byte/tensor round-trip, ordering and alignment on write. |
| `model-directory.md` | `ModelWeightStore` discovery order and format detection, `WeightIndex` read/write and `WriteShards` naming, `.bin` and ONNX adapters, `HuggingFaceModel` facade (`FromDirectory`, `FromHub`, `LoadWeights`, `LoadTokenizer`, `Save`), `ModelMetadata` / `ModelConfig` / `GenerationConfig`. |
| `testing-and-audit.md` | `DebugAudit` audit runner used by `test\Program.vb`, fixture construction for every weight format, `HF_TEST_*` / `HF_PROXY` environment switches, offline skip pattern, expected failure assertions. |

### assets/

| Path | Contents |
|---|---|
| `hub-download.vb` | Console demo: configure the proxy (`HF_PROXY`, default `http://127.0.0.1:10809`), list a repository, download config/tokenizer/weights by pattern, print cache paths and sizes, read a remote safetensors header, load a few weights. Network access is behind `HF_DEMO_REPO`. |
| `load-model.vb` | Offline demo: build a fixture model directory, write sharded safetensors + config, reopen through `HuggingFaceModel`, read metadata/weights/tensors, copy the model with `Save`. |
| `convert-weights.vb` | Format conversion: read `pytorch_model.bin`, rewrite as sharded safetensors, then export the same weights into an ONNX initializer file. |

Read a reference file only when its topic is needed; do not load all references up front.
