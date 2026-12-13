# safetensors: Header, File, Weight Set

Source: `SafeTensors/SafeTensorHeader.vb`, `SafeTensors/SafeTensorFile.vb`, `SafeTensors/HuggingFaceWeightSet.vb`. Namespace `Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors`.

## File Layout

```
[8 bytes]  header length N  (little-endian UInt64)
[N bytes]  UTF-8 JSON header, space-padded so N is a multiple of 8
[rest]     raw tensor bytes, no gaps, offsets relative to the data region
```

Constants: `SafeTensorFile.HeaderLengthSize = 8`, `SafeTensorFile.MaxHeaderBytes = 100000000` (100 MB, the spec limit). A header length of `0` or above the limit is rejected.

Header JSON:

```json
{
  "__metadata__": { "format": "pt" },
  "h.10.ln_1.weight": { "dtype": "F32", "shape": [768], "data_offsets": [0, 3072] }
}
```

`SafeTensorHeader.MetadataKey` is `"__metadata__"`; every other key is a tensor. Metadata values must be JSON strings.

## dtypes

`SafeTensorDType` (numeric values follow the safetensors spec subset):

| Member | Bytes | `PtElementType` | ONNX `TensorDataType` |
|---|---|---|---|
| `BOOL` | 1 | `[Bool]` | `Bool` |
| `U8` | 1 | `UInt8` | `UInt8` |
| `I8` | 1 | `Int8` | `Int8` |
| `I16` | 2 | `Int16` | `Int16` |
| `I32` | 4 | `Int32` | `Int32` |
| `I64` | 8 | `Int64` | `Int64` |
| `F16` | 2 | `Float16` | `Float16` |
| `BF16` | 2 | `BFloat16` | `BFloat16` |
| `F32` | 4 | `Float32` | `Float` |
| `F64` | 8 | `Float64` | `Float64` |

`SafeTensorTypes` exposes `Parse(name)` (case-sensitive), `Name(dtype)`, `ElementSize(dtype)`, `ToPtType`, `FromPtType`, `ToOnnxType`, `FromOnnxType`. Unsupported targets throw (`InvalidDataException` for unknown names, `NotSupportedException` for types safetensors cannot express, e.g. ONNX `UInt16`/`Complex`). Actual byte encoding/decoding is delegated to `PtDataType` from `PyTorch.vbproj`, which already implements F16/BF16.

## Header Objects

`SafeTensorTensorInfo` (one parameter):

| Member | Meaning |
|---|---|
| `Name` | parameter name |
| `DType` | `SafeTensorDType` |
| `Shape` | dimensions; **empty array = scalar** |
| `DataOffsets` | `[start, end)` relative to the data region |
| `ElementCount` | product of `Shape`, scalar counts as 1 |
| `ElementSize` | bytes per element |
| `ByteLength` | `ElementCount * ElementSize` |
| `Validate()` | throws `InvalidDataException` when name empty, `Shape` missing, offsets not exactly two values, `start < 0`, `end < start`, offsets not aligned to `ElementSize`, or `end - start <> ByteLength` |

`SafeTensorHeader`:

| Member | Meaning |
|---|---|
| `Metadata` | `Dictionary(Of String, String)`, ordinal |
| `Tensors` | `Dictionary(Of String, SafeTensorTensorInfo)`, ordinal |
| `Empty()` | new empty header |
| `Parse(json)` | parses and validates every tensor |
| `ToJson()` | serializes; metadata first, tensors sorted by name |
| `ValidateDataLength(dataLength)` | throws unless tensors are contiguous from offset 0, ascending, and inside the data region |

`ValidateDataLength` is what makes hand-built headers fail loudly: safetensors forbids holes, so every tensor must start exactly where the previous one ended.

## `SafeTensorFile`

| Member | Notes |
|---|---|
| `LoadHeader(path)` | opens read-only, validates header + data length |
| `LoadHeader(stream, leaveOpen:=False)` | stream must be readable and seekable |
| `Load(path)` | whole file into a `HuggingFaceWeightSet` |
| `Load(path, names As IEnumerable(Of String))` | only the named tensors; unknown name → `KeyNotFoundException` |
| `Load(stream, leaveOpen:=False)` | whole file from a stream |
| `Save(path, weights, metadata?)` | creates parent directory |
| `Save(stream, weights, metadata?, leaveOpen:=False)` | writes header + data |
| `ReadHeaderLength(bytes)` | parses the leading 8 bytes (used by the Hub client) |
| `ReadHeaderRange(bytes)` | parses `8 + N` bytes fetched over HTTP Range |

Write behaviour:

- Header JSON is UTF-8, padded with spaces to a multiple of 8.
- Tensors are ordered by element size **descending**, then by name ordinal, so each tensor's start offset is naturally aligned to its element size.
- Data offsets are computed by `HuggingFaceWeightSet.ToHeader()`; metadata from the `metadata` argument is merged into `__metadata__`.
- Files are not compressed and tensors are written verbatim from `RawBytes`.

Read behaviour:

- Each requested tensor is allocated as one `Byte()` and filled with `ReadExactly`; the stream is seeked per tensor.
- A tensor whose byte length exceeds `Integer.MaxValue` throws — a single 2 GB+ tensor cannot be loaded.
- Tensors are decoded lazily; loading does not build `Tensor` objects until `GetTensor` is called.

## `HuggingFaceWeightSet`

The in-memory weight collection shared by every format adapter.

| Member | Notes |
|---|---|
| `Count` | number of entries |
| `Names` | ordinal-sorted copy |
| `Contains(name)`, `TryGetEntry(name, ByRef entry)`, `GetEntry(name)` | lookup; `GetEntry` throws `KeyNotFoundException` |
| `GetRawBytes(name)` | authoritative little-endian bytes |
| `GetTensor(name)` | double-precision `Tensor` view (cached) |
| `Add(name, rawBytes, dtype, ParamArray shape)` | validates that byte length matches dtype/shape; rejects the `__metadata__` key |
| `Add(name, tensor, dtype)` | encodes the tensor to bytes |
| `Add(name, tensor)` | same, `F32` |
| `UpdateFromTensor(name)` | re-encodes the cached tensor back into `RawBytes` |
| `Remove(name)` | `Function As Boolean` |
| `Merge(other)` | later entries win |
| `ToHeader()` | contiguous offsets, element-size-descending order |

`SafeTensorEntry` exposes `Name`, `DType`, `Shape`, `ByteLength`, `ElementCount` and `GetTensor()`. `RawBytes` is `Friend` — go through `HuggingFaceWeightSet.GetRawBytes`.

`GetTensor()` decodes with `PtDataType.Decode(...)` and wraps the result with `Tensor.Wrap(values, Shape)`, so:

- `F32`/`F64` values are exact.
- `F16`/`BF16` are promoted to double and re-quantized if written back.
- The tensor shares its `Double()` array with the entry cache; mutating it does **not** update `RawBytes` until `UpdateFromTensor` is called.

## Recipes

Inspect without loading data:

```vbnet
Dim header As SafeTensorHeader = SafeTensorFile.LoadHeader("model.safetensors")
Dim tensors As Integer = header.Tensors.Count
Dim format As String = If(header.Metadata.ContainsKey("format"), header.Metadata("format"), "?")

For Each info As SafeTensorTensorInfo In header.Tensors.Values
    Call Console.WriteLine($"{info.Name} {SafeTensorTypes.Name(info.DType)} [{String.Join(", ", info.Shape)}] {info.ByteLength} B")
Next
```

Partial load and byte-exact copy:

```vbnet
Dim part As HuggingFaceWeightSet = SafeTensorFile.Load("model.safetensors", {"model.embed_tokens.weight"})
Dim raw As Byte() = part.GetRawBytes("model.embed_tokens.weight")
Dim view As Tensor = part.GetTensor("model.embed_tokens.weight")

Call Console.WriteLine($"{raw.Length} bytes, {view.Length} doubles")
```

Build a file from tensors:

```vbnet
Dim weights As New HuggingFaceWeightSet()

Call weights.Add("linear.weight", New Tensor(values, 4, 8), SafeTensorDType.F32)
Call weights.Add("linear.bias", New Tensor(bias, 4))          ' defaults to F32
Call weights.Add("mask", rawBytes, SafeTensorDType.BOOL, 8)

Call SafeTensorFile.Save("model.safetensors", weights,
                         New Dictionary(Of String, String) From {{"format", "pt"}})
```

Mutate and persist:

```vbnet
Dim weights = SafeTensorFile.Load("model.safetensors")
Dim tensor = weights.GetTensor("linear.bias")

For i As Integer = 0 To tensor.Length - 1
    tensor.Data(i) = 0.0
Next

Call weights.UpdateFromTensor("linear.bias")     ' required: RawBytes is otherwise stale
Call SafeTensorFile.Save("model.safetensors", weights)
```

## Failure Modes

| Exception | Cause |
|---|---|
| `InvalidDataException` | bad header length, invalid JSON, missing `dtype`/`shape`/`data_offsets`, misaligned or non-contiguous offsets, byte length mismatch, header above 100 MB |
| `EndOfStreamException` | file truncated relative to the header |
| `ArgumentException` | non-seekable stream, empty path |
| `KeyNotFoundException` | requested name absent |
| `FileNotFoundException` | path does not exist |
