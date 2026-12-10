# Testing with DebugAudit

Repository rule: console-style test programs record results through `DebugAudit` and emit a report. Canonical implementations: `Microsoft.VisualBasic.Core/src/ApplicationServices/Debugger/DebugAudit.vb` and, for the pixelArtist tree, `g:\pixelArtist\src\framework\Microsoft.VisualBasic.Core\src\ApplicationServices\Debugger\DebugAudit.vb`.

## Reference Suite

`test/PyTorchTests.vbproj` is a plain console `Exe` (`StartupObject` = `test.Program`) that references `PyTorch.vbproj`, `TensorFlow.vbproj` and `Core.vbproj`. `PyTorch.vbproj` excludes the folder with `<Compile Remove="test\**" />` (also `EmbeddedResource` and `None`), so the test project can sit inside the library directory.

Runner (`test/Program.vb`):

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Debugging

Module Program
    Sub Main(args As String())
        Call DebugAudit.Reset()

        Call GradCheck.Run()
        Call ModuleTests.Run()
        Call InteropTests.Run()
        Call TrainingTests.Run()

        Dim report As String = IO.Path.Combine(AppContext.BaseDirectory, "pytorch-test-report.txt")

        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Environment.ExitCode = If(DebugAudit.FailureCount = 0, 0, 1)
    End Sub
End Module
```

Observed report: `pytorch-test-report.txt` holds `captures`, `failureCount` and timestamped `records` (each with `kind`, `message`, `sourceFile`, `line`, `member`, `succeeded`, `elapsedMs`). Exit code `0` means every assertion passed.

## Assertion API

| Member | Use |
|---|---|
| `Reset()` | clear records/captures at process start |
| `Test(condition, Optional msg)` | records pass/fail and returns the condition; the normal assertion |
| `Check(condition, Optional msg)` | records without returning |
| `Require(condition, msg)` | records and throws on failure (hard stop) |
| `AreEqual(Of T)(expected, actual, Optional msg)` | equality with diff text; works on arrays via `ValueText` |
| `CheckThrows(Of TException)(code As Action, Optional msg)` | asserts a specific exception type |
| `Mark(name, message)` | informational checkpoint; appears in `captures` as `name = "message"` |
| `Capture(name, value)` / `Capture(value)` | attach a value to the report using the caller expression as the name |
| `Snapshot(...)` / `Watch(name, func)` | bulk variable capture / timed execution |
| `Dump(includeRecords:=True)`, `ToJson(indent:=True)`, `SaveReport(path)` | output surfaces |
| `FailureCount`, `LastFailure`, `Records`, `MaxEvents`, `ThrowOnFailure` | state and configuration |

`DebugAudit` is a `Public Module` in `Microsoft.VisualBasic.ApplicationServices.Debugging`; import it and nothing else is required.

## Suite Pattern

Keep each suite a `Public Module` with a `Run()` entry and one `Private Sub` per scenario, each wrapped in `Try/Catch` so one broken scenario does not abort the rest:

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.optim

Public Module TrainingSuite

    Public Sub Run()
        Call Console.WriteLine("== training")

        Call TestConfidenceDrop()
        Call TestNoGradScope()
    End Sub

    Private Sub TestConfidenceDrop()
        Try
            Call Torch.ManualSeed(99)

            Dim model As New Sequential(New Linear(2, 8), New ReLU(), New Linear(8, 2))
            Dim optimizer As New Adam(model.Parameters(), learningRate:=0.05)
            Dim criterion As New CrossEntropyLoss()
            Dim inputs(159) As Double
            Dim labels(79) As Integer

            For i As Integer = 0 To 79
                Dim cls As Integer = i Mod 2
                Dim center As Double = If(cls = 0, -1.0, 1.0)
                Dim jitter As Double() = Fixtures.Pattern(2, 100 + i, 0.4)

                inputs(i * 2) = center + jitter(0)
                inputs(i * 2 + 1) = center + jitter(1)
                labels(i) = cls
            Next

            Dim x As New Variable(New Tensor(inputs, 80, 2))
            Dim first As Double = 0.0
            Dim last As Double = 0.0

            For epoch As Integer = 1 To 120
                Call optimizer.ZeroGrad()

                Dim loss As Variable = criterion.Compute(model.Forward(x), labels)

                Call loss.Backward()
                Call optimizer.[Step]()

                If epoch = 1 Then first = loss.Data.Data(0)
                last = loss.Data.Data(0)
            Next

            Call DebugAudit.Test(last < first * 0.5, $"loss should drop: {first:F4} -> {last:F4}")
            Call DebugAudit.Test(Not Double.IsNaN(last), "final loss must be finite")
            Call DebugAudit.Mark("[train] mlp", $"loss {first:F4} -> {last:F4}")
        Catch ex As Exception
            Call DebugAudit.Test(False, $"training threw {ex.GetType().Name}: {ex.Message}")
        End Try
    End Sub

End Module
```

Additional conventions used by the existing suites:

- Print one `[ok]` / `[fail]` line per scenario in addition to the audit record.
- Prefix `Mark` names by area (`[grad]`, `[module]`, `[interop]`, `[train]`) so `captures` reads like a summary table.
- Skip optional external fixtures explicitly instead of failing:

  ```vbnet
  If Not File.Exists(path) Then
      Call Console.WriteLine($"  [skip] {path}")
      Return
  End If
  ```
- Use deterministic data generators (LCG with a fixed seed) rather than `Random`, so failures reproduce.

## Finite-Difference Gradient Check

`test/GradCheck.vb` validates every operator: analytic gradient from `Backward()` versus a central difference of the scalar loss, with `Epsilon = 1E-06` and relative tolerance `1E-05`.

Recipe for a new operator:

```vbnet
Friend Sub Check(name As String, forward As Func(Of Variable), ParamArray inputs As Variable())
    For Each input As Variable In inputs
        Call input.ZeroGrad()
    Next

    Dim loss As Variable = forward()

    If loss.Length <> 1 Then
        Call DebugAudit.Test(False, $"{name}: scalar output required")
        Return
    End If

    Call loss.Backward()

    Dim maxError As Double = 0.0

    For Each input As Variable In inputs
        Dim analytic As Double() = input.Gradient.Data
        Dim values As Double() = input.Data.Data

        Using Torch.NoGrad()
            For i As Integer = 0 To values.Length - 1
                Dim saved As Double = values(i)

                values(i) = saved + Epsilon
                Call input.Data.MarkHostModified()
                Dim plus As Double = forward().Data.Data(0)

                values(i) = saved - Epsilon
                Call input.Data.MarkHostModified()
                Dim minus As Double = forward().Data.Data(0)

                values(i) = saved
                Call input.Data.MarkHostModified()

                Dim numeric As Double = (plus - minus) / (2.0 * Epsilon)
                Dim errorValue As Double = Math.Abs(analytic(i) - numeric) / Math.Max(1.0, Math.Abs(numeric))

                If errorValue > maxError Then maxError = errorValue
            Next
        End Using
    Next

    Call DebugAudit.Test(maxError < 1.0E-05, $"{name}: gradient mismatch ({maxError:E3})")
End Sub
```

Rules that make this reliable:

- Recompute `forward()` inside `Torch.NoGrad()` — otherwise the perturbed pass builds tape nodes.
- Call `Tensor.MarkHostModified()` after every in-place array write; cached device buffers otherwise serve stale values.
- Zero the input gradients before each case; `Backward` accumulates.
- Keep the perturbation magnitude small but above `1E-8`; `1E-6` matches the existing tolerance.
- Verify shape-sensitive ops with their real ranks (conv/pool need 4-D `[N,H,W,C]`, embedding needs integer-valued weights).

## Deterministic Fixtures

`test/Fixtures.vb` provides the shared helpers: `SizeOf(shape)`, `Pattern(count, seed, scale, offset)` (LCG in `[-1,1]`), `MakeVariable`, `MakePositiveVariable` (for `Log`/`Sqrt`/division), `MakeConstant`, `MaxAbsDifference`, `ShapeText`. Reuse the same approach instead of random data when a test asserts numeric thresholds.

## Project-Level Checks

- Rebuild the library and the test `Exe`; a type rename in `nn` breaks every suite.
- Run the report and confirm `failureCount = 0`; the process exit code is the gate for CI.
- When adding an operator, extend `GradCheck.Run()` so the new closure is exercised; when adding a layer, extend `ModuleTests` naming/shape assertions.
