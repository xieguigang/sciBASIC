' /********************************************************************************/
'  FP32：(1) dtype 分派与梯度 (2) XOR (3) 卷积 (4) LSTM (5) 函数式 (6) 存档往返
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Keras = Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
Imports std = System.Math

Namespace suites

    Module Fp32Tests

        Sub Run()
            Call DebugAudit.Mark("fp32 tests started")

            Try
                Call Keras.backend.set_floatx(Keras.DType.Float32)
                Call DispatchAndGradient()
                Call XorFp32()
                Call ConvFp32()
                Call RecurrentFp32()
                Call FunctionalFp32()
                Call SerializationFp32()
            Finally
                Call Keras.backend.set_floatx(Keras.DType.Float64)
            End Try
        End Sub

        Private Sub DispatchAndGradient()
            Dim a As New Keras.Variable(
                TensorF.FromDoubles(New Double() {1, 2, 3, 4}, {2, 2}), requiresGrad:=True)
            Dim b As New Keras.Variable(
                TensorF.FromDoubles(New Double() {0.5, -0.5, 0.25, 0.75}, {2, 2}))

            Call DebugAudit.Test(a.DType = Keras.DType.Float32, "FP32: Variable 应记录 Float32")
            Call DebugAudit.Test(a.Data Is Nothing,
                                 "FP32: 单精度 Variable 的 Data(Tensor) 应为 Nothing")

            Dim y As Keras.Variable = Keras.ops.mean(Keras.ops.square(Keras.ops.add(a, b)))

            Call DebugAudit.Test(y.DType = Keras.DType.Float32, "FP32: ops 结果应保持 Float32")
            Call y.Backward()

            Call DebugAudit.Test(a.GradientF IsNot Nothing, "FP32: 反向传播应产生单精度梯度")

            ' y = mean((a+b)^2) -> da = 2*(a+b)/4
            Dim lhs As Double() = {1, 2, 3, 4}
            Dim rhs As Double() = {0.5, -0.5, 0.25, 0.75}
            Dim analytic As Single() = a.GradientF.Data
            Dim maxDiff As Double = 0.0

            For i As Integer = 0 To 3
                maxDiff = std.Max(maxDiff, std.Abs(analytic(i) - 2.0 * (lhs(i) + rhs(i)) / 4.0))
            Next

            Call DebugAudit.Test(maxDiff < 1.0E-06, $"FP32: 梯度误差 {maxDiff:E3} 应小于 1E-6")
        End Sub

        Private Sub XorFp32()
            Dim x As Tensor = TrainingTests.XorData()
            Dim y As Tensor = TrainingTests.XorLabels()
            Dim model As New Keras.Sequential(
                New Keras.layers.Dense(8, "tanh"),
                New Keras.layers.Dense(1, "sigmoid"))

            Call DebugAudit.Test(model.DType = Keras.DType.Float32,
                                 "FP32 XOR: set_floatx 后模型默认精度应为 Float32")

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))

            Dim history As Keras.History = model.Fit(x, y, epochs:=600, batchSize:=4,
                                                    shuffle:=False, verbose:=False)
            Dim loss As Double = history.GetValues("loss").Last()
            Dim predicted As Tensor = model.Predict(x)
            Dim correct As Integer = 0

            For i As Integer = 0 To 3
                If (predicted.Data(i) >= 0.5) = (y.Data(i) >= 0.5) Then
                    correct += 1
                End If
            Next

            Call DebugAudit.Test(loss < 0.05, $"FP32 XOR: 最终 loss={loss:F6} 应小于 0.05")
            Call DebugAudit.Test(correct = 4, $"FP32 XOR: 4 个样本应全部正确，实际 {correct}")

            Dim weight As Keras.Weight = model.Layers(0).OwnWeights(0)
            Call DebugAudit.Test(weight.DType = Keras.DType.Float32, "FP32 XOR: 权重应为 Float32")
            Call DebugAudit.Test(weight.DataF IsNot Nothing, "FP32 XOR: 权重应持有 TensorF")
        End Sub

        Private Sub ConvFp32()
            Dim rng As New Random(11)
            Dim count As Integer = 120
            Dim data(count * 64 - 1) As Double
            Dim labels(count - 1) As Integer

            For i As Integer = 0 To count - 1
                Dim label As Integer = If(i Mod 2, 1, 0)
                Dim line As Integer = rng.Next(8)
                labels(i) = label

                For r As Integer = 0 To 7
                    For c As Integer = 0 To 7
                        Dim value As Double = 0.05 * rng.NextDouble()

                        If label = 0 AndAlso c = line Then
                            value += 1.0
                        End If

                        If label = 1 AndAlso r = line Then
                            value += 1.0
                        End If

                        data((i * 64 + r * 8) + c) = value
                    Next
                Next
            Next

            Dim x As New Tensor(data, count, 8, 8, 1)
            Dim model As New Keras.Sequential(
                Keras.DType.Float32,
                New Keras.layers.Conv2D(2, 3, 1, "same", "relu"),
                New Keras.layers.MaxPooling2D(2),
                New Keras.layers.Flatten(),
                New Keras.layers.Dense(2, "softmax"))

            Call model.Compile(New Keras.optimizers.Adam(0.01),
                               Keras.losses.create("sparse_categorical_crossentropy"),
                               New Keras.metrics.Metric() {New Keras.metrics.Accuracy()})

            Dim history As Keras.History = model.Fit(x, labels, epochs:=30, batchSize:=32,
                                                    validationSplit:=0.25, verbose:=False)
            Dim valAccuracy As Double = history.GetValues("val_accuracy").Last()

            Call DebugAudit.Test(valAccuracy > 0.85, $"FP32 卷积: 验证准确率={valAccuracy:F4} 应大于 0.85")
            Call DebugAudit.Test(model.DType = Keras.DType.Float32,
                                 "FP32 卷积: 显式 dtype 构造的模型应为 Float32")
        End Sub

        Private Sub RecurrentFp32()
            Dim rng As New Random(19)
            Dim count As Integer = 100
            Dim steps As Integer = 5
            Dim data(count * steps - 1) As Double
            Dim labels(count - 1) As Double

            For i As Integer = 0 To count - 1
                Dim positives As Integer = 0

                For t As Integer = 0 To steps - 1
                    Dim value As Double = If(rng.NextDouble() < 0.5, -1.0, 1.0)
                    data(i * steps + t) = value

                    If value > 0 Then
                        positives += 1
                    End If
                Next

                labels(i) = If(positives Mod 2 = 1, 1.0, 0.0)
            Next

            Dim x As New Tensor(data, count, steps, 1)
            Dim y As New Tensor(labels, count, 1)
            Dim model As New Keras.Sequential(
                Keras.DType.Float32,
                New Keras.layers.LSTM(8),
                New Keras.layers.Dense(1, "sigmoid"))

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))

            Dim history As Keras.History = model.Fit(x, y, epochs:=40, batchSize:=32, verbose:=False)
            Dim loss As Double = history.GetValues("loss").Last()
            Dim predicted As Tensor = model.Predict(x)
            Dim correct As Integer = 0

            For i As Integer = 0 To count - 1
                If (predicted.Data(i) >= 0.5) = (labels(i) >= 0.5) Then
                    correct += 1
                End If
            Next

            Dim accuracy As Double = correct / CDbl(count)

            Call DebugAudit.Test(loss < 0.25, $"FP32 LSTM: 最终 loss={loss:F6} 应小于 0.25")
            Call DebugAudit.Test(accuracy > 0.85, $"FP32 LSTM: 准确率={accuracy:F4} 应大于 0.85")
        End Sub

        Private Sub FunctionalFp32()
            Dim x As Tensor = TrainingTests.XorData()
            Dim y As Tensor = TrainingTests.XorLabels()

            Dim inputs As Keras.Variable = Keras.models.Input({2}, dtype:=Keras.DType.Float32)
            Dim hidden As Keras.Variable = New Keras.layers.Dense(8, "tanh").Invoke(inputs)
            Dim outputs As Keras.Variable = New Keras.layers.Dense(1, "sigmoid").Invoke(hidden)
            Dim model As New Keras.FunctionalModel({inputs}, {outputs})

            Call DebugAudit.Test(model.DType = Keras.DType.Float32,
                                 "FP32 函数式: 模型精度应跟随输入")

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))

            Dim history As Keras.History = model.Fit(x, y, epochs:=600, batchSize:=4,
                                                    shuffle:=False, verbose:=False)
            Dim loss As Double = history.GetValues("loss").Last()

            Call DebugAudit.Test(loss < 0.05, $"FP32 函数式 XOR: 最终 loss={loss:F6} 应小于 0.05")
        End Sub

        Private Sub SerializationFp32()
            Dim x As Tensor = TrainingTests.XorData()
            Dim y As Tensor = TrainingTests.XorLabels()
            Dim model As New Keras.Sequential(
                Keras.DType.Float32,
                New Keras.layers.Dense(8, "tanh"),
                New Keras.layers.Dense(1, "sigmoid"))

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))
            Call model.Fit(x, y, epochs:=100, batchSize:=4, shuffle:=False, verbose:=False)

            Dim before As Tensor = model.Predict(x)
            Dim dir As String = IO.Path.Combine(AppContext.BaseDirectory, "artifacts")
            Call IO.Directory.CreateDirectory(dir)
            Dim path As String = IO.Path.Combine(dir, "xor-fp32.keras")
            Call model.Save(path)

            Dim loaded As Keras.Model = Keras.saving.LoadModel(path)
            Dim after As Tensor = loaded.Predict(x)
            Dim maxDiff As Double = 0.0

            For i As Integer = 0 To before.Length - 1
                maxDiff = std.Max(maxDiff, std.Abs(before.Data(i) - after.Data(i)))
            Next

            Call DebugAudit.Test(loaded.DType = Keras.DType.Float32, "FP32 存档: 加载后模型精度应为 Float32")

            Dim weight As Keras.Weight = loaded.TrainableWeights(0)
            Call DebugAudit.Test(weight.DType = Keras.DType.Float32, "FP32 存档: 权重应恢复为 Float32")
            Call DebugAudit.Test(maxDiff < 1.0E-05, $"FP32 存档: 预测最大差 {maxDiff:E3} 应小于 1E-5")
        End Sub

    End Module

End Namespace
