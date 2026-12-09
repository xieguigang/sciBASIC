Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports std = System.Math

Namespace Tests

    ''' <summary>
    ''' 有限差分梯度校验：解析梯度（autograd 反传）与中心差商必须一致。
    ''' </summary>
    Public Module GradCheck

        Private Const Epsilon As Double = 1.0E-06
        Private Const Tolerance As Double = 1.0E-05

        Public Sub Run()
            Call Console.WriteLine("== autograd 梯度校验（有限差分）")

            Call CheckElementwise()
            Call CheckBroadcast()
            Call CheckReductions()
            Call CheckMatrix()
            Call CheckActivations()
            Call CheckNormalization()
            Call CheckEmbedding()
            Call CheckLosses()
            Call CheckConvolution()
        End Sub

#Region "用例"

        Private Sub CheckElementwise()
            Dim x = Fixtures.MakePositiveVariable({3, 4}, 11)

            Call Check("exp", Function() Functions.Sum(Functions.Exp(x)), x)
            Call Check("log", Function() Functions.Sum(Functions.Log(x)), x)
            Call Check("sqrt", Function() Functions.Sum(Functions.Sqrt(x)), x)
            Call Check("divide", Function() Functions.Sum(Functions.Divide(x, Functions.Add(x, x))), x)
            Call Check("power", Function() Functions.Sum(Functions.Power(x, 2.5)), x)
            Call Check("negate", Function() Functions.Sum(Functions.Negate(x)), x)
        End Sub

        Private Sub CheckBroadcast()
            Dim x = Fixtures.MakeVariable({3, 4}, 12)
            Dim b = Fixtures.MakeVariable({4}, 13)

            Call Check("add broadcast", Function() Functions.Sum(Functions.Add(x, b)), x, b)
            Call Check("subtract broadcast", Function() Functions.Sum(Functions.Subtract(x, b)), x, b)
            Call Check("multiply broadcast", Function() Functions.Sum(Functions.Multiply(x, b)), x, b)
        End Sub

        Private Sub CheckReductions()
            Dim x = Fixtures.MakeVariable({3, 4}, 14)
            Dim w = Fixtures.MakeConstant({3, 4}, 15)
            Dim row = Fixtures.MakeConstant({3}, 16)

            Call Check("sum axis keepdims",
                       Function() Functions.Sum(Functions.Multiply(Functions.Sum(x, 1, keepdims:=True), w)), x)
            Call Check("sum axis",
                       Function() Functions.Sum(Functions.Multiply(Functions.Sum(x, 1), row)), x)
            Call Check("mean axis",
                       Function() Functions.Sum(Functions.Multiply(Functions.Mean(x, 1, keepdims:=True), w)), x)
            Call Check("reshape",
                       Function() Functions.Sum(Functions.Multiply(Functions.Reshape(x, {4, 3}), Fixtures.MakeConstant({4, 3}, 17))), x)
        End Sub

        Private Sub CheckMatrix()
            Dim a = Fixtures.MakeVariable({3, 4}, 18)
            Dim b = Fixtures.MakeVariable({4, 2}, 19)

            Call Check("matmul", Function() Functions.Sum(Functions.MatMul(a, b)), a, b)
            Call Check("transpose",
                       Function() Functions.Sum(Functions.Multiply(Functions.Transpose(a), Fixtures.MakeConstant({4, 3}, 20))), a)
        End Sub

        Private Sub CheckActivations()
            Dim x = Fixtures.MakeVariable({3, 4}, 21)

            Call Check("tanh", Function() Functions.Sum(Functions.Tanh(x)), x)
            Call Check("sigmoid", Function() Functions.Sum(Functions.Sigmoid(x)), x)
            Call Check("relu", Function() Functions.Sum(Functions.Relu(x)), x)
            Call Check("leaky_relu", Function() Functions.Sum(Functions.LeakyRelu(x, 0.1)), x)
            Call Check("elu", Function() Functions.Sum(Functions.Elu(x, 1.0)), x)
            Call Check("gelu", Function() Functions.Sum(Functions.Gelu(x)), x)

            Dim logits = Fixtures.MakeVariable({4, 3}, 22)
            Dim weights = Fixtures.MakeConstant({4, 3}, 23)

            Call Check("softmax",
                       Function() Functions.Sum(Functions.Multiply(Functions.Softmax(logits, 1), weights)), logits)
            Call Check("log_softmax",
                       Function() Functions.Sum(Functions.Multiply(Functions.LogSoftmax(logits, 1), weights)), logits)
        End Sub

        Private Sub CheckNormalization()
            Dim x = Fixtures.MakeVariable({3, 4}, 24)
            Dim gamma = Fixtures.MakeVariable({4}, 25)
            Dim beta = Fixtures.MakeVariable({4}, 26)

            Call Check("layer_norm",
                       Function() Functions.Sum(Functions.LayerNorm(x, gamma, beta, {4}, 1.0E-05)),
                       x, gamma, beta)
        End Sub

        Private Sub CheckEmbedding()
            Dim weight = Fixtures.MakeVariable({5, 3}, 27)

            Call Check("embedding",
                       Function() Functions.Sum(Functions.Embedding(weight, {0, 2, 4, 1})), weight)
        End Sub

        Private Sub CheckLosses()
            Dim logits = Fixtures.MakeVariable({4, 3}, 28)
            Dim prediction = Fixtures.MakeVariable({3, 2}, 29)
            Dim target = Fixtures.MakeVariable({3, 2}, 30)

            Call Check("cross_entropy", Function() Functions.CrossEntropy(logits, {0, 2, 1, 0}), logits)
            Call Check("mse_loss", Function() Functions.MseLoss(prediction, target), prediction, target)
        End Sub

        Private Sub CheckConvolution()
            Dim x = Fixtures.MakeVariable({2, 5, 5, 3}, 31)
            Dim weight = Fixtures.MakeVariable({4, 3, 3, 3}, 32)
            Dim bias = Fixtures.MakeVariable({4}, 33)

            Call Check("conv2d",
                       Function() Functions.Sum(Functions.Conv2D(x, weight, bias, 1, 1)),
                       x, weight, bias)

            Dim pooled = Fixtures.MakeVariable({2, 4, 4, 3}, 34)

            Call Check("max_pool2d",
                       Function() Functions.Sum(Functions.MaxPool2D(pooled, 2, 2, 0)), pooled)
        End Sub

#End Region

        ''' <summary>
        ''' 对一个标量函数做梯度校验：解析梯度 vs 中心差商。
        ''' </summary>
        ''' <param name="name">用例名</param>
        ''' <param name="forward">返回标量的前向函数</param>
        ''' <param name="inputs">需要校验梯度的输入</param>
        Friend Sub Check(name As String, forward As Func(Of Variable), ParamArray inputs As Variable())
            Try
                For Each input As Variable In inputs
                    Call input.ZeroGrad()
                Next

                Dim loss As Variable = forward()

                If loss.Length <> 1 Then
                    Call DebugAudit.Test(False, $"{name}: 梯度校验要求标量输出，实际有 {loss.Length} 个元素")
                    Return
                End If

                Call loss.Backward()

                Dim maxError As Double = 0.0
                Dim worst As String = ""

                For Each input As Variable In inputs
                    If input.Gradient Is Nothing Then
                        Call DebugAudit.Test(False, $"{name}: 形状 [{Fixtures.ShapeText(input.Shape)}] 的输入没有梯度")
                        Continue For
                    End If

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
                            Dim errorScale As Double = std.Max(1.0, std.Abs(numeric))
                            Dim errorValue As Double = std.Abs(analytic(i) - numeric) / errorScale

                            If errorValue > maxError Then
                                maxError = errorValue
                                worst = $"shape=[{Fixtures.ShapeText(input.Shape)}] index={i} " &
                                        $"analytic={analytic(i):E4} numeric={numeric:E4}"
                            End If
                        Next
                    End Using
                Next

                Call DebugAudit.Test(maxError < Tolerance,
                                     $"{name}: 梯度与有限差分不一致（最大相对误差 {maxError:E3}；{worst}）")
                Call DebugAudit.Mark($"[grad] {name}", $"max rel error {maxError:E3}")
                Call Console.WriteLine($"  [ok] {name}: max rel error {maxError:E3}")

            Catch ex As Exception
                Call DebugAudit.Test(False, $"{name}: 抛出异常 {ex.GetType().Name}: {ex.Message}")
                Call Console.WriteLine($"  [fail] {name}: {ex.Message}")
            End Try
        End Sub

    End Module

End Namespace
