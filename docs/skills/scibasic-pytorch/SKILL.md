---
name: scibasic-pytorch
description: Build, train, evaluate and persist PyTorch-style neural networks in the sciBASIC# / GCModeller VB.NET ecosystem with PyTorch.vbproj (Microsoft.VisualBasic.MachineLearning.PyTorch). This skill should be used when a task involves tape-based autograd (autograd.Variable / Parameter / Functions), torch.nn modules and layers (Linear, Conv2d, MaxPool2d, Embedding, LayerNorm, Dropout, Softmax, activations), optim.SGD / Adam / AdamW, CrossEntropyLoss / MSELoss, or PyTorch .pt state_dict interop (PtStateDict, PtFile, PtLegacyFile, zip and legacy torch<1.6 archives), including the stdlib.torch script API (torch.sequential / train / predict / save / loadInto) used by the VBS and NJS hosts. Trigger on Imports Microsoft.VisualBasic.MachineLearning.PyTorch, PyTorch.vbproj, Microsoft.VisualBasic.MachineLearning.PyTorch.Tests, or torch.* calls in .vb / .js scripts.
---

# sciBASIC# PyTorch API

## Overview

`Data_science/MachineLearning/PyTorch/PyTorch.vbproj` (`g:\GCModeller\src\runtime\sciBASIC#\Data_science\MachineLearning\PyTorch\`) is a PyTorch-compatible **object layer** on top of the framework tensor engine, root namespace `Microsoft.VisualBasic.MachineLearning.PyTorch`, targeting `net10.0`.

It does not own numeric storage. Every value lives in `Microsoft.VisualBasic.MachineLearning.TensorFlow.Tensor` (double precision, row-major, dispatched through `Tensor.computeKernel` / `ITensorCompute`). The PyTorch assembly only adds: a tape (`autograd.Tape`), `Variable` / `Parameter`, differentiable operators (`autograd.Functions`), `nn.Module` containers and layers, optimizers, and `.pt` archive readers/writers.

Two consumption layers exist:

| Layer | Entry point | When |
|---|---|---|
| Library API | `Torch`, `autograd`, `nn`, `optim`, `PT` namespaces | VB.NET console/app project referencing `PyTorch.vbproj` |
| Script API | `stdlib.torch` (`vs_solutions/libs/stdlib/torch.vb`, assembly `stdlib.dll`) | VBS (`vs_solutions/VBS`) and NJS hosts; `#include "stdlib.dll"` then `imports stdlib` |

Public surface:

- `Torch` — facade: `Zeros/Ones/Full/Eye/Arange/Linspace/Rand/Randn/TensorOf/FromTensor`, `ManualSeed`, `NoGrad`, `IsGradEnabled`, `Save` (state or model), `Load`.
- `autograd` — `Variable`, `Parameter`, `Functions` (public ops), `Tape` / `Broadcast` (Friend, inside-assembly only).
- `nn` — `[Module]` base class, `Sequential`, `ModuleList`, `Identity`, layers, losses, `functional`.
- `optim` — `Optimizer`, `SGD`, `Adam`, `AdamW`.
- `PT` — `PtStateDict`, `PtFile`, `PtLegacyFile`, `PtDataType` / `PtElementType`, `PtLoadReport`.

## Choosing an Entry Point (Decision Tree)

1. **Training a classifier from a table inside a VBS/NJS script?** → `stdlib.torch`: `torch.sequential(torch.linear(...), torch.relu(), ...)` then `torch.train(net, table, "class", ...)`. See `references/script-torch.md`.
2. **Building a VB.NET program / training loop with custom batches, losses or metrics?** → Library API with `nn.Sequential` + `optim.Adam` + `CrossEntropyLoss`. See `references/training.md`.
3. **Gradient-level work (custom loss, finite-difference checks, per-op experimentation)?** → `autograd.Functions` on `Variable`s. See `references/autograd.md`.
4. **Custom layer / module architecture (skip connections, parameterized blocks)?** → inherit `[Module]`, use `RegisterParameter` / `RegisterBuffer` / `RegisterModule`. See `references/nn-layers.md`.
5. **Inference from an existing PyTorch checkpoint (.pt)?** → `PtFile.LoadStateDict` (zip) or `PtLegacyFile.LoadStateDict` (auto-detect), then `Module.LoadStateDict`. See `references/pt-interop.md`.
6. **Exporting weights back to Python / PyTorch?** → `model.Save(path)`, `Torch.Save(path, model)`, `PtFile.SaveToStream`. Naming and layouts already match `torch.nn`.
7. **Writing or reviewing a console test harness?** → `DebugAudit` based runner. See `references/testing.md`.

## Project Setup

Reference the project from the consumer `.vbproj`:

```xml
<ProjectReference Include="..\..\runtime\sciBASIC#\Data_science\MachineLearning\PyTorch\PyTorch.vbproj" />
```

`PyTorch.vbproj` itself references `TensorFlow.vbproj`, `Core.vbproj`, `Math.NET5.vbproj`, `DataMining.NET5.vbproj`, `machine_learning-netcore5.vbproj` and `binarydata-netcore5.vbproj`. `test\PyTorchTests.vbproj` additionally lists `TensorFlow.vbproj` and `Core.vbproj` explicitly when the code touches `Tensor` directly — do the same if the transitive reference does not flow in your project layout.

Imports used throughout the library and its tests:

```vbnet
Imports Microsoft.VisualBasic.MachineLearning.PyTorch            ' Torch facade
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd   ' Variable, Parameter, Functions
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn         ' [Module], layers, losses
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.optim      ' SGD, Adam, AdamW
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT         ' PtStateDict, PtFile
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow         ' Tensor, Tensor.computeKernel
```

`nn.Module` is a VB keyword, so the base class is declared and inherited as `[Module]`.

## Quick Start: Train an MLP and Save It

```vbnet
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.optim
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Call Torch.ManualSeed(2026)

Dim model As New Sequential(New Linear(4, 8), New ReLU(), New Linear(8, 2))
Dim optimizer As New Adam(model.Parameters(), learningRate:=0.05)
Dim criterion As New CrossEntropyLoss()

Dim features As Double() = ...   ' row-major: batch * 4 values
Dim labels As Integer() = ...
Dim x As New Variable(New Tensor(features, labels.Length, 4))   ' requiresGrad = False

For epoch As Integer = 1 To 120
    Call optimizer.ZeroGrad()

    Dim logits As Variable = model.Forward(x)
    Dim loss As Variable = criterion.Compute(logits, labels)

    Call loss.Backward()
    Call optimizer.[Step]()
Next

Call model.Eval()
Call model.Save("model.pt")

Dim state = Torch.Load("model.pt")
Dim report = model.LoadStateDict(state)   ' strict by default
```

Complete runnable version with evaluation, metrics and `DebugAudit` reporting: `assets/mlp-classifier.vb`. Custom modules: `assets/custom-module.vb`. Script-host version: `assets/torch-script.vb`.

## Core Concepts

**Variable vs Parameter vs Tensor.** `Variable` holds a `Tensor` (`Data`), a gradient (`Gradient`), a `RequiresGrad` flag and a `Creator` tape node. `Parameter` adds a `Name` and the on-disk `DType` (default `Float32`). `Tensor` alone is pure numeric storage and has no autograd.

**Tape recording.** `Tape.Recording` is `<ThreadStatic>` and starts `True`. Each `Functions` call attaches a node via `Tape.Attach` only when recording is on and at least one input has `RequiresGrad = True`; otherwise the call is a plain tensor computation. `Torch.NoGrad()` returns an `IDisposable` that sets recording off and restores the previous value on dispose.

**Backward.** `Variable.Backward()` seeds a ones gradient, requires `RequiresGrad = True`, and requires a single-element tensor unless an explicit upstream gradient is passed. `Tape.ExecuteBackward` collects reachable nodes, sorts by creation order descending, runs the closures, then clears every non-leaf output gradient. Leaf gradients survive and **accumulate** across `Backward` calls until `ZeroGrad`.

**Layout and naming parity.** Parameter names are the PyTorch ones (`0.weight`, `0.bias`, `2.weight`, `encoder.fc1.weight`), `Linear.weight` is `[out, in]`, `Conv2d.weight` is `[out, in, kH, kW]`, `LayerNorm` uses `weight` / `bias`, `Embedding.weight` is `[num_embeddings, embedding_dim]`. `state_dict` order is stable because `[Module]` stores parameters in an `OrderedDictionary`.

**Broadcast is explicit.** `Tensor.computeKernel` requires identical shapes; `autograd.Broadcast` applies NumPy right-aligned broadcasting forward (`BroadcastTo`) and reduces gradients back (`SumToShape`, `ExpandAxis`). `MseLoss` deliberately requires identical shapes.

## Pitfalls That Break Training

- **`Variable` has no operators.** `a + b` compiles only on `Tensor` and silently breaks the graph. Use `Functions.Add/Multiply/...` or `nn.functional.*` for every differentiable step.
- **Zero the gradients every step.** `Backward` accumulates into `Parameter.Gradient`; omitting `optimizer.ZeroGrad()` (or `model.ZeroGrad()`) doubles gradients on the next iteration.
- **Only scalar losses backpropagate by default.** Call `.Sum()` / `.Mean()` first, or pass `Backward(upstreamGradient)` with an exactly matching shape.
- **`state_dict` returns references, not copies.** Parameters keep updating the dictionary; snapshot by copying tensors (`New Tensor(entry.Value.Data, entry.Value.Shape)`) before training if a before/after comparison is needed.
- **`LoadStateDict` copies into existing tensors.** Missing/unexpected keys follow `strict`; a shape mismatch always throws `InvalidDataException`, in both modes.
- **Conv2d is channel-last.** Inputs are `[N, H, W, C]`; PyTorch checkpoints expect `[N, C, H, W]`, so transpose feature maps before the forward pass. Weight layout stays `[out, in, kH, kW]`. Only 4-D input is accepted.
- **Embedding indices ride in a double tensor.** Indices are rounded and bounds-checked; there is no integer tensor type.
- **`CrossEntropyLoss` takes raw logits** (`[N, C]`) plus `Integer()` labels of length `N`. Do not apply `Softmax` first; `MSELoss` takes two same-shaped `Variable`s.
- **Toggle train/eval explicitly.** `model.Eval()` / `model.Train()` recurse into children; `Dropout` only randomizes while `IsTraining = True`.
- **`ManualSeed` only controls `Torch.Rand`, `Torch.Randn` and `Dropout`.** `Tensor.Random` / `RandomNormal` keep their own seeding.
- **Disk precision is per entry.** `Parameter.DType` defaults to `Float32` and in-memory values are always `Double`: a float32 archive value survives a read/write cycle, but double-precision weights are quantized to float32 on save (~1e-7 relative), and float16/bfloat16 are lossy. Integers above 2^53 lose precision.
- **`nn.[Module]` is `MustInherit`;** `ModuleList.Forward` throws by design, and scalars are stored as shape `{1}`.
- **Optimizer second argument is the learning rate:** `New Adam(params, learningRate:=0.001)`, `New SGD(params, learningRate:=0.01, momentum:=0.9)`. `Step` is a VB keyword → `optimizer.[Step]()`.
- **`PtFile.LoadStateDict` reads zip archives only.** For `torch < 1.6` files use `PtLegacyFile.LoadStateDict` (auto-detects via `DetectFormat`).
- **Saving loses storage sharing and object graphs.** Each tensor is written to its own storage; full `nn.Module` objects, TorchScript and safetensors are unsupported.
- **Namespace ambiguity:** `Microsoft.VisualBasic.MachineLearning.TensorFlow.nn` is a module, `...PyTorch.nn` a namespace. Import both and `nn.Linear` becomes ambiguous — rely on unqualified type names or alias the import.
- **`TensorFlow.Math` shadows `System.Math`.** Importing the TensorFlow namespace makes `Math.Min` / `Math.Abs` resolve to the tensor module and fail to compile. Follow the library's own convention: `Imports std = System.Math` and call `std.Min`, `std.Abs`.
- **Extending the operator set means editing the assembly.** `Tape` and `Broadcast` are `Friend`; add new differentiable ops inside `autograd/Functions.vb` using the private `Make` helper, not from a consumer project.

## Development Workflow

1. Pick the layer (library API vs `stdlib.torch`) with the decision tree above.
2. Fix the data contract first: row-major `Double()` buffer, `[batch, features]` shape, `Integer()` labels for cross-entropy.
3. Assemble the model and print `model.NamedParameters()` (or `TorchModel.summary()`) to confirm names/shapes match the intended PyTorch architecture.
4. Train with `ManualSeed`, `ZeroGrad` → forward → loss → `Backward` → `Step`.
5. Evaluate with `Eval()` + `NoGrad()` and recompute metrics from `Forward(x).Data`.
6. Persist with `model.Save(path)`; verify with `PtFile.ReadInfo` and a reload into a fresh model instance.
7. Prove correctness with the `DebugAudit` harness (`references/testing.md`), including a finite-difference gradient check for any new op.

## Resources

### references/

| File | Contents |
|---|---|
| `autograd.md` | `Variable` / `Parameter` / `TapeNode` semantics, recording flags, every `Functions` op with forward/backward shapes, broadcasting rules, `Detach`, gradient accumulation, adding a new op. |
| `nn-layers.md` | `[Module]` registry, naming rules, `NamedParameters` / `NamedBuffers`, `state_dict`, train/eval, full layer catalog with shapes and defaults, `functional` module, custom module template. |
| `training.md` | `SGD` / `Adam` / `AdamW` formulas and state, `CrossEntropyLoss` / `MSELoss`, mini-batch training loop with shuffling, evaluation, metrics, optimizer checkpointing, determinism. |
| `pt-interop.md` | `.pt` zip layout, `PtStateDict` / `PtTensorEntry` API, `PtFile` read/write overloads, `PtLegacyFile`, `PtElementType` mapping, `PtLoadReport`, loading external checkpoints, limitations. |
| `script-torch.md` | `stdlib.torch` API for VBS/NJS, layer factories, `sequential`, `train` / `trainMatrix`, `predict*`, `accuracy`, `save` / `load` / `loadInto`, `TorchModel` / `TorchReport` / `TorchState`. |
| `testing.md` | `DebugAudit` runner pattern, `Check` / `Test` / `AreEqual` / `Mark` / `SaveReport`, finite-difference gradient check recipe, skipping optional external fixtures. |

### assets/

| Path | Contents |
|---|---|
| `mlp-classifier.vb` | Full console program: deterministic data, shuffled mini-batch training with Adam, accuracy evaluation under `NoGrad`, `.pt` round-trip, `DebugAudit` report. |
| `custom-module.vb` | Custom `[Module]` subclass with registered children, parameters and a buffer, plus a residual block usable inside `Sequential`. |
| `torch-script.vb` | VBS script using `stdlib.torch` with a `NumericTable`: build, train, report, predict, save/load checkpoint. |

Read a reference file only when its topic is needed; do not load all references up front.
