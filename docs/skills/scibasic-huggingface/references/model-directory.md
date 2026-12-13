# Model Directory: Store, Index, Adapters, Facade

Source: `Weights/ModelWeightStore.vb`, `Weights/WeightIndex.vb`, `Weights/PytorchWeightAdapter.vb`, `Weights/OnnxWeightAdapter.vb`, `HuggingFaceModel.vb`, `Metadata/ModelConfig.vb`.

## `ModelWeightStore` — discover and load weights of a directory

`Public Enum WeightFormat`: `SafeTensors`, `PyTorch`, `ONNX`.

`Open(root)` throws `DirectoryNotFoundException` when the directory is missing and `FileNotFoundException` when no weight file matches. Discovery is **non-recursive** and uses this priority:

1. `model.safetensors.index.json` → `SafeTensors`, shards from the index
2. `model.safetensors` → `SafeTensors`, single file
3. `*.safetensors` (sorted ordinal) → `SafeTensors`
4. `pytorch_model.bin.index.json` → `PyTorch`, shards from the index
5. `pytorch_model.bin` → `PyTorch`, single file
6. `*.bin` (sorted) → `PyTorch`
7. `model.onnx` → `ONNX`
8. `*.onnx` (sorted) → `ONNX`
9. otherwise `FileNotFoundException`

Because safetensors is checked first, a repository shipping both `model.safetensors` and `pytorch_model.bin` resolves to safetensors. Files under `onnx/` or `tf_model/` are invisible — open that subdirectory as the root instead.

| Member | Notes |
|---|---|
| `Root`, `Format`, `ShardFiles` | `ShardFiles` returns a clone of the full paths |
| `HasIndex` | `True` when the store came from an index file |
| `WeightNames()` | indexed stores return `weight_map` keys; otherwise the header/whole file is inspected (`.bin`/`.onnx` load the entire file just to list names) |
| `LoadWeights(Optional names)` | `Nothing` = all parameters; empty enumeration = empty set |
| `SaveWeights(weights, format:=SafeTensors, maxShardSize:=5GB)` | instance overload writes into `Root` |
| `Shared SaveWeights(weights, root, format, maxShardSize)` | writes into any directory |

`LoadWeights` behaviour per format:

- **safetensors, single file** → `SafeTensorFile.Load(file, wanted)`; an unknown requested name throws `KeyNotFoundException`.
- **safetensors, indexed** → groups requested names by shard from `weight_map`, opening each shard once; an unknown name throws `KeyNotFoundException` from the index lookup.
- **PyTorch / ONNX** → loads every shard fully, then copies only the requested names; unknown names are **silently dropped**. Always compare `result.Count` with the number of names requested.

## `WeightIndex` — `*.index.json`

```json
{ "metadata": { "total_size": 28966928384 },
  "weight_map": { "lm_head.weight": "model-00006-of-00006.safetensors" } }
```

| Member | Notes |
|---|---|
| `TotalSize` | from `metadata.total_size` (0 when absent) |
| `WeightMap` | parameter → shard file name (ordinal) |
| `Load(path)` | validates that every shard name is relative and free of `..` |
| `Save(path)` | writes indented JSON with a UTF-8 (no BOM) encoding |
| `Resolve(name, root)` | full path of a parameter; missing name → `KeyNotFoundException` |
| `ShardFiles()` | distinct shard names, sorted |
| `Shared WriteShards(weights, root, baseName, extension, maxShardSize)` | splits and writes shards + index |

`WriteShards` details:

- Parameters are taken in `weights.Names` order (ordinal), grouped greedily up to `maxShardSize`; it is not size-optimal packing.
- Shard names: `stem-00001-of-0000N.ext`, or plain `baseName` when everything fits in one shard.
- The index file is `baseName & ".index.json"`; with a single shard it is **not** written and a stale one is deleted.
- `extension = "safetensors"` writes via `SafeTensorFile.Save(..., {"format": "pt"})`; any other extension goes through `PytorchWeightAdapter.Save`.
- Returns the index when there are 2+ shards, otherwise `Nothing`.
- Empty weight set → `InvalidDataException`; `maxShardSize <= 0` → `ArgumentOutOfRangeException`.

## `PytorchWeightAdapter` — legacy `pytorch_model.bin`

| Member | Notes |
|---|---|
| `Load(path)` / `Load(stream)` | `PtFile.LoadStateDict` (zip container), then re-encodes each tensor with its original `PtElementType` |
| `Save(path, weights)` | builds a `PtStateDict` with `SafeTensorTypes.ToPtType(entry.DType)` and writes via `PtFile.Save` |

- Reads modern zip archives only. A pre-1.6 legacy `torch.save` file must be read with `PtLegacyFile` from `PyTorch.vbproj`.
- pickle deserialization is not sandboxed: only load trusted `.bin` files.
- Storage sharing, strides and views are not preserved on write (values are exact).

## `OnnxWeightAdapter` — ONNX initializers

| Member | Notes |
|---|---|
| `Load(path)` | `OnnxModel.Load` → `FromModel` |
| `Load(stream, leaveOpen:=True)` | stream variant |
| `FromModel(model)` | extracts `model.Graph.Initializer` |
| `Save(path, weights)` | updates an existing model or creates a minimal one |

- `RawData` is used when present; otherwise typed fields (`FloatData`, `DoubleData`, `Int32Data`, `Int64Data`, `UInt64Data`) are decoded to double and re-encoded.
- `DataLocation.External` throws `NotSupportedException`; a shape with unknown dimensions throws `InvalidDataException`.
- `Save` on a non-existent path creates `IrVersion 8`, opset 13, graph name `"huggingface"`; existing initializers with the same name are replaced by `RawData` + `DataLocation.Embedded`. Only initializers are written — graph nodes, inputs and outputs are untouched.

## `HuggingFaceModel` — the facade

| Member | Notes |
|---|---|
| `Root` | model directory |
| `Metadata` | `ModelMetadata`, settable |
| `Weights` | `ModelWeightStore` |
| `Shared FromDirectory(dir)` | no network; requires the directory and at least one weight file |
| `Shared FromHub(repoId, revision:="main", token, cacheRoot, localDir)` | downloads then delegates to `FromDirectory` |
| `LoadTokenizer(Optional verbose:=False)` | requires `tokenizer.json`; caches the instance |
| `LoadWeights(Optional names)` | forwards to `Weights.LoadWeights` |
| `Save(directory, format:=SafeTensors, maxShardSize:=5GB, saveTokenizer:=False)` | metadata + weights + optional tokenizer copy |

`FromHub` uses `allowPatterns = {"*.json", "tokenizer*", "*.safetensors", "*.bin", "*.onnx"}`, so it pulls **every** matching file — including duplicate formats and all shards. It creates the target directory (cache path or `localDir`), calls `DownloadSnapshot`, then opens it locally. A repository with only GGUF/TF weights fails here with `FileNotFoundException`.

`Save` writes `config.json` / `generation_config.json` / `special_tokens_map.json` for the non-`Nothing` metadata entries, re-shards the weights through `ModelWeightStore.SaveWeights`, and with `saveTokenizer:=True` copies `tokenizer.json`, `tokenizer_config.json`, `special_tokens_map.json` and `added_tokens.json` when present.

`LoadTokenizer` returns `Microsoft.VisualBasic.Data.NLP.ChineseTokenizer.HuggingFace.HuggingFaceTokenizer` (from `NLP.NET.vbproj`): `ModelType`, `VocabSize`, `Config`, `BosToken` / `EosToken` / `PadToken`, `EncodeToIds(text)`, `Encode`, `Tokenize`, `Decode(ids)`, `TokenToId`, `IdToToken`. A directory without `tokenizer.json` throws `FileNotFoundException` — the SentencePiece-only layout (`tokenizer.model`) is not enough for this API.

## `ModelMetadata` and configs

```vbnet
Dim metadata As ModelMetadata = ModelMetadata.Load(root)

Dim config = metadata.Config                 ' Nothing when config.json is absent
Dim generation = metadata.Generation         ' Nothing when generation_config.json is absent
Dim special = metadata.SpecialTokens         ' Nothing when special_tokens_map.json is absent
```

`ModelConfig` fields: `model_type`, `architectures`, `hidden_size`, `num_hidden_layers`, `num_attention_heads`, `intermediate_size`, `vocab_size`, `torch_dtype`, `dtype`, `use_cache`, `bos_token_id`, `eos_token_id`, `pad_token_id`.

`GenerationConfig` fields: `bos_token_id`, `eos_token_id`, `pad_token_id`, `max_length`, `max_new_tokens`, `do_sample`, `temperature`, `top_p`, `top_k`, `repetition_penalty`.

- Unknown JSON fields are ignored by the DTO but preserved on disk; read them with `ModelMetadata.ReadRawConfig(root)` (throws `FileNotFoundException` when `config.json` is missing).
- `ModelMetadata.Save(root)` writes only non-`Nothing` sections, indented, UTF-8 without BOM, creating the directory when needed. Because it re-serializes the typed DTO, **unknown fields are dropped** by `HuggingFaceModel.Save`; copy `config.json` verbatim when that matters.
- `dtype` / `torch_dtype` are plain strings; the library never converts weights based on them — decide from `SafeTensorEntry.DType` instead.

## Recipes

```vbnet
' Weight inventory without decoding anything
Dim store = ModelWeightStore.Open("D:\models\llama")
Call Console.WriteLine($"{store.Format}, index={store.HasIndex}, {store.ShardFiles.Length} file(s)")

Dim names = store.WeightNames()
Call Console.WriteLine($"{names.Length} parameters, first: {names(0)}")

' One layer only
Dim layer = store.LoadWeights(names.Where(Function(n) n.Contains("layers.0.")))

' Convert a legacy checkpoint to sharded safetensors
Dim legacy = PytorchWeightAdapter.Load("D:\models\old\pytorch_model.bin")
Call ModelWeightStore.SaveWeights(legacy, "D:\models\converted", WeightFormat.SafeTensors,
                                  maxShardSize:=2L * 1024 * 1024 * 1024)

' Reopen and verify
Dim check = ModelWeightStore.Open("D:\models\converted")
Call Console.WriteLine($"{check.Format}, {check.ShardFiles.Length} shards, {check.WeightNames().Length} parameters")
```
