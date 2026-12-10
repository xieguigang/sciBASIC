# Script Layer: `stdlib.torch` (VBS / NJS)

Source: `g:\GCModeller\src\runtime\sciBASIC#\vs_solutions\libs\stdlib\torch.vb` (project `stdlib.vbproj`, assembly `stdlib.dll`, module `stdlib.torch`). Documented in `vs_solutions\libs\readme.md` section 4.10.

This layer wraps `nn.Sequential` + `optim` + `CrossEntropyLoss` + `PT` into a table-oriented classifier workflow. Use it when the task is "train a classifier from a csv/tsv table inside a script"; use the library API for anything structural (custom modules, conv pipelines, node-level autograd).

## Host Setup

VBS (`.vb`):

```vbnet
#include "stdlib.dll"
#include "stdio.dll"

imports stdlib
imports stdio

dim table = read.csv("iris.csv", columns={"D1", "D2", "D3", "D4"})
```

NJS (`.js`):

```javascript
const net = stdlib.torch.sequential(
  stdlib.torch.linear(8, 16), stdlib.torch.relu(), stdlib.torch.linear(16, 3));
```

`#include` resolves through the script folder, then the `vbs.exe` folder, then `libs`; assemblies are published to `sciBASIC#\.nuget\net10.0\`.

## Layer Factories

All factories return `TorchLayer`, which is only an assembly token — never call `Forward` on it.

```
linear(in, out, bias?)              conv2d(in, out, k, stride?, padding?, bias?)
maxPool2d(k, stride?, padding?)     embedding(numEmbeddings, dim)
relu()  leakyRelu(slope?)  elu(alpha?)  gelu()  sigmoid()  tanh()
softmax(axis?)  logSoftmax(axis?)  flatten(start?, end?)  identity()  dropout(p?)  layerNorm(shape, eps?)
```

`layers()` prints the full constructor reference at runtime.

## Model Assembly

```vbnet
dim net = torch.sequential(torch.linear(4, 32), torch.relu(), torch.linear(32, 3))
```

- Accepts either variadic layers or a single array/list of layers (script hosts frequently pass one array).
- Throws `ArgumentException` on an empty list.
- Wraps everything in `nn.Sequential`, so keys are `0.weight`, `0.bias`, `2.weight`, `2.bias`.
- When the first layer is `Linear`, `inputSize` is inferred from `InFeatures` and later validated against the table width.

`TorchModel` members: `name` (default `"sequential"`), `classes As Double()`, `inputSize`, `layerCount`, `parameterCount`, `parameterNames() As String()`, `summary() As String()` (one line per parameter with shape and element count).

## Training

```vbnet
dim report = torch.train(net, table, "class", epochs:=200, batchSize:=32, learningRate:=0.01)
```

Signature: `train(model, table As NumericTable, Optional label As String = Nothing, Optional epochs As Integer = 200, Optional batchSize As Integer = 32, Optional learningRate As Double = 0.01, Optional optimizer As String = "adam", Optional seed As Integer = 42, Optional weightDecay As Double = 0.0) As TorchReport`.

- `label` is the label column name; omit it to use the table's first label column. Missing label columns throw.
- Label columns must survive `read.csv`: the header needs the `label:` prefix (`NumericTable.DefaultLabelPrefix`), e.g. `id,D1,D2,D3,D4,label:class`. `read.csv` strips the prefix, so `train(net, table, "class")` resolves `class`. A `columns` whitelist must include the raw `label:class` name, and `read.csv` itself has no `labels` parameter — use `NumericTableIO.ReadCsv(..., labels:=...)` if a prefix cannot be changed.
- Labels must be numeric and discrete; the routine collects distinct values, encodes them to `0..C-1`, and stores the order in `model.classes`.
- `optimizer` is `"adam"` (default), `"adamw"` or `"sgd"` (case-insensitive; unknown names fall back to `adam`).
- `seed` drives both `Torch.ManualSeed` (weight init, dropout) and the row-shuffle `Random`.
- Loop: shuffle → mini-batches → `ZeroGrad` → forward → `CrossEntropyLoss` (`mean`) → `Backward` → `Step`; the model is switched to `Eval()` afterwards.
- `Train()` is called before the loop and `Eval()` after, so dropout layers behave correctly.
- `model.inputSize` is validated against `x(0).Length`; mismatches throw.

`trainMatrix(model, x As Double()(), truth As Double(), epochs, batchSize, learningRate, optimizer, seed, weightDecay)` is the table-free twin, intended for the Lua host where a `NumericTable` becomes a plain table (`stdlib.table.matrix(t)`, `stdlib.table.label(t, "class")`). Use it whenever the features are already `Double()()`.

`TorchReport`: `epochs`, `batchSize`, `learningRate`, `optimizer`, `samples`, `features`, `classes`, `parameters`, `loss` (last epoch mean), `lossHistory`, `accuracy` (training-set accuracy), `seconds`.

## Prediction and Metrics

```vbnet
dim p = torch.probability(net, {5.1, 3.5, 1.4, 0.2})   ' softmax posterior over model.classes
dim label = torch.predictLabel(net, {5.1, 3.5, 1.4, 0.2})
dim labels = torch.predictTable(net, testTable)
dim acc = torch.accuracy(net, testTable, "class")
```

- `probability` applies softmax to the forward logits of a single sample.
- `predictLabel` returns `model.classes(argmax)`; before any training it returns the raw argmax index.
- `predictBatch(features As Double()())`, `predictTable(table)` return one label per row.
- `accuracy` / `accuracyMatrix` compare predictions against the truth values with `1E-06` tolerance and return a fraction (`Double.NaN` when lengths disagree).
- All of these forward through the network; there is no cached prediction.

## Checkpoints

```vbnet
call console.WriteLine(torch.save(net, here("mlp.pt")))   ' returns the absolute path

dim state = torch.load(here("mlp.pt"))
call console.WriteLine($"{state.count} tensors")
call console.WriteLine(join(state.shape("0.weight")))

call torch.loadInto(net, here("mlp.pt"), strict:=True)    ' returns PtLoadReport
```

- `save` creates parent directories and writes `model.inner.StateDict()` via `Torch.Save` — a Python-loadable `.pt`.
- `load` returns a `TorchState` read-only view: `file`, `count`, `names`, `shape(name)`, `values(name)` (row-major `Double()`), `dtype(name)` (`"Float32"` / `"Float16"` / ...), `summary()`.
- `loadInto` requires an identically structured model; `strict:=False` reports mismatches instead of throwing.
- `TorchModel.classes` and `inputSize` are **not** stored in the checkpoint; re-train the label mapping or set `classes` manually after restoring weights.

## Example (VBS)

```vbnet
#include "stdlib.dll"
#include "stdio.dll"

imports stdlib
imports stdio

dim table = read.csv("iris.csv")
dim net = torch.sequential(
    torch.linear(4, 16), torch.relu(),
    torch.linear(16, 3)
)
dim report = torch.train(net, table, "class", epochs:=300, batchSize:=16, learningRate:=0.01)

call console.WriteLine($"loss={report.loss}, accuracy={report.accuracy}")
call console.WriteLine(torch.save(net, here("iris.pt")))
call console.WriteLine(torch.accuracy(net, table, "class"))
```

Do not append `torch.softmax` before the final linear layer when training: cross-entropy consumes logits. Use `torch.probability` when probabilities are needed at inference.

## Limits

- Classification only (`CrossEntropyLoss`); regression requires the library API with `MSELoss`.
- Tabular numeric features only; `Conv2d`/`MaxPool2d`/`Embedding` factories exist but the train helpers always treat rows as flat feature vectors, so image/sequence pipelines need the library API.
- No optimizer object is exposed; state, `learningRate` scheduling and gradient clipping must be done with the library API.
- `TorchModel.inner`, `TorchLayer.inner` and `TorchState.inner` are `Friend`; scripts cannot reach the underlying `nn` objects.
- `accuracy` measured by `train` is on the training set — compute it separately on a held-out table.
- Label column values are numeric; string class labels are unsupported at this layer.
