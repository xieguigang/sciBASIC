' /********************************************************************************/
'  存档：Sequential / Functional 的 .keras 往返，子类化模型的权重往返。
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Keras = Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
Imports std = System.Math

Namespace suites

    Module SerializationTests

        Sub Run()
            Call DebugAudit.Mark("serialization tests started")

            Call SequentialRoundTrip()
            Call FunctionalRoundTrip()
            Call ConvModelRoundTrip()
            Call RecurrentRoundTrip()
            Call SubclassedWeightsRoundTrip()
        End Sub

        Private Function Artifacts(name As String) As String
            Dim dir As String = Path.Combine(AppContext.BaseDirectory, "artifacts")
            Call Directory.CreateDirectory(dir)
            Return Path.Combine(dir, name)
        End Function

        Private Sub SequentialRoundTrip()
            Dim x As Tensor = TrainingTests.XorData()
            Dim y As Tensor = TrainingTests.XorLabels()
            Dim model As New Keras.Sequential(
                New Keras.layers.Dense(8, "tanh"),
                New Keras.layers.Dense(1, "sigmoid"))

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"),
                               New Keras.metrics.Metric() {New Keras.metrics.MeanSquaredErrorMetric()})
            Call model.Fit(x, y, epochs:=200, batchSize:=4, shuffle:=False, verbose:=False)

            Dim before As Tensor = model.Predict(x)
            Dim path As String = Artifacts("xor-sequential.keras")
            Call model.Save(path)

            Call DebugAudit.Test(File.Exists(path), "Sequential 存档: 应生成 .keras 文件")
            Call DebugAudit.Test(new FileInfo(path).Length > 0, "Sequential 存档: 文件不应为空")

            Dim loaded As Keras.Model = Keras.saving.LoadModel(path)
            Call DebugAudit.Test(TypeOf loaded Is Keras.Sequential, "Sequential 存档: 加载后类型应为 Sequential")
            Call DebugAudit.Test(loaded.IsCompiled, "Sequential 存档: 编译信息应一并恢复")

            Dim after As Tensor = loaded.Predict(x)
            Dim diff As Double = MaxDiff(before, after)

            Call DebugAudit.Test(diff < 1.0E-12,
                                 $"Sequential 存档: 加载前后预测应完全一致，最大差 {diff:E3}")
            Call DebugAudit.Test(loaded.TrainableParameterCount = model.TrainableParameterCount,
                                 "Sequential 存档: 参数数量应一致")
        End Sub

        Private Sub FunctionalRoundTrip()
            Dim inputs As Keras.Variable = Keras.models.Input({3})
            Dim hidden As Keras.Variable = New Keras.layers.Dense(5, "relu").Invoke(inputs)
            Dim outputs As Keras.Variable = New Keras.layers.Dense(2, "softmax").Invoke(hidden)
            Dim model As New Keras.FunctionalModel({inputs}, {outputs})

            Dim x As New Tensor(New Double() {
                0.1, 0.2, 0.3,
                -0.4, 0.5, -0.6}, 2, 3)
            Dim before As Tensor = model.Predict(x)

            Dim path As String = Artifacts("functional.keras")
            Call model.Save(path)

            Dim loaded As Keras.Model = Keras.saving.LoadModel(path)
            Call DebugAudit.Test(TypeOf loaded Is Keras.FunctionalModel,
                                 "函数式存档: 加载后类型应为 FunctionalModel")

            Dim after As Tensor = loaded.Predict(x)
            Dim diff As Double = MaxDiff(before, after)

            Call DebugAudit.Test(diff < 1.0E-12,
                                 $"函数式存档: 加载前后预测应完全一致，最大差 {diff:E3}")
        End Sub

        Private Sub ConvModelRoundTrip()
            Dim data(2 * 64 - 1) As Double

            For i As Integer = 0 To data.Length - 1
                data(i) = System.Math.Sin(i * 0.37) * 0.5 + 0.5
            Next

            Dim x As New Tensor(data, 2, 8, 8, 1)
            Dim model As New Keras.Sequential(
                New Keras.layers.Conv2D(2, 3, 1, "same", "relu"),
                New Keras.layers.BatchNormalization(),
                New Keras.layers.MaxPooling2D(2),
                New Keras.layers.AveragePooling2D(2, 1, "same"),
                New Keras.layers.GlobalAveragePooling2D(),
                New Keras.layers.Dense(2, "softmax"))

            Dim before As Tensor = model.Predict(x)
            Dim path As String = Artifacts("conv.keras")
            Call model.Save(path)

            Dim loaded As Keras.Model = Keras.saving.LoadModel(path)
            Dim after As Tensor = loaded.Predict(x)
            Dim diff As Double = MaxDiff(before, after)

            Call DebugAudit.Test(diff < 1.0E-12,
                                 $"卷积存档: 加载前后预测应完全一致，最大差 {diff:E3}")
            Call DebugAudit.Test(loaded.CollectWeights("").Count() = model.CollectWeights("").Count(),
                                 "卷积存档: 权重数量应一致（含 BatchNorm 滑动统计量）")
        End Sub

        Private Sub RecurrentRoundTrip()
            Dim data As Double() = {
                0.1, -0.2, 0.3, -0.4, 0.5,
                -0.1, 0.2, -0.3, 0.4, -0.5}
            Dim x As New Tensor(data, 2, 5, 1)
            Dim model As New Keras.Sequential(
                New Keras.layers.LSTM(4),
                New Keras.layers.Dense(1, "sigmoid"))

            Dim before As Tensor = model.Predict(x)
            Dim path As String = Artifacts("lstm.keras")
            Call model.Save(path)

            Dim loaded As Keras.Model = Keras.saving.LoadModel(path)
            Dim after As Tensor = loaded.Predict(x)
            Dim diff As Double = MaxDiff(before, after)

            Call DebugAudit.Test(diff < 1.0E-12,
                                 $"LSTM 存档: 加载前后预测应完全一致，最大差 {diff:E3}")
            Call DebugAudit.Test(loaded.CollectWeights("").Count() = 5,
                                 $"LSTM 存档: 应有 5 个权重，实际 {loaded.CollectWeights(String.Empty).Count()}")
        End Sub

        Private Sub SubclassedWeightsRoundTrip()
            Dim x As Tensor = TrainingTests.XorData()
            Dim model As New XorSubclassModel()

            ' 先用一次预测完成构建，再保存权重
            Call model.Predict(x)

            Dim path As String = Artifacts("xor-subclassed.weights")
            Call model.SaveWeights(path)
            Call DebugAudit.Test(File.Exists(path), "子类化权重: 应生成权重文件")

            Dim before As Tensor = model.Predict(x)
            Dim target As New XorSubclassModel()

            Call target.Predict(x)
            Call target.LoadWeights(path)

            Dim after As Tensor = target.Predict(x)
            Dim diff As Double = MaxDiff(before, after)

            Call DebugAudit.Test(diff < 1.0E-12,
                                 $"子类化权重: 加载前后预测应完全一致，最大差 {diff:E3}")
        End Sub

        Private Function MaxDiff(a As Tensor, b As Tensor) As Double
            If Not a.Shape.SequenceEqual(b.Shape) Then
                Return Double.PositiveInfinity
            End If

            Dim result As Double = 0.0

            For i As Integer = 0 To a.Length - 1
                result = std.Max(result, std.Abs(a.Data(i) - b.Data(i)))
            Next

            Return result
        End Function

    End Module

End Namespace
