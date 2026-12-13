' /********************************************************************************/
'  训练端到端：Sequential / 子类化 / 稀疏标签 / 指标 / 早停。
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Keras = Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras

Namespace suites

    ''' <summary>子类化模型示例：显式注册子层。</summary>
    Public Class XorSubclassModel
        Inherits Keras.Model

        Private ReadOnly _hidden As Keras.layers.Dense
        Private ReadOnly _output As Keras.layers.Dense

        Public Sub New()
            _hidden = New Keras.layers.Dense(8, "tanh")
            _output = New Keras.layers.Dense(1, "sigmoid")
            Call RegisterLayer("hidden", _hidden)
            Call RegisterLayer("output", _output)
        End Sub

        Public Overrides Function [Call](x As Keras.Variable) As Keras.Variable
            Return _output.Invoke(_hidden.Invoke(x))
        End Function

    End Class

    Module TrainingTests

        Sub Run()
            Call DebugAudit.Mark("training tests started")

            Call XorSequential()
            Call XorSubclassed()
            Call SparseClassification()
            Call EarlyStoppingWorks()
        End Sub

        Friend Function XorData() As Tensor
            Return New Tensor(New Double() {0, 0, 0, 1, 1, 0, 1, 1}, 4, 2)
        End Function

        Friend Function XorLabels() As Tensor
            Return New Tensor(New Double() {0, 1, 1, 0}, 4, 1)
        End Function

        Private Sub XorSequential()
            Dim x As Tensor = XorData()
            Dim y As Tensor = XorLabels()
            Dim model As New Keras.Sequential(
                New Keras.layers.Dense(8, "tanh"),
                New Keras.layers.Dense(1, "sigmoid"))

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))

            Dim history As Keras.History = model.Fit(x, y, epochs:=600, batchSize:=4,
                                                    shuffle:=False, verbose:=False)
            Dim loss As Double = history.GetValues("loss").Last()

            Call DebugAudit.Test(history.Epoch.Count = 600, "Sequential: 应记录 600 轮日志")
            Call DebugAudit.Test(loss < 0.05, $"Sequential XOR: 最终 loss={loss:F6} 应小于 0.05")

            Dim predicted As Tensor = model.Predict(x)
            Dim correct As Integer = 0

            For i As Integer = 0 To 3
                Dim ok As Boolean = (predicted.Data(i) >= 0.5) = (y.Data(i) >= 0.5)

                If ok Then
                    correct += 1
                End If
            Next

            Call DebugAudit.Test(correct = 4, $"Sequential XOR: 4 个样本应全部预测正确，实际 {correct}")

            Call DebugAudit.Test(model.TrainableParameterCount = (2 * 8 + 8) + (8 * 1 + 1),
                                 $"Sequential XOR: 可训练参数应为 33，实际 {model.TrainableParameterCount}")
        End Sub

        Private Sub XorSubclassed()
            Dim x As Tensor = XorData()
            Dim y As Tensor = XorLabels()
            Dim model As New XorSubclassModel()

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))

            Dim history As Keras.History = model.Fit(x, y, epochs:=600, batchSize:=4,
                                                    shuffle:=False, verbose:=False)
            Dim loss As Double = history.GetValues("loss").Last()

            Call DebugAudit.Test(loss < 0.05, $"子类化 XOR: 最终 loss={loss:F6} 应小于 0.05")
            Call DebugAudit.Test(model.TrainableWeights.Count = 4,
                                 $"子类化 XOR: 应注册 4 个权重，实际 {model.TrainableWeights.Count}")
        End Sub

        Private Sub SparseClassification()
            ' 两类二维高斯点：类 0 以 (-1, -1) 为中心，类 1 以 (1, 1) 为中心
            Dim rng As New Random(7)
            Dim samples As Integer = 200
            Dim xData(samples * 2 - 1) As Double
            Dim labels(samples - 1) As Integer

            For i As Integer = 0 To samples - 1
                Dim label As Integer = If(i Mod 2, 1, 0)
                Dim center As Double = If(label = 0, -1.0, 1.0)

                xData(i * 2) = center + (rng.NextDouble() - 0.5)
                xData(i * 2 + 1) = center + (rng.NextDouble() - 0.5)
                labels(i) = label
            Next

            Dim x As New Tensor(xData, samples, 2)
            Dim model As New Keras.Sequential(
                New Keras.layers.Dense(8, "tanh"),
                New Keras.layers.Dense(2, "softmax"))

            Call model.Compile(New Keras.optimizers.Adam(0.02),
                               Keras.losses.create("sparse_categorical_crossentropy"),
                               New Keras.metrics.Metric() {New Keras.metrics.Accuracy()})

            Dim history As Keras.History = model.Fit(x, labels, epochs:=60, batchSize:=32,
                                                    validationSplit:=0.2, verbose:=False)
            Dim accuracy As Double = history.GetValues("accuracy").Last()
            Dim valAccuracy As Double = history.GetValues("val_accuracy").Last()
            Dim loss As Double = history.GetValues("loss").Last()

            Call DebugAudit.Test(loss < 0.25, $"稀疏分类: 训练 loss={loss:F6} 应小于 0.25")
            Call DebugAudit.Test(accuracy > 0.9, $"稀疏分类: 训练准确率={accuracy:F4} 应大于 0.9")
            Call DebugAudit.Test(valAccuracy > 0.85, $"稀疏分类: 验证准确率={valAccuracy:F4} 应大于 0.85")
            Call DebugAudit.Test(history.GetValues("val_loss").Length = 60,
                                 "验证集: 应记录 60 轮 val_loss")
        End Sub

        Private Sub EarlyStoppingWorks()
            Dim x As Tensor = XorData()
            Dim y As Tensor = XorLabels()
            Dim model As New Keras.Sequential(
                New Keras.layers.Dense(8, "tanh"),
                New Keras.layers.Dense(1, "sigmoid"))

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))

            Dim stopper As New Keras.EarlyStopping(monitor:="loss", patience:=3, minDelta:=1.0)
            Dim history As Keras.History = model.Fit(x, y, epochs:=100, batchSize:=4,
                                                    shuffle:=False, verbose:=False,
                                                    callbacks:=New Keras.Callback() {stopper})

            Call DebugAudit.Test(history.Epoch.Count < 100,
                                 $"早停: 只有 4 个样本时 loss 必然越过 minDelta=1，应提前停止（实际 {history.Epoch.Count} 轮）")
            Call DebugAudit.Test(history.Epoch.Count >= 3, "早停: 至少应训练数轮")
        End Sub

    End Module

End Namespace
