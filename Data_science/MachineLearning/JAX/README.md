# Microsoft.VisualBasic.MachineLearning.JAX

A JAX-inspired transformation library for sciBASIC#. It is a JAX-compatible
subset, not an XLA implementation.

## Features

- reverse-mode autodiff: `Grad`, `Vjp`
- forward-mode autodiff: `Jvp`
- IR JIT: trace to a flat SSA `jaxpr`, run safe passes, cache by shape/dtype/pytree signature, interpret the cached IR
- leading-axis `VMap` with pytree `in_axes` (leaf-wise `0` or `Nothing`)
- CPU data-parallel `PMap` (single logical device; multi-GPU collectives are reserved for a future adapter)
- Float64 and Float32 arrays backed by the existing TensorFlow tensor runtime
- explicit `IJaxBackend`; default backend is CPU SIMD
- no dependency on `PyTorch` or `ILCuda`

`Jit` is IR-level staged execution. It is not XLA and does not claim XLA's
kernel fusion or native code generation.

## Usage

```vb
Imports Microsoft.VisualBasic.MachineLearning.Jax.Api
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Dim x = Jax.Array({1.0, 2.0, 3.0}, {3})

Dim loss As JaxFunction =
    Function(args As Object())
        Return Ops.ReduceSum(Ops.Power(args(0), 2.0), Nothing, keepdims:=False)
    End Function

Dim grad = DirectCast(Jax.Grad(loss).Invoke({x}), JaxArray)
' [2, 4, 6]
```

During tracing, inputs are `Tracer` values rather than concrete arrays. User
functions should pass arguments directly to `Ops` functions instead of
`DirectCast`-ing them to `JaxArray`. A future release can make tracers a public
array-like abstraction; the current contract is intentional and documented.

### vmap

```vb
Dim rowLoss As JaxFunction =
    Function(args As Object())
        Return Ops.ReduceSum(args(0), Nothing, keepdims:=False)
    End Function

Dim rows = Jax.VMap(rowLoss, {0}).Invoke({x})
```

For a pytree input, `in_axes` may be an `Object()` whose leaves are integers or
`Nothing` in flatten order. The current implementation maps leading axis `0`.

### jit

```vb
Dim compiled = Jax.JitCompiled(loss)
Dim value1 = compiled.Invoke({x})
Dim value2 = compiled.Invoke({x})

Console.WriteLine(compiled.CompileCount)  ' 1
Console.WriteLine(compiled.CacheHitCount) ' 1
```

The cache key includes pytree structure, leaf shape/dtype/device and backend
name. A different shape, dtype or backend creates a new compiled entry.

### transform composition

The following compositions are covered by tests:

```vb
Jax.Jit(Jax.VMap(Jax.Grad(loss, 0), {0, Nothing}))
Jax.VMap(Jax.Jit(Jax.Grad(loss, 0)), {0, Nothing})
```

### backend switching

`JaxContext` owns backend instances; it does not modify the global
`Tensor.computeKernel`.

```vb
Using JaxContext.Use(New CpuSimdBackend())
    ' all transforms in this scope use this backend instance
End Using
```

A future `MachineLearning/JAX.ILCuda` project should:

- reference `JAX` and `ILCudaTensor`;
- implement `IJaxBackend` by wrapping `CudaTensor` / `CudaTensorF`;
- own device residency and synchronization;
- keep multi-device support behind `IDeviceMesh` and `ICollectiveOps`.

No changes to the JAX core should be required.

## Limitations

- no XLA/StableHLO/MLIR and no native CPU machine code;
- no multi-GPU `pmap`, NCCL/MPI or collectives yet;
- no data-dependent `cond`/`while_loop`; VB `If`/`For` is trace-time static control flow;
- no `custom_vjp` / `custom_jvp`, complex numbers, fp16 or a full JAX primitive library;
- `MatMul` and `Transpose` are currently two-dimensional;
- initial `VMap` maps leading axis `0` only;
- `Jvp`/`Vjp` currently require concrete arrays; `Grad` supports nested IR calls.

## Build and test

```bash
dotnet build "MachineLearning/JAX/JAX.vbproj" -c Debug
dotnet run --project "MachineLearning/JAX/test/JAXTests.vbproj" -c Debug
```

The test executable writes `jax-test-report.json` through `DebugAudit` and exits
with code `0` only when all checks pass.
