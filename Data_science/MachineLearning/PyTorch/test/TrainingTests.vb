Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.optim
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace Tests

    ''' <summary>端到端训练：线性可分二分类 + 交叉熵 + Adam / SGD。</summary>
    Public Module TrainingTests

        Public Sub Run()
            Call Console.WriteLine("== 端到端训练")

            Call TrainWith("adam", Function(parameters) New Adam(parameters, learningRate:=0.05), 120)
            Call TrainWith("sgd", Function(parameters) New SGD(parameters, learningRate:=0.5), 200)
            Call TestNoGrad()
        End Sub

        Private Sub TrainWith(label As String, factory As Func(Of IEnumerable(Of Parameter), Optimizer),
                              epochs As Integer)
            Try
                Call Torch.ManualSeed(99)

                Dim model As New Sequential(New Linear(2, 8), New ReLU(), New Linear(8, 2))
                Dim optimizer As Optimizer = factory(model.Parameters())
                Dim criterion As New CrossEntropyLoss()
                Dim inputs As Double()() = Nothing
                Dim labels As Integer() = Nothing

                Call BuildData(inputs, labels)

                Dim values As Double() = inputs.SelectMany(Function(row) row).ToArray()
                Dim x As New Variable(New Tensor(values, inputs.Length, 2), requiresGrad:=False)

                Dim first As Double = 0.0
                Dim last As Double = 0.0

                For epoch As Integer = 1 To epochs
                    Call optimizer.ZeroGrad()

                    Dim loss As Variable = criterion.Compute(model.Forward(x), labels)

                    Call loss.Backward()
                    Call optimizer.[Step]()

                    If epoch = 1 Then
                        first = loss.Data.Data(0)
                    End If

                    last = loss.Data.Data(0)
                Next

                Dim predicted As Tensor = model.Forward(x).Data
                Dim correct As Integer = 0

                For i As Integer = 0 To labels.Length - 1
                    Dim left As Double = predicted.Data(i * 2)
                    Dim right As Double = predicted.Data(i * 2 + 1)
                    Dim predictedLabel As Integer = If(left >= right, 0, 1)

                    If predictedLabel = labels(i) Then
                        correct += 1
                    End If
                Next

                Call DebugAudit.Test(correct = labels.Length,
                                     $"{label}: 训练后应当全部分对，实际 {correct}/{labels.Length}")
                Call DebugAudit.Test(last < first * 0.5,
                                     $"{label}: 损失应当显著下降（{first:F4} → {last:F4}）")
                Call DebugAudit.Test(Not Double.IsNaN(last) AndAlso Not Double.IsInfinity(last),
                                     $"{label}: 最终损失必须是有限值")

                Call DebugAudit.Mark($"[train] {label}", $"loss {first:F4} → {last:F4}, acc {correct}/{labels.Length}")
                Call Console.WriteLine($"  [ok] {label}: loss {first:F4} → {last:F4}, acc {correct}/{labels.Length}")

            Catch ex As Exception
                Call DebugAudit.Test(False, $"{label}: 训练异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {label}: {ex.Message}")
            End Try
        End Sub

        ''' <summary>
        ''' 两类线性可分数据（类别 0 中心为 (-1,-1)，类别 1 中心为 (1,1)）+ 确定性抖动。
        ''' </summary>
        Private Sub BuildData(ByRef inputs As Double()(), ByRef labels As Integer())
            Dim rows As New List(Of Double())()
            Dim classes As New List(Of Integer)()
            Dim state As Long = 12345L

            For c As Integer = 0 To 1
                For i As Integer = 0 To 19
                    state = (state * 1103515245L + 12345L) And &H7FFFFFFFL
                    Dim noise1 As Double = (state Mod 1000L) / 1000.0 * 0.4 - 0.2
                    state = (state * 1103515245L + 12345L) And &H7FFFFFFFL
                    Dim noise2 As Double = (state Mod 1000L) / 1000.0 * 0.4 - 0.2
                    Dim center As Double = If(c = 0, -1.0, 1.0)

                    Call rows.Add({center + noise1, center + noise2})
                    Call classes.Add(c)
                Next
            Next

            inputs = rows.ToArray()
            labels = classes.ToArray()
        End Sub

        Private Sub TestNoGrad()
            Try
                Call Torch.ManualSeed(5)

                Dim model As New Sequential(New Linear(3, 4), New ReLU(), New Linear(4, 2))
                Dim x As Variable = Fixtures.MakeVariable({2, 3}, 61, requiresGrad:=False)
                Dim enabledInside As Boolean
                Dim output As Variable

                Using scope = Torch.NoGrad()
                    enabledInside = Torch.IsGradEnabled
                    output = model.Forward(x)
                End Using

                Call DebugAudit.Test(Not enabledInside, "no_grad 作用域内 IsGradEnabled 应当为 False")
                Call DebugAudit.Test(Torch.IsGradEnabled, "离开 no_grad 作用域后应当恢复录制")
                Call DebugAudit.Test(Not output.RequiresGrad, "no_grad 下的前向结果不应需要梯度")
                Call DebugAudit.Test(output.Shape(1) = 2, "no_grad 下的前向结果形状应当正常")

                Call Console.WriteLine("  [ok] no_grad 作用域")
            Catch ex As Exception
                Call DebugAudit.Test(False, $"no_grad 测试异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {ex.Message}")
            End Try
        End Sub

    End Module

End Namespace
