# Autograd: Variable, Parameter, Tape, Functions

Source: `g:\GCModeller\src\runtime\sciBASIC#\Data_science\MachineLearning\PyTorch\autograd\`
(`Variable.vb`, `Tape.vb`, `Broadcast.vb`, `Functions.vb`). Namespace `Microsoft.VisualBasic.MachineLearning.PyTorch.autograd`.

## Type Model

```
Tensor (TensorFlow.vbproj)      numeric storage only: Double(), Shape, Rank, Length, IsVariable, Gradient field
  ^
Variable                        Tensor + RequiresGrad + Gradient + Creator (TapeNode)
  ^
Parameter                       Variable + Name + DType (PT.PtElementType, default Float32)
```

`Variable` does not re-implement numerics; it answers three questions: what is the value (`Data`), where does the gradient accumulate (`Gradient`), which closure reverses this op (`Creator`).

## Creating Variables

```vbnet
Dim x As New Variable(New Tensor(values, 4, 3))          ' requiresGrad defaults to False
Dim w As New Variable(New Tensor(values, 4, 3), requiresGrad:=True)
Dim p As New Parameter(Tensor.RandNormal({8, 4}), "weight")   ' requiresGrad defaults to True
```

Facade shortcuts (`Torch` module in the root namespace) always produce `requiresGrad = False`:

| Call | Result |
|---|---|
| `Torch.Zeros(ParamArray shape)` / `Ones` | zero/one `Variable` |
| `Torch.Full(shape As Integer(), value As Double)` | filled `Variable` (shape is an array, not `ParamArray`) |
| `Torch.Eye(size)` | identity matrix |
| `Torch.Arange(start, stop, stepSize:=1)` | half-open range |
| `Torch.Linspace(start, stop, count)` | closed interval, `count > 0` |
| `Torch.Rand(ParamArray shape)` | uniform `[0,1)` from the module RNG |
| `Torch.Randn(ParamArray shape)` | standard normal (Box-Muller) from the module RNG |
| `Torch.TensorOf(values, ParamArray shape)` | wraps `New Tensor(values, shape)` (array cloned) |
| `Torch.FromTensor(tensor, requiresGrad:=False)` | wraps an existing tensor |

`Torch.ManualSeed(seed)` reseeds the module-level `Random` used by `Rand`, `Randn`, `Linear`/`Conv2d`/`Embedding` initialization and `Dropout`. Default seed is `20240101`.

## Variable Surface

| Member | Meaning |
|---|---|
| `Data As Tensor` | numeric tensor |
| `Shape As Integer()`, `Rank`, `Length` | shape introspection |
| `RequiresGrad As Boolean` | settable; switching to `True` also sets `Data.IsVariable = True` |
| `Gradient As Tensor` | `Nothing` until a backward pass writes into it |
| `HasGradient As Boolean` | `Gradient IsNot Nothing` |
| `IsLeaf As Boolean` | `Creator Is Nothing AndAlso RequiresGrad` |
| `Detach()` | new `Variable` sharing the same buffer, `requiresGrad = False` (no copy) |
| `ToTensor()` | returns the underlying tensor |
| `ZeroGrad()` | sets `Gradient = Nothing` |
| `Backward(Optional gradient As Tensor = Nothing)` | see below |
| `AccumulateGradient(g)` | `Friend`; adds `g` into `Gradient` (assigns on first call, `computeKernel.Add` afterwards) |

`Backward` rules:

- Throws `InvalidOperationException` when `RequiresGrad = False`.
- Without an argument, requires `Length = 1` (scalar loss) and seeds with `Tensor.Ones(Shape)`.
- With an argument, the shape must equal `Shape` exactly, otherwise `ArgumentException`.
- Runs `Tape.ExecuteBackward` only when `Creator IsNot Nothing`.
- Repeated calls without `ZeroGrad` accumulate into leaf `.Gradient`, which is the documented PyTorch behaviour and the test `TestGradientAccumulation` asserts it.

## Tape Semantics

`Friend Module Tape` — internal, not usable from consumer projects.

- `Recording` is `<ThreadStatic>` (defaults to `True` per thread); `SetRecording(Boolean)` flips it.
- `NextOrder()` is an `Interlocked` sequence number; larger means closer to the loss.
- `Attach(result, inputs, op, backward)` returns the result unchanged when not recording or when no input requires gradient. Otherwise it sets `result.RequiresGrad = True`, creates a `TapeNode` (`Op`, `Inputs`, `Output`, `Backward`, `Order`) and returns the result.
- `ExecuteBackward(root)` walks the graph with an explicit `Stack` + `HashSet`, sorts nodes by `Order` descending, invokes each closure with `node.Output.Gradient`, then calls `node.Output.ClearGradient()` so intermediate gradients never leak into a second backward pass.

Consequences: leaf gradients survive backward; intermediate `.Gradient` does not; the graph is retained on the `Variable`s, so calling `Backward` again on the same forward result re-runs the same closures.

## No-Grad Scope

```vbnet
Using Torch.NoGrad()
    Dim y = model.Forward(x)      ' no tape nodes, y.RequiresGrad = False
End Using
```

`Torch.IsGradEnabled` mirrors `Tape.Recording`. The scope restores the previous flag, so nesting is safe. Use it for inference, metrics and finite-difference probing.

## Operator Catalog (`autograd.Functions`)

All operators return a new `Variable`; when recording is off or no input requires gradient, they degrade to plain tensor math.

| Function | Signature notes | Forward | Backward |
|---|---|---|---|
| `Add` / `Subtract` | broadcast via `BroadcastShape` | elementwise | `SumToShape`; `Subtract` negates for `b` |
| `Multiply` | broadcast | elementwise | `g*b`, `g*a`, reduced to each shape |
| `Divide` | broadcast | `a/b` | `g/b`; for `b`: `-g*result/b` |
| `Negate`, `Abs` | — | `-x`, absolute value | `-g`; `g*sign(x)` |
| `Power` | `(x, exponent As Double)` | `x^e` | `e*x^(e-1)*g` (exponent not differentiable) |
| `MatMul` | 2-D only | matrix product | `g·bᵀ`, `aᵀ·g` |
| `Transpose` | 2-D only | `aᵀ` | `gᵀ` |
| `Sum` | `(x, axis?, keepdims:=False)` | scalar when `axis` omitted | broadcast/expand back to input shape |
| `Mean` | same | divides by axis length or `Length` | `g/count` expanded |
| `Reshape` | `(x, shape)`; element count must match | row-major reinterpretation | reshape gradient back |
| `Exp`, `Log`, `Sqrt` | — | `eˣ`, `ln x`, `√x` | `g*eˣ`, `g/x`, `g/(2√x)` |
| `Tanh`, `Sigmoid` | — | — | `g*(1-t²)`, `g*y*(1-y)` |
| `Relu`, `LeakyRelu(negativeSlope:=0.01)`, `Elu(alpha:=1.0)`, `Gelu` | — | kernel ops | slope masks; GELU uses the tanh approximation derivative |
| `Softmax`, `LogSoftmax` | `(x, axis:=-1)` | kernel ops | closed-form using the forward output |
| `Conv2D` | `(x, weight, bias?, stride:=1, padding:=0)`; `x` is `[N,H,W,C]`, `weight` is `[outC,inC,kH,kW]` | kernel convolution | `Conv2DBackwardInput/Filter/Bias`, weight grad converted back to torch layout |
| `MaxPool2D` | `(x, size, stride:=0, padding:=0)`; `stride <= 0` means `size` | kernel pooling with `argMax` | routed through `argMax` |
| `Embedding` | `(weight [num,dim], indices As Integer())` | row gather, bounds-checked | scatter-add rows |
| `LayerNorm` | `(x, gamma, beta, normalizedShape, eps:=1.0E-05)`; `gamma`/`beta` may be `Nothing` | per-row mean/variance + affine | full layer-norm backward incl. gamma/beta grads |
| `CrossEntropy` | `(logits [N,C], labels As Integer(), reduction string)` — `mean` or `sum` | stable log-softmax + NLL, scalar output | `(p - onehot)*scale*g` |
| `MseLoss` | `(prediction, target, reduction string)` — `mean` or `sum`; shapes must match | scalar MSE | `±2*scale*g*diff` for both operands |

`reduction` accepts only `mean` and `sum`; anything else throws `NotSupportedException`.

## Broadcasting Helper (Friend)

`autograd.Broadcast` exists because `TensorComputeBase.MapBinary` requires identical shapes:

- `SizeOf(shape)` — element count with 32-bit capacity check.
- `StridesOf(shape)` — row-major strides.
- `NormalizeAxis(axis, rank)` — resolves negative axes.
- `BroadcastShape(a, b)` — NumPy right-aligned max-per-axis, throws on incompatible shapes.
- `BroadcastTo(t, shape)` / `SumToShape(gradient, shape)` — forward expansion and gradient reduction.
- `ExpandAxis(gradient, axis, shape)` — restores a reduced axis.
- `SignOf(t)` — derivative mask for `Abs`.

Broadcast indices are computed manually in row-major order on purpose: `Tensor.Item(indexes)` follows a column-major path (`Get1DInd`) and would disagree with `GetFlatIndex`.

## Adding a New Differentiable Operator

New ops must live inside this assembly (`PyTorch.vbproj`) because `Tape` and `Broadcast` are `Friend`. Add a `Public Function` to `autograd/Functions.vb` and follow the existing pattern:

```vbnet
''' <summary>逐元素正弦（示例）。</summary>
Public Function Sin(x As Variable) As Variable
    Dim result As Tensor = Kernel.Sin(x.Data)
    Dim slope As Tensor = Kernel.Cos(x.Data)

    Return Make(result, {x}, "Sin",
                Sub(g) Call AddGrad(x, Kernel.Multiply(g, slope)))
End Function
```

- `Make(data, inputs, op, backward)` builds the output `Variable` and calls `Tape.Attach`.
- `AddGrad(input, gradient)` skips constants and accumulates into `input`.
- Capture forward intermediates in the closure (`result`, `argMax`, probabilities) instead of storing a context object.
- Verify with a finite-difference check (`references/testing.md`); tolerance used by the existing suite is `1E-05` relative error at `epsilon = 1E-06`.

## Known Constraints

- `Tensor` storage is double precision only; there is no dtype-carrying tensor in memory.
- Gradient tensors produced by operators are fresh allocations, but the first `AccumulateGradient` call assigns the passed tensor directly (no clone) — do not mutate a gradient in place.
- `Detach()` and `Torch.FromTensor` share the buffer with the source tensor; `New Tensor(values, shape)` clones.
- Integer-valued tensors are `Double()`; embedding indices and labels are rounded/validated at the boundary.
