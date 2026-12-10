' /********************************************************************************/
'  Console demo: deterministic MLP training, evaluation and .pt round-trip.
'  Add a ProjectReference to PyTorch.vbproj (and Core.vbproj / TensorFlow.vbproj when
'  referenced explicitly); DebugAudit comes from Microsoft.VisualBasic.Core.
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.optim
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

''' <summary>
''' Two-class, two-feature MLP: shuffled mini-batch training with Adam, accuracy check,
''' then save -> reload -> verify through the PyTorch .pt state_dict format.
''' </summary>
Public Module MlpClassifierDemo

    Private Const Features As Integer = 2
    Private Const Classes As Integer = 2
    Private Const Samples As Integer = 120
    Private Const Epochs As Integer = 150
    Private Const BatchSize As Integer = 16

    Public Sub Main(args As String())
        Call DebugAudit.Reset()

        Dim checkpoint As String = Path.Combine(
            Path.GetTempPath(), $"scibasic_mlp_{Guid.NewGuid():N}.pt")

        Try
            Call Torch.ManualSeed(42)

            Dim values As Double() = Nothing
            Dim labels As Integer() = Nothing

            Call BuildData(values, labels)

            Dim model As New Sequential(
                New Linear(Features, 16),
                New ReLU(),
                New Linear(16, Classes))

            Dim criterion As New CrossEntropyLoss()
            Dim optimizer As New Adam(model.Parameters(), learningRate:=0.05)

            Call model.Train()

            Dim first As Double = 0.0
            Dim last As Double = 0.0

            Call Train(model, criterion, optimizer, values, labels, first, last)

            Call model.Eval()

            Dim predicted As Integer()

            Using Torch.NoGrad()
                predicted = ArgMaxRows(model.Forward(BuildBatch(values, 0, Samples)), Classes)
            End Using

            Dim accuracy As Double = CountCorrect(predicted, labels) / CDbl(Samples)

            Call DebugAudit.Test(last < first * 0.5,
                                 $"loss should drop by at least half: {first:F4} -> {last:F4}")
            Call DebugAudit.Test(accuracy >= 0.95,
                                 $"accuracy should reach 95% on separable data: {accuracy:P1}")

            Call model.Save(checkpoint)

            Dim info As PtArchiveInfo = PtFile.ReadInfo(checkpoint)

            Call DebugAudit.AreEqual(PtFile.SerializationVersion, info.Version,
                                     "archive should declare zip serialization version 3")
            Call DebugAudit.AreEqual(4, info.StorageCount,
                                     "two Linear layers should write four storages")

            Dim reloaded As New Sequential(
                New Linear(Features, 16),
                New ReLU(),
                New Linear(16, Classes))
            Dim report As PtLoadReport = reloaded.LoadStateDict(Torch.Load(checkpoint))

            Call DebugAudit.Test(report.IsPerfectMatch, $"reloaded keys should match: {report}")

            ' 参数默认按 float32 落盘，往返误差应在单精度量级内（不要断言严格相等）
            Dim weightDelta As Double = MaxAbsDifference(model.StateDict()("2.weight").Data,
                                                         reloaded.StateDict()("2.weight").Data)

            Call DebugAudit.Test(weightDelta <= 1.0E-06,
                                 $"reloaded weights should match within float32 precision, max|delta| = {weightDelta:E3}")

            Call DebugAudit.Mark("[demo] mlp",
                                 $"loss {first:F4} -> {last:F4}, accuracy {accuracy:P1}, {info.StorageCount} storages")
            Call Console.WriteLine($"  [ok] loss {first:F4} -> {last:F4}, accuracy {accuracy:P1}")

        Catch ex As Exception
            Call DebugAudit.Test(False, $"demo threw {ex.GetType().Name}: {ex.Message}")
            Call Console.WriteLine($"  [fail] {ex.Message}")
        Finally
            If File.Exists(checkpoint) Then
                Call File.Delete(checkpoint)
            End If
        End Try

        Dim reportFile As String = Path.Combine(AppContext.BaseDirectory, "mlp-demo-report.txt")

        Call DebugAudit.SaveReport(reportFile)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"report saved to: {reportFile}")
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Environment.ExitCode = If(DebugAudit.FailureCount = 0, 0, 1)
    End Sub

    ''' <summary>Shuffled mini-batch loop: ZeroGrad -> forward -> loss -> Backward -> Step.</summary>
    Private Sub Train(model As [Module], criterion As CrossEntropyLoss, optimizer As Optimizer,
                      values As Double(), labels As Integer(), ByRef first As Double, ByRef last As Double)
        Dim rng As New Random(42)
        Dim order As Integer() = Enumerable.Range(0, Samples).ToArray()

        For epoch As Integer = 1 To Epochs
            ' Fisher-Yates：与 Torch 的随机数序列无关，保证可复现
            For i As Integer = order.Length - 1 To 1 Step -1
                Dim j As Integer = rng.Next(i + 1)
                Dim swap As Integer = order(i)

                order(i) = order(j)
                order(j) = swap
            Next

            For start As Integer = 0 To Samples - 1 Step BatchSize
                Dim count As Integer = std.Min(BatchSize, Samples - start)
                Dim batch As Double() = New Double(count * Features - 1) {}
                Dim target(count - 1) As Integer

                For i As Integer = 0 To count - 1
                    Dim row As Integer = order(start + i)

                    For j As Integer = 0 To Features - 1
                        batch(i * Features + j) = values(row * Features + j)
                    Next

                    target(i) = labels(row)
                Next

                Call optimizer.ZeroGrad()

                Dim x As New Variable(New Tensor(batch, count, Features))
                Dim loss As Variable = criterion.Compute(model.Forward(x), target)

                Call loss.Backward()
                Call optimizer.[Step]()

                If first = 0.0 Then
                    first = loss.Data.Data(0)
                End If

                last = loss.Data.Data(0)
            Next
        Next
    End Sub

    ''' <summary>Two linearly separable clusters with deterministic jitter.</summary>
    Private Sub BuildData(ByRef values As Double(), ByRef labels As Integer())
        values = New Double(Samples * Features - 1) {}
        labels = New Integer(Samples - 1) {}
        Dim state As Long = 20240101L

        For i As Integer = 0 To Samples - 1
            Dim cls As Integer = i Mod Classes
            Dim center As Double = If(cls = 0, -1.0, 1.0)

            For j As Integer = 0 To Features - 1
                state = (state * 1103515245L + 12345L) And &H7FFFFFFFL
                values(i * Features + j) = center + (state Mod 1000L) / 1000.0 * 0.6 - 0.3
            Next

            labels(i) = cls
        Next
    End Sub

    Private Function BuildBatch(values As Double(), offset As Integer, count As Integer) As Variable
        Dim buffer(count * Features - 1) As Double

        Call Array.Copy(values, offset * Features, buffer, 0, count * Features)

        Return New Variable(New Tensor(buffer, count, Features))
    End Function

    ''' <summary>Row-wise argmax over a [N, classes] logits tensor (row-major storage).</summary>
    Private Function ArgMaxRows(logits As Variable, classes As Integer) As Integer()
        Dim rows As Integer = logits.Length \ classes
        Dim result(rows - 1) As Integer
        Dim data As Double() = logits.Data.Data

        For i As Integer = 0 To rows - 1
            Dim best As Integer = 0

            For c As Integer = 1 To classes - 1
                If data(i * classes + c) > data(i * classes + best) Then
                    best = c
                End If
            Next

            result(i) = best
        Next

        Return result
    End Function

    Private Function CountCorrect(predicted As Integer(), truth As Integer()) As Integer
        Dim correct As Integer = 0

        For i As Integer = 0 To truth.Length - 1
            If predicted(i) = truth(i) Then
                correct += 1
            End If
        Next

        Return correct
    End Function

    Private Function MaxAbsDifference(a As Double(), b As Double()) As Double
        If a Is Nothing OrElse b Is Nothing OrElse a.Length <> b.Length Then
            Return Double.PositiveInfinity
        End If

        Dim max As Double = 0.0

        For i As Integer = 0 To a.Length - 1
            Dim delta As Double = std.Abs(a(i) - b(i))

            If delta > max Then
                max = delta
            End If
        Next

        Return max
    End Function

End Module
