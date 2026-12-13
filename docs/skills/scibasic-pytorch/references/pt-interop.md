# .pt Interop: state_dict, PtFile, PtLegacyFile

Source: `PT/PtFile.vb`, `PT/PtStateDict.vb`, `PT/PtDataType.vb`, `PT/PtLegacyFile.vb`, `PT/PtLoadReport.vb`, `PT/PtPickler.vb`, `PT/PtPickleFactory.vb`, `PT/PtStorage.vb`. Namespace `Microsoft.VisualBasic.MachineLearning.PyTorch.PT`.

## Archive Layout (zip, torch >= 1.6)

```
model.pt  (zip, entries stored uncompressed like torch.save)
├── <prefix>/data.pkl     pickle stream: name -> _rebuild_tensor_v2(storage, offset, size, stride, ...)
├── <prefix>/data/0       raw little-endian bytes of storage 0
├── <prefix>/data/1       ...
└── <prefix>/version      ASCII "3"
```

The prefix is derived from the file name at write time (`model.pt` → `model/`) and rediscovered on read from the entry ending in `data.pkl`, so `degree.pt`, `model_KcatNet.pt` and `archive/` prefixed files all load. Nested dictionaries are flattened into dotted keys; list items become `name[i]`.

## `PtElementType` (on-disk dtype)

| Enum | dtype token | legacy storage name | bytes |
|---|---|---|---|
| `Float32 = 0` | `torch.float32` | `torch.FloatStorage` | 4 |
| `Float64 = 1` | `torch.float64` | `torch.DoubleStorage` | 8 |
| `Float16 = 2` | `torch.float16` | `torch.HalfStorage` | 2 |
| `BFloat16 = 3` | `torch.bfloat16` | `torch.BFloat16Storage` | 2 |
| `Int64 = 4` | `torch.int64` | `torch.LongStorage` | 8 |
| `Int32 = 5` | `torch.int32` | `torch.IntStorage` | 4 |
| `Int16 = 6` | `torch.int16` | `torch.ShortStorage` | 2 |
| `Int8 = 7` | `torch.int8` | `torch.CharStorage` | 1 |
| `UInt8 = 8` | `torch.uint8` | `torch.ByteStorage` | 1 |
| `Bool = 9` | `torch.bool` | `torch.BoolStorage` | 1 |

`PtDataType` converts both directions: `ElementSize`, `DTypeName`, `StorageName`, `Parse` / `TryParse`, `Decode(bytes, offset, count, type)`, `Encode(values, type)` and the in-place `Encode(values, bytes, offset, type)` overload, plus `HalfToSingle`, `HalfToDouble`, `BFloat16ToDouble`, `DoubleToHalf`, `DoubleToBFloat16`, `Describe`. Little-endian input is handled on either platform. In-memory values are always `Double`.

## `PtStateDict`

Ordered name → tensor map that also preserves per-entry dtype and `requires_grad`.

| Member | Notes |
|---|---|
| `Item(name)`, `GetTensor(name)`, `TryGetTensor(name, ByRef value)` | tensor access; missing name throws `KeyNotFoundException` |
| `GetEntry(name)`, `TryGetEntry(name, ByRef entry)` | full `PtTensorEntry` |
| `Count`, `Entries`, `Names`, `ElementTypes` | enumeration in insertion order |
| `ContainsKey(name)` | ordinal comparison |
| `Add(name, value, elementType, requiresGrad:=False)` | replaces same-named entries in place |
| `Remove(name)` | `Function As Boolean`; rebuilds the index |
| `AsTensors()` | `Dictionary(Of String, Tensor)` |
| `FromTensors(tensors, elementType:=Float32)` | shared helper / `Shared` factory |
| `Save(path)` | delegates to `PtFile.Save` |
| `Summary()` | counts by dtype and total values, for logs |

`PtTensorEntry`: `Name`, `Value As Tensor`, `ElementType`, `RequiresGrad`, `Shape` (read-only, from `Value`).

## `PtFile`

| Member | Notes |
|---|---|
| `SerializationVersion = "3"`, `DefaultArchiveName = "archive"` | constants |
| `Load(path)` | `Dictionary(Of String, Tensor)` shortcut |
| `LoadStateDict(path)` | throws `FileNotFoundException` / `InvalidDataException` |
| `LoadStateDict(stream)` | stream must be readable and seekable; left open |
| `ReadInfo(path)` | `PtArchiveInfo` without unpickling the payload |
| `Save(path, tensors As IDictionary(Of String, Tensor), elementType:=Float32)` | uniform dtype |
| `Save(path, state As PtStateDict)` | per-entry dtype; creates the parent directory |
| `SaveToStream(stream, state, archiveName:="archive", legacyStorageNames:=False)` | `legacyStorageNames = True` writes `torch.FloatStorage` style names |

`PtArchiveInfo`: `FilePath`, `ArchiveName`, `Version`, `DataPklSize`, `StorageKeys` (numeric order), `EntryCount`, `StorageCount`.

Write path detail: entry `i` becomes storage key `i`, so each tensor gets its own storage — shared views and strides are **not** recreated. Backward compatibility with `legacyStorageNames` exists for older loaders only.

## Facade Methods

```vbnet
Call model.Save("model.pt")                    ' PtFile.Save(path, model.StateDict())
Call Torch.Save("model.pt", model)             ' same
Call Torch.Save("weights.pt", stateDict)       ' explicit PtStateDict

Dim state As PtStateDict = Torch.Load("model.pt")   ' PtFile.LoadStateDict
Dim dict As Dictionary(Of String, Tensor) = PtFile.Load("model.pt")
```

## Loading Checkpoints

Round-trip into a freshly constructed model with identical architecture:

```vbnet
Dim fresh As New Sequential(New Linear(4, 8), New ReLU(), New Linear(8, 2))
Dim report As PtLoadReport = fresh.LoadStateDict(Torch.Load("model.pt"))

If Not report.IsPerfectMatch Then
    Call Console.WriteLine(report.ToString())
End If
```

Relaxed loading (`strict:=False`) keeps whatever matches and reports:

```vbnet
Dim report = model.LoadStateDict(state, strict:=False)
' report.MissingKeys, report.UnexpectedKeys, report.LoadedCount, report.ExpectedCount, report.IsStrict
```

Transfer a single external weight into one layer:

```vbnet
Dim state = PtFile.LoadStateDict("external.pt")
Dim entry = state.Entries.First(Function(e) e.Value.Rank = 2)
Dim layer As New Linear(entry.Value.Shape(1), entry.Value.Shape(0), useBias:=False)
Dim subset As New PtStateDict()

Call subset.Add("weight", entry.Value, entry.ElementType, entry.RequiresGrad)
Call layer.LoadStateDict(subset)
```

Filtering by prefix (`If entry.Name.StartsWith("encoder.")`) is the usual way to assemble a partial `PtStateDict` from a large checkpoint; strip the prefix before loading into the submodule, or load the parent module whose keys match.

## Legacy Archives (`torch < 1.6`)

`PtLegacyFile` reads the pre-1.6 layout (pickle stream followed by sequential storage blobs).

| Member | Notes |
|---|---|
| `DetectFormat(path)` / `DetectFormat(stream)` | `PtContainerFormat.Unknown / Zip / Legacy`; zip is detected by the `PK` magic |
| `LoadStateDict(path)` | auto-detects and dispatches to `PtFile` or the legacy reader |
| `LoadLegacyStateDict(path)` / `(stream, Optional source)` | forces the legacy layout |
| `LastStorageLayout` | `A`/`B`/`C`, diagnostic for which storage ordering the parser chose |

`PtFile.LoadStateDict` handles zip only; always use `PtLegacyFile.LoadStateDict` when the producing PyTorch version is unknown.

## Python Round-Trip Expectations

- Key names and shapes match `torch.nn` (`0.weight [out,in]`, `2.bias [out]`), so `torch.load("model.pt")` in Python yields a plain state dict with the same keys.
- Only state dicts (dict / `OrderedDict`, possibly nested) are supported: full module objects, TorchScript, safetensors, optimizer objects with non-tensor state and custom classes registered through `copyreg` are rejected or skipped.
- `Tensor` is double precision in memory; a value read from a `float32` entry and written back is unchanged, while double-precision weights trained in-process are quantized to `float32` on save (relative error ~1e-7), so compare round-trips with a `1E-06` tolerance rather than strict equality. `float16`/`bfloat16` round-trip lossily, and `int64` values above 2^53 lose precision.
- Scalars are stored as shape `{1}` on the framework side.
- Each tensor is written to its own storage, so tied weights / transposed views become independent tensors after reload.

## Reading a Checkpoint Without a Model

```vbnet
Dim info As PtArchiveInfo = PtFile.ReadInfo("model.pt")
Call Console.WriteLine(info.ToString())      ' archive/ : version=3, N storages, data.pkl=... bytes

Dim state = PtFile.LoadStateDict("model.pt")

For Each entry As PtTensorEntry In state.Entries
    Call Console.WriteLine($"{entry.Name} {String.Join(",", entry.Shape)} {PtDataType.DTypeName(entry.ElementType)}")
Next
```

Use this for quick inspection tasks (missing layers, dtype surprises, tensor counts) before writing loading code.
