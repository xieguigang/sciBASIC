' /********************************************************************************/
'  梯度校验：中心差分数值梯度 vs tape 解析梯度。
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Keras = Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
Imports std = System.Math

Namespace suites

    Module GradientCheck

        Private Const Epsilon As Double = 0.00001
        Private Const Tolerance As Double = 0.0001

        Sub Run()
            Call DebugAudit.Mark("gradient check started")

            Call CheckSquareMean()
            Call CheckBroadcastAdd()
            Call CheckMatMul()
            Call CheckSoftmax()
            Call CheckReduceSum()
            Call CheckRelu()
            Call CheckConv2D()
            Call CheckMaxPool2D()
            Call CheckAveragePool2D()
            Call CheckEmbedding()
        End Sub

        Private Sub CheckSquareMean()
            Dim x0 As Double() = {0.3, -0.7, 1.1, 0.2, 0.5, -0.4}
            Dim shape As Integer() = {2, 3}
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.square(x))
            Call Verify("square+mean", f, x0, shape)
        End Sub

        Private Sub CheckBroadcastAdd()
            Dim x0 As Double() = {0.3, -0.7, 1.1, 0.2, 0.5, -0.4}
            Dim shape As Integer() = {2, 3}
            Dim bias As Keras.Variable = New Keras.Variable(New Tensor(New Double() {0.1, -0.2, 0.4}, 1, 3))
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.square(Keras.ops.add(x, bias)))
            Call Verify("broadcast add", f, x0, shape)
        End Sub

        Private Sub CheckMatMul()
            Dim x0 As Double() = {0.3, -0.7, 1.1, 0.2, 0.5, -0.4}
            Dim shape As Integer() = {2, 3}
            Dim b As Keras.Variable = New Keras.Variable(New Tensor(New Double() {
                0.1, 0.2, -0.3, 0.4, 0.5, -0.6}, 3, 2))
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.matmul(Keras.ops.reshape(x, 2, 3), b))
            Call Verify("matmul", f, x0, shape)
        End Sub

        Private Sub CheckSoftmax()
            Dim x0 As Double() = {0.3, -0.7, 1.1, 0.2, 0.5, -0.4}
            Dim shape As Integer() = {2, 3}
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.square(
                    Keras.ops.softmax(Keras.ops.reshape(x, 2, 3), -1)))
            Call Verify("softmax", f, x0, shape)
        End Sub

        Private Sub CheckReduceSum()
            Dim x0 As Double() = {0.3, -0.7, 1.1, 0.2, 0.5, -0.4}
            Dim shape As Integer() = {2, 3}
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.sum(Keras.ops.square(x), 1))
            Call Verify("reduce sum", f, x0, shape)
        End Sub

        Private Sub CheckRelu()
            Dim x0 As Double() = {0.3, 0.7, 1.1, 0.2, 0.5, 0.4}
            Dim shape As Integer() = {2, 3}
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.square(Keras.ops.relu(x)))
            Call Verify("relu", f, x0, shape)
        End Sub

        Private Sub CheckConv2D()
            Dim x0 As Double() = {
                0.1, 0.2, 0.3, 0.4,
                0.5, 0.6, 0.7, 0.8,
                0.9, 1.0, 1.1, 1.2,
                1.3, 1.4, 1.5, 1.6}
            Dim shape As Integer() = {1, 4, 4, 1}
            Dim filters As Keras.Variable = New Keras.Variable(New Tensor(New Double() {
                0.1, -0.2, 0.3, -0.4, 0.5, -0.6, 0.7, -0.8, 0.9}, 3, 3, 1, 1))
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.conv2d(x, filters, Nothing, 1, 0))
            Call Verify("conv2d", f, x0, shape)
        End Sub

        Private Sub CheckMaxPool2D()
            Dim x0 As Double() = {
                0.1, 0.2, 0.3, 0.4,
                0.5, 0.6, 0.7, 0.8,
                0.9, 1.0, 1.1, 1.2,
                1.3, 1.4, 1.5, 1.6}
            Dim shape As Integer() = {1, 4, 4, 1}
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.max_pool2d(x, 2, 2, 0))
            Call Verify("max pool", f, x0, shape)
        End Sub

        Private Sub CheckAveragePool2D()
            Dim x0 As Double() = {
                0.1, 0.2, 0.3, 0.4,
                0.5, 0.6, 0.7, 0.8,
                0.9, 1.0, 1.1, 1.2,
                1.3, 1.4, 1.5, 1.6}
            Dim shape As Integer() = {1, 4, 4, 1}
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.average_pool2d(x, 2, 2, 0))
            Call Verify("average pool", f, x0, shape)
        End Sub

        Private Sub CheckEmbedding()
            Dim table0 As Double() = {
                0.1, 0.2, 0.3,
                0.4, 0.5, 0.6,
                0.7, 0.8, 0.9,
                1.0, 1.1, 1.2}
            Dim shape As Integer() = {4, 3}
            Dim ids As Double() = {0, 2, 2, 3}
            Dim f As Func(Of Keras.Variable, Keras.Variable) =
                Function(x) Keras.ops.mean(Keras.ops.embedding_lookup(x, ids))
            Call Verify("embedding lookup", f, table0, shape)
        End Sub

        Private Sub Verify(name As String, f As Func(Of Keras.Variable, Keras.Variable),
                           x0 As Double(), shape As Integer())
            Dim x As New Keras.Variable(New Tensor(x0, shape), requiresGrad:=True)
            Dim y As Keras.Variable = f(x)

            If y.Length <> 1 Then
                Call DebugAudit.Test(False, $"{name}: 目标函数必须返回标量，实际 Length={y.Length}")
                Return
            End If

            Call y.Backward()

            If Not x.HasGradient Then
                Call DebugAudit.Test(False, $"{name}: 输入没有收到梯度")
                Return
            End If

            Dim analytic As Double() = x.Gradient.Data
            Dim numeric As Double() = NumericGradient(f, x0, shape)
            Dim maxDiff As Double = 0.0
            Dim maxValue As Double = 0.0

            For i As Integer = 0 To analytic.Length - 1
                maxDiff = std.Max(maxDiff, std.Abs(analytic(i) - numeric(i)))
                maxValue = std.Max(maxValue, std.Abs(numeric(i)))
            Next

            Dim ok As Boolean = maxDiff <= Tolerance * std.Max(1.0, maxValue)

            Call DebugAudit.Test(ok, $"{name}: max|analytic-numeric|={maxDiff:E3} (解析梯度与数值梯度应一致)")
        End Sub

        Private Function NumericGradient(f As Func(Of Keras.Variable, Keras.Variable),
                                          x0 As Double(), shape As Integer()) As Double()
            Dim result(x0.Length - 1) As Double

            For i As Integer = 0 To x0.Length - 1
                Dim plus As Double() = CType(x0.Clone(), Double())
                Dim minus As Double() = CType(x0.Clone(), Double())

                plus(i) += Epsilon
                minus(i) -= Epsilon

                Dim yp As Double = f(New Keras.Variable(New Tensor(plus, shape))).Data.Data(0)
                Dim ym As Double = f(New Keras.Variable(New Tensor(minus, shape))).Data.Data(0)

                result(i) = (yp - ym) / (2.0 * Epsilon)
            Next

            Return result
        End Function

    End Module

End Namespace
