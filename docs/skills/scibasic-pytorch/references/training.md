# Training: Optimizers, Losses, Loops, Metrics

Source: `optim/Optimizer.vb`, `optim/Adam.vb`, `nn/Loss.vb`, `autograd/Functions.vb`, plus the end-to-end suite in `test/TrainingTests.vb`.

## Optimizer Base (`optim.Optimizer`)

`Public MustInherit Class Optimizer`.

| Member | Notes |
|---|---|
| `New(parameters As IEnumerable(Of Parameter), learningRate As Double)` | snapshots the sequence into `Parameter()` — the order is fixed from that point on |
| `Parameters As IReadOnlyList(Of Parameter)` | optimizer state is indexed by position in this list |
| `LearningRate As Double` | mutable; assign between steps for manual decay |
| `ZeroGrad()` | clears every parameter gradient |
| `Step()` | `MustOverride`; VB keyword, call as `optimizer.[Step]()` |
| `StateDict()` / `LoadStateDict(state)` | optimizer state as `PtStateDict` |
| `ApplyDelta(parameter, delta, scale)` | `Protected`; `parameter -= scale*delta` in place, then `MarkHostModified()` |
| `Kernel()` | `Protected Shared`; returns `Tensor.computeKernel` |

Constraints: `New` throws on `Nothing` or an empty parameter list. Because the list is snapshotted, create the optimizer after the model is fully assembled and never swap parameter objects afterwards.

## SGD

```vbnet
Dim opt As New SGD(model.Parameters(), learningRate:=0.5,
                   momentum:=0.9, weightDecay:=0.0, dampening:=0.0, nesterov:=False)
```

Order of positional arguments matters: `parameters, learningRate, momentum, weightDecay, dampening, nesterov`.

Per-parameter update when a gradient exists:

1. `gradient += weightDecay * parameter` (coupled L2).
2. If `momentum <> 0`: `buffer = momentum*buffer + (1-dampening)*gradient`; the applied direction becomes `buffer`, or `gradient + momentum*buffer` when `Nesterov`.
3. `parameter -= learningRate * direction`.

Momentum buffers live in `Dictionary(Of Integer, Tensor)` keyed by parameter index and appear in `StateDict()` as `"{index}.momentum"`.

## Adam and AdamW

```vbnet
Dim opt As New Adam(model.Parameters(), learningRate:=0.001,
                    beta1:=0.9, beta2:=0.999, eps:=1.0E-08, weightDecay:=0.0)

Dim optW As New AdamW(model.Parameters(), learningRate:=0.001,
                      beta1:=0.9, beta2:=0.999, eps:=1.0E-08, weightDecay:=0.01)
```

- `Step()` increments `StepCount` once for the whole optimizer (not per parameter) and applies the bias correction `1 - beta1^t`, `1 - beta2^t`.
- Coupled decay (Adam): `gradient += weightDecay * parameter` before the moments.
- Decoupled decay (AdamW, `DecoupledWeightDecay = True`): an extra `parameter -= learningRate*weightDecay*parameter` after the adaptive update.
- Parameters without a gradient are skipped but still consumed a step counter tick.
- `StateDict()` emits `"{index}.exp_avg"`, `"{index}.exp_avg_sq"` and `"step"` (`Int64`, `Tensor.Scalar`).
- `LoadStateDict` restores both moment dictionaries and `StepCount`; missing entries keep their current value.

## Loss Selection

| Task | Use | Contract |
|---|---|---|
| Multi-class classification | `nn.CrossEntropyLoss` / `Functions.CrossEntropy` | logits `[N,C]`, `Integer()` labels length `N`; a scalar loss is returned |
| Regression / reconstruction | `nn.MSELoss` / `Functions.MseLoss` | prediction and target `Variable`s with identical shape |
| Custom objective | compose `Functions` ops and reduce to one element | scalar required by `Backward()` |

`reduction` is `mean` (divides by `N` for CE / element count for MSE) or `sum`. Switching to `sum` multiplies gradient magnitude by `N`, so rescale the learning rate accordingly.

## Complete Mini-Batch Loop

```vbnet
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.optim
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Call Torch.ManualSeed(42)

Dim model As New Sequential(New Linear(features, 32), New ReLU(), New Linear(32, classes))
Dim criterion As New CrossEntropyLoss()
Dim optimizer As New Adam(model.Parameters(), learningRate:=0.01)
Dim rng As New Random(42)

Call model.Train()

For epoch As Integer = 1 To 200
    Dim order As Integer() = Enumerable.Range(0, samples).OrderBy(Function(i) rng.Next()).ToArray()

    For start As Integer = 0 To order.Length - 1 Step batchSize
        Dim count As Integer = Math.Min(batchSize, order.Length - start)
        Dim buffer(count * features - 1) As Double
        Dim labels(count - 1) As Integer

        For i As Integer = 0 To count - 1
            Dim row As Integer = order(start + i)

            For j As Integer = 0 To features - 1
                buffer(i * features + j) = table(row)(j)
            Next

            labels(i) = labelIndex(row)
        Next

        Call optimizer.ZeroGrad()

        Dim x As New Variable(New Tensor(buffer, count, features))   ' requiresGrad = False
        Dim loss As Variable = criterion.Compute(model.Forward(x), labels)

        Call loss.Backward()
        Call optimizer.[Step]()
    Next
Next

Call model.Eval()
```

Notes:

- The input `Variable` must be built with `requiresGrad = False`; only parameters need gradients.
- Rows must be copied row-major into a flat `Double()`; `Tensor(data, shape)` clones the buffer, `Tensor.Wrap(data, shape)` shares it.
- The last batch is shorter than `batchSize`; shapes are derived from `count`, never hard-coded.
- `model.Train()` before the loop and `model.Eval()` after it keep `Dropout`/`BatchNorm`-style layers correct.

## Evaluation and Metrics

```vbnet
Dim correct As Integer = 0

Using Torch.NoGrad()
    Dim logits As Variable = model.Forward(x)

    For i As Integer = 0 To count - 1
        Dim left As Double = logits.Data.Data(i * classes + 0)
        Dim right As Double = logits.Data.Data(i * classes + 1)
        Dim answer As Integer = If(left >= right, 0, 1)

        If answer = labels(i) Then
            correct += 1
        End If
    Next
End Using
```

- Read values through `Variable.Data.Data` (a `Double()`, row-major); `Tensor.Item` uses a different indexing path.
- For probabilities apply `Functions.Softmax(logits)` or `nn.functional.softmax` and argmax manually; no `ArgMax` wrapper is exposed in the PyTorch assembly (the kernel has `ITensorCompute.ArgMax` if needed).
- Evaluate on the training set for a sanity check, then on held-out data; rebuild the input tensor from the held-out rows.

## Checkpointing Model and Optimizer Together

```vbnet
Dim state As New PtStateDict()

For Each entry As PtTensorEntry In model.StateDict().Entries
    Call state.Add("model." & entry.Name, entry.Value, entry.ElementType, entry.RequiresGrad)
Next

For Each entry As PtTensorEntry In optimizer.StateDict().Entries
    Call state.Add("optimizer." & entry.Name, entry.Value, entry.ElementType, entry.RequiresGrad)
Next

Call PtFile.Save("train.pt", state)
```

Restore by splitting the prefixed keys back into two `PtStateDict` instances, loading the model first, then constructing the optimizer and calling `LoadStateDict`. Keep the parameter registration order identical or the `{index}.*` optimizer keys will land on the wrong tensors.

## Determinism Checklist

1. `Torch.ManualSeed(seed)` before any layer construction — `Linear`/`Conv2d`/`Embedding` sample through `Torch.RandUniform` / `Torch.RandNormal`.
2. A dedicated `Random(seed)` for shuffling; do not share it with `Torch`.
3. Fixed data ordering on disk (no dictionary iteration for rows).
4. Avoid parallel `Forward`/`Backward` on one model until you have verified that each thread owns its tape and parameters — `Tape.Recording` is thread-static but parameters are shared.

## Common Failures

| Symptom | Likely cause |
|---|---|
| Loss flat from the first epoch | learning rate far too small for `mean` reduction; or labels/logits columns mismatched |
| Loss `NaN`/`Infinity` | missing `ZeroGrad`, gradients doubled each step; or `Log`/`Sqrt` on non-positive values |
| No learning at all | an operation was written with `Tensor` operators (`+`, `*`) instead of `Functions`, so the graph is disconnected |
| `InvalidOperationException` on `Backward` | loss not reduced to one element, or the output has `RequiresGrad = False` |
| Accuracy dropped after saving/loading | parameters are `Float32` on disk and shapes differed, so `LoadStateDict` threw and was swallowed |
| Dropout behaves randomly at inference | `Eval()` not called |
| SGD/Adam silently does nothing | optimizer was built before the parameters existed, or `Parameter.Gradient` is `Nothing` because no input required gradient |
