' /********************************************************************************/
'  循环层：SimpleRNN / LSTM / GRU 的序列任务与形状。
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Keras = Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras

Namespace suites

    Module RecurrentTests

        Sub Run()
            Call DebugAudit.Mark("recurrent tests started")

            Call ParityTask("SimpleRNN")
            Call ParityTask("LSTM")
            Call ParityTask("GRU")
            Call ReturnSequencesShape()
        End Sub

        Private Sub ParityTask(kind As String)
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
            Dim model As Keras.Sequential

            Select Case kind
                Case "SimpleRNN"
                    model = New Keras.Sequential(
                        New Keras.layers.SimpleRNN(8),
                        New Keras.layers.Dense(1, "sigmoid"))
                Case "LSTM"
                    model = New Keras.Sequential(
                        New Keras.layers.LSTM(8),
                        New Keras.layers.Dense(1, "sigmoid"))
                Case Else
                    model = New Keras.Sequential(
                        New Keras.layers.GRU(8),
                        New Keras.layers.Dense(1, "sigmoid"))
            End Select

            Call model.Compile(New Keras.optimizers.Adam(0.05), Keras.losses.create("mse"))

            Dim history As Keras.History = model.Fit(x, y, epochs:=60, batchSize:=32, verbose:=False)
            Dim loss As Double = history.GetValues("loss").Last()
            Dim predicted As Tensor = model.Predict(x)
            Dim correct As Integer = 0

            For i As Integer = 0 To count - 1
                If (predicted.Data(i) >= 0.5) = (labels(i) >= 0.5) Then
                    correct += 1
                End If
            Next

            Dim accuracy As Double = correct / CDbl(count)

            Call DebugAudit.Test(loss < 0.15, $"{kind} 奇偶任务: 最终 loss={loss:F6} 应小于 0.15")
            Call DebugAudit.Test(accuracy > 0.9, $"{kind} 奇偶任务: 准确率={accuracy:F4} 应大于 0.9")
        End Sub

        Private Sub ReturnSequencesShape()
            Dim gru As New Keras.layers.GRU(4, returnSequences:=True)
            Dim shape As Integer() = gru.ComputeOutputShape(New Integer() {-1, 5, 1})

            Call DebugAudit.Test(shape.SequenceEqual(New Integer() {-1, 5, 4}),
                                 $"GRU return_sequences: 形状应为 [-1,5,4]，实际 [{String.Join(", ", shape)}]")

            Dim x As New Tensor(New Double() {
                0.1, -0.2, 0.3, -0.4, 0.5,
                -0.1, 0.2, -0.3, 0.4, -0.5}, 2, 5, 1)
            Dim y As Keras.Variable = gru.Invoke(New Keras.Variable(x))

            Call DebugAudit.Test(y.Shape.SequenceEqual(New Integer() {2, 5, 4}),
                                 $"GRU return_sequences: 输出形状应为 [2,5,4]，实际 [{String.Join(", ", y.Shape)}]")
            Call DebugAudit.Test(gru.CollectWeights("").Count() = 4,
                                 $"GRU: reset_after=True 应有 4 个权重，实际 {gru.CollectWeights("").Count()}")

            Dim lstm As New Keras.layers.LSTM(3)
            Call DebugAudit.Test(lstm.CollectWeights("").Count() = 0, "LSTM: 构建前不应有权重")

            Dim probe As New Keras.Variable(New Tensor(New Double() {0.1, 0.2, 0.3, 0.4, 0.5}, 1, 5, 1))
            Dim output As Keras.Variable = lstm.Invoke(probe)

            Call DebugAudit.Test(output.Shape.SequenceEqual(New Integer() {1, 3}),
                                 $"LSTM: 输出形状应为 [1,3]，实际 [{String.Join(", ", output.Shape)}]")
            Call DebugAudit.Test(lstm.CollectWeights("").Count() = 3,
                                 $"LSTM: 应有 kernel/recurrent_kernel/bias 三个权重，实际 {lstm.CollectWeights("").Count()}")
        End Sub

    End Module

End Namespace
