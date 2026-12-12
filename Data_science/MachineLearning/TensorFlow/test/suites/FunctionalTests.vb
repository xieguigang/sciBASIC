' /********************************************************************************/
'  函数式 API：单输入、多输入合并、共享层、拓扑执行。
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Keras = Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras

Namespace suites

    Module FunctionalTests

        Sub Run()
            Call DebugAudit.Mark("functional tests started")

            Call SingleInputGraph()
            Call MultiInputAdd()
            Call SharedLayer()
        End Sub

        Private Sub SingleInputGraph()
            Dim x As Tensor = New Tensor(New Double() {0, 0, 0, 1, 1, 0, 1, 1}, 4, 2)
            Dim y As Tensor = New Tensor(New Double() {0, 1, 1, 0}, 4, 1)

            Dim inputs As Keras.Variable = Keras.models.Input({2})
            Dim hidden As Keras.Variable = New Keras.layers.Dense(8, "tanh").Invoke(inputs)
            Dim outputs As Keras.Variable = New Keras.layers.Dense(1, "sigmoid").Invoke(hidden)
            Dim model As New Keras.FunctionalModel({inputs}, {outputs})

            Call DebugAudit.Test(model.CollectWeights("").Count() = 4,
                                 "函数式: 两层 Dense 应产生 4 个权重")

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))

            Dim history As Keras.History = model.Fit(x, y, epochs:=600, batchSize:=4,
                                                    shuffle:=False, verbose:=False)
            Dim loss As Double = history.GetValues("loss").Last()

            Call DebugAudit.Test(loss < 0.05, $"函数式 XOR: 最终 loss={loss:F6} 应小于 0.05")

            Dim predicted As Tensor = model.Predict(x)
            Dim correct As Integer = 0

            For i As Integer = 0 To 3
                If (predicted.Data(i) >= 0.5) = (y.Data(i) >= 0.5) Then
                    correct += 1
                End If
            Next

            Call DebugAudit.Test(correct = 4, $"函数式 XOR: 4 个样本应全部正确，实际 {correct}")
        End Sub

        Private Sub MultiInputAdd()
            Dim inputsA As Keras.Variable = Keras.models.Input({4})
            Dim inputsB As Keras.Variable = Keras.models.Input({4})
            Dim left As Keras.Variable = New Keras.layers.Dense(4, "tanh").Invoke(inputsA)
            Dim right As Keras.Variable = New Keras.layers.Dense(4, "tanh").Invoke(inputsB)
            Dim merged As Keras.Variable = New Keras.layers.Add().Invoke(left, right)
            Dim outputs As Keras.Variable = New Keras.layers.Dense(1, "sigmoid").Invoke(merged)
            Dim model As New Keras.FunctionalModel({inputsA, inputsB}, {outputs})

            Call DebugAudit.Test(model.InputTensors.Count = 2, "多输入: 应记录 2 个输入张量")
            Call DebugAudit.Test(model.CollectWeights("").Count() = 6,
                                 $"多输入: 三个 Dense 应产生 6 个权重，实际 {model.CollectWeights("").Count()}")

            Dim a As New Keras.Variable(New Tensor(New Double() {0.1, 0.2, 0.3, 0.4}, 1, 4))
            Dim b As New Keras.Variable(New Tensor(New Double() {0.5, -0.1, 0.2, 0.0}, 1, 4))
            Dim predicted As Keras.Variable = model.Invoke(a, b)

            Call DebugAudit.Test(predicted.Shape.SequenceEqual(New Integer() {1, 1}),
                                 $"多输入: 输出形状应为 [1,1]，实际 [{String.Join(", ", predicted.Shape)}]")
        End Sub

        Private Sub SharedLayer()
            Dim inputsA As Keras.Variable = Keras.models.Input({3})
            Dim inputsB As Keras.Variable = Keras.models.Input({3})
            Dim sharedLayer As New Keras.layers.Dense(3, "tanh")
            Dim left As Keras.Variable = sharedLayer.Invoke(inputsA)
            Dim right As Keras.Variable = sharedLayer.Invoke(inputsB)
            Dim outputs As Keras.Variable = New Keras.layers.Concatenate(-1).Invoke(left, right)
            Dim model As New Keras.FunctionalModel({inputsA, inputsB}, {outputs})

            Call DebugAudit.Test(model.CollectWeights("").Count() = 2,
                                 $"共享层: 同一 Dense 复用两次只应产生 2 个权重，实际 {model.CollectWeights("").Count()}")

            Dim a As New Keras.Variable(New Tensor(New Double() {0.1, 0.2, 0.3}, 1, 3))
            Dim b As New Keras.Variable(New Tensor(New Double() {0.4, 0.5, 0.6}, 1, 3))
            Dim predicted As Keras.Variable = model.Invoke(a, b)

            Call DebugAudit.Test(predicted.Shape.SequenceEqual(New Integer() {1, 6}),
                                 $"共享层: 拼接后形状应为 [1,6]，实际 [{String.Join(", ", predicted.Shape)}]")
        End Sub

    End Module

End Namespace
