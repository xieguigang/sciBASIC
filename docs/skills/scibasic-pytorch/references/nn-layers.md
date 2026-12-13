# nn.Module, Layers, Losses and functional

Source: `g:\GCModeller\src\runtime\sciBASIC#\Data_science\MachineLearning\PyTorch\nn\`
(`Module.vb`, `Container.vb`, `Linear.vb`, `Conv.vb`, `Normalization.vb`, `Regularization.vb`, `Embedding.vb`, `Softmax.vb`, `Activations.vb`, `Loss.vb`, `functional.vb`). Namespace `Microsoft.VisualBasic.MachineLearning.PyTorch.nn`.

## `nn.[Module]` Base Class

`Public MustInherit Class [Module]` — the brackets are required in VB both for the declaration and for `Inherits`.

State is held in three `OrderedDictionary(StringComparer.Ordinal)` collections: children, parameters and buffers. Insertion order is preserved, which makes `state_dict` key order deterministic.

| Member | Kind | Notes |
|---|---|---|
| `Name As String` | property | diagnostic only; does not affect `state_dict` keys |
| `IsTraining As Boolean = True` | property | read by `Dropout` |
| `RegisterModule(name, child)` | `Protected Sub` | child name becomes the parameter prefix; fills `child.Name` when empty |
| `RegisterParameter(name, value)` | `Protected Sub` | sets `value.Name` when empty |
| `RegisterBuffer(name, value As Tensor)` | `Protected Sub` | participates in `state_dict`, never in `Parameters()` |
| `Children` | `IEnumerable(Of KeyValuePair(Of String, [Module]))` | registration order |
| `ChildCount` | `Friend` property | used by `Sequential.Count` / `ModuleList.Count` |
| `Parameters()` | `IEnumerable(Of Parameter)` | all descendants, unnamed |
| `NamedParameters(Optional prefix)` | iterator | fully-qualified names |
| `NamedBuffers(Optional prefix)` | iterator | `KeyValuePair(Of String, Tensor)` |
| `Item(name)` | default indexer | child lookup by registration name (`model("0")`) |
| `StateDict()` / `LoadStateDict(state, strict:=True)` | methods | see below |
| `Save(path)` | method | `PtFile.Save(path, StateDict())` |
| `Train(Optional mode:=True)` / `Eval()` | methods | recursive |
| `ZeroGrad()` | method | clears every parameter gradient |
| `Forward(x As Variable)` | `MustOverride` | the only method a subclass must implement |
| `Invoke(x)` | method | alias of `Forward` |

## Parameter Naming

Names are built exactly like PyTorch: registered parameters are yielded first, then each child recursively with `childName & "."` prefix.

```vbnet
Dim model As New Sequential(New Linear(4, 8), New ReLU(), New Linear(8, 2))

model.NamedParameters()   ' 0.weight [8,4], 0.bias [8], 2.weight [2,8], 2.bias [2]
```

`Sequential.Add` registers each child under the invariant decimal index (`"0"`, `"1"`, ...), so a `ReLU` in the middle leaves a gap in the key sequence — this matches `torch.save(model.state_dict())` key-for-key.

## state_dict

`StateDict()` walks `NamedParameters()` and adds every parameter with its own `DType` and `RequiresGrad`, then adds `NamedBuffers()` as `Float32` with `requiresGrad = False`.

- The returned `PtStateDict` holds **references** to the live tensors (zero-copy), matching `nn.Module.state_dict()` semantics. Copy tensors manually for a snapshot.
- `LoadStateDict(state, strict)` copies values into the existing tensors with `Array.Copy` + `Tensor.MarkHostModified()`.
- `strict = True` throws `InvalidDataException` on missing or unexpected keys; `strict = False` records them in `PtLoadReport` (`MissingKeys`, `UnexpectedKeys`, `LoadedCount`, `ExpectedCount`, `IsPerfectMatch`).
- Shape mismatch always throws `InvalidDataException`, regardless of `strict`.
- Buffers are loaded through the same path, so a model with registered buffers requires the archive to contain them in strict mode.

## Containers

| Class | Behaviour |
|---|---|
| `Sequential` | `New Sequential(ParamArray modules)`, `Add(child)`, `Count`; forward is left-to-right over `Children` |
| `ModuleList` | `Add`, `Count`, `Item(index As Integer)`; `Forward` throws `NotSupportedException` — compose children yourself |
| `Identity` | returns the input untouched; useful as a placeholder layer |

## Layer Catalog

| Layer | Constructor | Input → output | Parameters |
|---|---|---|---|
| `Linear` | `New Linear(inFeatures, outFeatures, useBias:=True)` | `[batch,in]` → `[batch,out]`; 1-D `[in]` → `[out]` | `weight [out,in]`, `bias [out]`; `U(±1/√in)` |
| `Conv2d` | `New Conv2d(inChannels, outChannels, kernelSize As Integer, stride:=1, padding:=0, useBias:=True)` or kernel array overload | `[N,H,W,C]` → `[N,H',W',outC]`; 4-D only | `weight [outC,inC,kH,kW]`, `bias [outC]`; `U(±1/√(inC·kH·kW))` |
| `MaxPool2d` | `New MaxPool2d(kernelSize, stride:=0, padding:=0)` | `[N,H,W,C]` → pooled; `stride <= 0` means `kernelSize` | none |
| `Embedding` | `New Embedding(numEmbeddings, embeddingDim)` | integer-valued indices → `[...,embeddingDim]` | `weight [num,dim]`; `N(0,1)` |
| `LayerNorm` | `New LayerNorm(normalizedShape As Integer(), eps:=1.0E-05, elementwiseAffine:=True)` | normalizes the trailing dims | `weight`/`bias` shaped `normalizedShape` (unit/zero) |
| `Dropout` | `New Dropout(p:=0.5)`, `p` in `[0,1)` | inverted dropout while `IsTraining` | none |
| `FlattenLayer` | `New FlattenLayer(startDim:=1, endDim:=-1)` | merges dims `startDim..endDim` (class is not named `Flatten`) | none |
| `Softmax` / `LogSoftmax` | `New Softmax(axis:=-1)` | normalization along `axis` | none |
| `ReLU`, `LeakyReLU(negativeSlope:=0.01)`, `ELU(alpha:=1.0)`, `GELU`, `Sigmoid`, `Tanh` | parameterless except noted | elementwise | none |

`GELU` uses the tanh approximation (`0.5x(1+tanh(√(2/π)(x+0.044715x³)))`), consistent with the backward slope in `Functions.Gelu`.

## Losses

| Class | API | Notes |
|---|---|---|
| `CrossEntropyLoss(reduction:="mean")` | `Compute(logits, labels As Integer())`, or set `Target` then call `Forward(x)` | logits `[N,C]`, labels length `N`, raw logits only |
| `MSELoss(reduction:="mean")` | `Compute(prediction, target)`, or set `Target As Variable` then `Forward(x)` | shapes must match exactly |

Both inherit `[Module]`, so they can be placed in a `Sequential` only if a `Target` is set — normally call `Compute` directly.

## `nn.functional` (stateless)

`Public Module functional` mirrors `torch.nn.functional` and takes `Variable`s:

```
linear(x, weight, bias?)            relu(x)                 leaky_relu(x, negativeSlope:=0.01)
elu(x, alpha:=1.0)                  gelu(x)                 sigmoid(x)          tanh(x)
softmax(x, axis:=-1)                log_softmax(x, axis:=-1)
dropout(x, p:=0.5, training:=True)  flatten(x, startDim:=1, endDim:=-1)
layer_norm(x, gamma, beta, normalizedShape, eps:=1.0E-05)
embedding(weight, indices As Integer())
conv2d(x, weight, bias?, stride:=1, padding:=0)
max_pool2d(x, kernelSize, stride:=0, padding:=0)
cross_entropy(logits, labels, reduction:="mean")
mse_loss(prediction, target, reduction:="mean")
```

Use `functional` when a layer object is unnecessary; use layer classes when parameters must be registered in `state_dict`.

## Custom Module Template

```vbnet
Public Class ResidualBlock
    Inherits [Module]

    Public ReadOnly Property Fc1 As Linear
    Public ReadOnly Property Fc2 As Linear

    Public Sub New(size As Integer)
        Me.Fc1 = New Linear(size, size)
        Me.Fc2 = New Linear(size, size)

        Call RegisterModule("fc1", Fc1)
        Call RegisterModule("fc2", Fc2)
    End Sub

    Public Overrides Function Forward(x As Variable) As Variable
        Dim inner As Variable = Functions.Relu(Fc1.Forward(x))

        Return Functions.Add(x, Fc2.Forward(inner))
    End Function

End Class
```

Rules for custom modules:

1. Inherit `[Module]` and override `Forward`.
2. Register every child with `RegisterModule`, every trainable tensor with `RegisterParameter`, every non-trainable persistent tensor with `RegisterBuffer`.
3. Build the forward pass exclusively from `autograd.Functions` or `nn.functional`; tensor operators bypass the tape.
4. Assign the same object to both the public property and the registry so callers can inspect weights.
5. Keep `Sequential`-compatible shapes: `Forward` must accept and return `Variable` with the expected rank.

Full example including a buffer and a parameterized block: `assets/custom-module.vb`.

## Gotchas

- `[Module]` cannot be instantiated (`MustInherit`); `ModuleList.Forward` throws by design.
- Layer classes are not `Module`s of the `Microsoft.VisualBasic.MachineLearning.TensorFlow.nn` module: importing both namespaces makes the identifier `nn` ambiguous — use unqualified type names or aliases.
- `LayerNorm` parameters are named `weight`/`bias` at layer level but `gamma`/`beta` at `Functions` level; both map to the same tensors.
- `Dropout` consumes `Torch.NextDouble()`, so `Torch.ManualSeed` makes it reproducible; `Eval()` must be invoked or inference will randomize activations.
- `Embedding.Forward` rounds the input values and throws `ArgumentOutOfRangeException` on out-of-vocabulary indices; it reshapes the output to the input shape with the last dim replaced by `embeddingDim`.
- `Conv2d` performs a kernel re-layout internally (`Functions.ToKernelLayout`); do not pre-permute the weight, only the activation.
- `Linear` raises `ArgumentException` when the last dimension differs from `InFeatures`; it does not auto-flatten.
