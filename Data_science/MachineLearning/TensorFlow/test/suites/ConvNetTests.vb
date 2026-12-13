' /********************************************************************************/
'  卷积 / 池化 / 归一化 / Embedding 层测试。
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Keras = Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras

Namespace suites

    Module ConvNetTests

        Sub Run()
            Call DebugAudit.Mark("conv tests started")

            Call StripeClassification()
            Call BatchNormNetwork()
            Call NormGradients()
            Call EmbeddingLayer()
        End Sub

        Private Sub MakeImages(count As Integer, ByRef x As Tensor, ByRef labels As Integer())
            Dim rng As New Random(11)
            Dim data(count * 64 - 1) As Double
            labels = New Integer(count - 1) {}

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

            x = New Tensor(data, count, 8, 8, 1)
        End Sub

        Private Sub StripeClassification()
            Dim x As Tensor = Nothing
            Dim labels As Integer() = Nothing
            Call MakeImages(120, x, labels)

            Dim model As New Keras.Sequential(
                New Keras.layers.Conv2D(2, 3, 1, "same", "relu"),
                New Keras.layers.MaxPooling2D(2),
                New Keras.layers.Flatten(),
                New Keras.layers.Dense(8, "relu"),
                New Keras.layers.Dense(2, "softmax"))

            Call DebugAudit.Test(model.ComputeOutputShape(New Integer() {-1, 8, 8, 1}).SequenceEqual(
                New Integer() {-1, 2}), "卷积网络: 输出形状应为 [-1,2]")

            Call model.Compile(New Keras.optimizers.Adam(0.01),
                               Keras.losses.create("sparse_categorical_crossentropy"),
                               New Keras.metrics.Metric() {New Keras.metrics.Accuracy()})

            Dim history As Keras.History = model.Fit(x, labels, epochs:=30, batchSize:=32,
                                                    validationSplit:=0.25, verbose:=False)
            Dim accuracy As Double = history.GetValues("accuracy").Last()
            Dim valAccuracy As Double = history.GetValues("val_accuracy").Last()

            Call DebugAudit.Test(accuracy > 0.9, $"卷积网络: 训练准确率={accuracy:F4} 应大于 0.9")
            Call DebugAudit.Test(valAccuracy > 0.85, $"卷积网络: 验证准确率={valAccuracy:F4} 应大于 0.85")
        End Sub

        Private Sub BatchNormNetwork()
            Dim rng As New Random(5)
            Dim count As Integer = 120
            Dim data(count * 2 - 1) As Double
            Dim labels(count - 1) As Integer

            For i As Integer = 0 To count - 1
                Dim label As Integer = If(i Mod 2, 1, 0)
                Dim center As Double = If(label = 0, -1.0, 1.0)

                data(i * 2) = center + (rng.NextDouble() - 0.5)
                data(i * 2 + 1) = center + (rng.NextDouble() - 0.5)
                labels(i) = label
            Next

            Dim x As New Tensor(data, count, 2)
            Dim model As New Keras.Sequential(
                New Keras.layers.Dense(8, "relu"),
                New Keras.layers.BatchNormalization(),
                New Keras.layers.Dense(2, "softmax"))

            Call model.Compile(New Keras.optimizers.Adam(0.02),
                               Keras.losses.create("sparse_categorical_crossentropy"),
                               New Keras.metrics.Metric() {New Keras.metrics.Accuracy()})

            Dim history As Keras.History = model.Fit(x, labels, epochs:=40, batchSize:=32,
                                                    validationSplit:=0.2, verbose:=False)
            Dim valAccuracy As Double = history.GetValues("val_accuracy").Last()

            Call DebugAudit.Test(valAccuracy > 0.85, $"BatchNorm: 验证准确率={valAccuracy:F4} 应大于 0.85")
            Call DebugAudit.Test(model.NonTrainableWeights.Count = 2,
                                 $"BatchNorm: 应有 2 个不可训练权重（滑动均值/方差），实际 {model.NonTrainableWeights.Count}")
        End Sub

        Private Sub NormGradients()
            Dim values As Double() = {0.3, -0.7, 1.1, 0.2, 0.5, -0.4}
            Dim shape As Integer() = {2, 3}

            Dim norm As New Keras.layers.BatchNormalization()
            Call norm.SetTraining(True)
            Call GradientCheck.Verify("batch norm", Function(x) Keras.ops.mean(norm.Invoke(x)), values, shape)

            Dim layerNorm As New Keras.layers.LayerNormalization()
            Call GradientCheck.Verify("layer norm", Function(x) Keras.ops.mean(layerNorm.Invoke(x)), values, shape)
        End Sub

        Private Sub EmbeddingLayer()
            Dim embedding As New Keras.layers.Embedding(6, 4)
            Dim ids As New Keras.Variable(New Tensor(New Double() {0, 2, 5, 1}, 2, 2))
            Dim y As Keras.Variable = embedding.Invoke(ids)

            Call DebugAudit.Test(y.Shape.SequenceEqual(New Integer() {2, 2, 4}),
                                 $"Embedding: 输出形状应为 [2,2,4]，实际 [{String.Join(", ", y.Shape)}]")

            Call Keras.ops.sum(y).Backward()

            Call DebugAudit.Test(embedding.Embeddings.HasGradient, "Embedding: 嵌入矩阵应收到梯度")
            Call DebugAudit.Test(embedding.Embeddings.Gradient.Data(0 * 4 + 0) <> 0.0,
                                 "Embedding: 被使用过的第 0 行应有非零梯度")
        End Sub

    End Module

End Namespace
