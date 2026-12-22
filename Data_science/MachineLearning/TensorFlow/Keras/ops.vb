' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/ops.vb
'
'  可微算子。每个算子都做两件事：用 Tensor.computeKernel 算出前向数值，
'  再用闭包把「给定上游梯度如何写回各输入」挂到 GradientTape 上。
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute
Imports std = System.Math

Namespace Keras

    ''' <summary>
    ''' Keras 风格的可微算子集合。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 所有算子都接受并返回 <see cref="Variable"/>，因此在 <see cref="GradientTape"/> 的
    ''' 录制作用域内调用会自动建图。自定义层只需要调用这些算子，不必手写反向传播。
    ''' </para>
    ''' <para>
    ''' 逐元素算子实现了 NumPy 式广播（<see cref="KerasBackend.BroadcastShape"/>）：
    ''' 前向把较小操作数展开，反向把梯度沿被广播维度累加回去。
    ''' </para>
    ''' </remarks>
    Public Module ops

        Private Function Kernel() As ITensorCompute
            Return Tensor.computeKernel
        End Function

        Private Function EnsureNumerical(v As Variable, opName As String) As Variable
            If v Is Nothing Then
                Throw New ArgumentNullException(opName)
            End If

            If v.IsSymbolic Then
                Throw New InvalidOperationException(
                    $"符号张量不能参与数值运算（算子 {opName}）；请先构建模型再调用")
            End If

            Return v
        End Function

        Private Function Constant(value As Tensor) As Variable
            Return New Variable(value, requiresGrad:=False)
        End Function

#Region "逐元素算术"

        ''' <summary>逐元素加法（支持广播）。</summary>
        Public Function add(a As Variable, b As Variable) As Variable
            If a.DType = DType.Float32 AndAlso b.DType = DType.Float32 Then Return opsF.add(a, b)
            Call EnsureNumerical(a, NameOf(a))
            Call EnsureNumerical(b, NameOf(b))

            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As Tensor = KerasBackend.BroadcastTo(a.Data, shape)
            Dim cb As Tensor = KerasBackend.BroadcastTo(b.Data, shape)
            Dim result As New Variable(Kernel().Add(ca, cb))

            Return GradientTape.Attach(result, {a, b}, "Add",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(KerasBackend.SumToShape(g, a.Shape))
                    If b.RequiresGrad Then b.AccumulateGradient(KerasBackend.SumToShape(g, b.Shape))
                End Sub)
        End Function

        ''' <summary>逐元素加法（标量）。</summary>
        Public Function add(a As Variable, scalar As Double) As Variable
            If a.DType = DType.Float32 Then Return opsF.add(a, scalar)
            Return add(a, Constant(Tensor.Scalar(scalar)))
        End Function

        ''' <summary>逐元素减法（支持广播）。</summary>
        Public Function subtract(a As Variable, b As Variable) As Variable
            If a.DType = DType.Float32 AndAlso b.DType = DType.Float32 Then Return opsF.subtract(a, b)
            Call EnsureNumerical(a, NameOf(a))
            Call EnsureNumerical(b, NameOf(b))

            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As Tensor = KerasBackend.BroadcastTo(a.Data, shape)
            Dim cb As Tensor = KerasBackend.BroadcastTo(b.Data, shape)
            Dim result As New Variable(Kernel().Subtract(ca, cb))

            Return GradientTape.Attach(result, {a, b}, "Subtract",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(KerasBackend.SumToShape(g, a.Shape))
                    If b.RequiresGrad Then
                        b.AccumulateGradient(KerasBackend.SumToShape(Kernel().Negate(g), b.Shape))
                    End If
                End Sub)
        End Function

        ''' <summary>逐元素减法（标量）。</summary>
        Public Function subtract(a As Variable, scalar As Double) As Variable
            If a.DType = DType.Float32 Then Return opsF.subtract(a, scalar)
            Return subtract(a, Constant(Tensor.Scalar(scalar)))
        End Function

        ''' <summary>逐元素减法（标量在前）。</summary>
        Public Function subtract(scalar As Double, b As Variable) As Variable
            If b.DType = DType.Float32 Then Return opsF.subtract(scalar, b)
            Return subtract(Constant(Tensor.Scalar(scalar)), b)
        End Function

        ''' <summary>逐元素乘法（支持广播）。</summary>
        Public Function multiply(a As Variable, b As Variable) As Variable
            If a.DType = DType.Float32 AndAlso b.DType = DType.Float32 Then Return opsF.multiply(a, b)
            Call EnsureNumerical(a, NameOf(a))
            Call EnsureNumerical(b, NameOf(b))

            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As Tensor = KerasBackend.BroadcastTo(a.Data, shape)
            Dim cb As Tensor = KerasBackend.BroadcastTo(b.Data, shape)
            Dim result As New Variable(Kernel().Multiply(ca, cb))

            Return GradientTape.Attach(result, {a, b}, "Multiply",
                Sub(g As Tensor)
                    If a.RequiresGrad Then
                        a.AccumulateGradient(KerasBackend.SumToShape(Kernel().Multiply(g, cb), a.Shape))
                    End If
                    If b.RequiresGrad Then
                        b.AccumulateGradient(KerasBackend.SumToShape(Kernel().Multiply(g, ca), b.Shape))
                    End If
                End Sub)
        End Function

        ''' <summary>逐元素乘法（标量）。</summary>
        Public Function multiply(a As Variable, scalar As Double) As Variable
            If a.DType = DType.Float32 Then Return opsF.multiply(a, scalar)
            Return multiply(a, Constant(Tensor.Scalar(scalar)))
        End Function

        ''' <summary>逐元素除法（支持广播）。</summary>
        Public Function divide(a As Variable, b As Variable) As Variable
            If a.DType = DType.Float32 AndAlso b.DType = DType.Float32 Then Return opsF.divide(a, b)
            Call EnsureNumerical(a, NameOf(a))
            Call EnsureNumerical(b, NameOf(b))

            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As Tensor = KerasBackend.BroadcastTo(a.Data, shape)
            Dim cb As Tensor = KerasBackend.BroadcastTo(b.Data, shape)
            Dim result As New Variable(Kernel().Divide(ca, cb))

            Return GradientTape.Attach(result, {a, b}, "Divide",
                Sub(g As Tensor)
                    If a.RequiresGrad Then
                        a.AccumulateGradient(KerasBackend.SumToShape(Kernel().Divide(g, cb), a.Shape))
                    End If
                    If b.RequiresGrad Then
                        Dim q As Tensor = Kernel().Divide(ca, Kernel().Square(cb))
                        Dim d As Tensor = Kernel().Negate(Kernel().Multiply(g, q))
                        b.AccumulateGradient(KerasBackend.SumToShape(d, b.Shape))
                    End If
                End Sub)
        End Function

        ''' <summary>逐元素除法（标量）。</summary>
        Public Function divide(a As Variable, scalar As Double) As Variable
            If a.DType = DType.Float32 Then Return opsF.divide(a, scalar)
            Return divide(a, Constant(Tensor.Scalar(scalar)))
        End Function

        ''' <summary>逐元素除法（标量在分子）。</summary>
        Public Function divide(scalar As Double, b As Variable) As Variable
            If b.DType = DType.Float32 Then Return opsF.divide(scalar, b)
            Return divide(Constant(Tensor.Scalar(scalar)), b)
        End Function

        ''' <summary>逐元素取负。</summary>
        Public Function negative(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.negative(a)
            Dim result As New Variable(Kernel().Negate(a.Data))

            Return GradientTape.Attach(result, {a}, "Negate",
                Sub(g As Tensor)
                    If a.RequiresGrad Then
                        a.AccumulateGradient(Kernel().Negate(g))
                    End If
                End Sub)
        End Function

        ''' <summary>逐元素取最大值。</summary>
        Public Function maximum(a As Variable, b As Variable) As Variable
            If a.DType = DType.Float32 AndAlso b.DType = DType.Float32 Then Return opsF.maximum(a, b)
            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As Tensor = KerasBackend.BroadcastTo(a.Data, shape)
            Dim cb As Tensor = KerasBackend.BroadcastTo(b.Data, shape)
            Dim result As New Variable(Kernel().Maximum(ca, cb))
            Dim xa As Double() = ca.Data, xb As Double() = cb.Data

            Return GradientTape.Attach(result, {a, b}, "Maximum",
                Sub(g As Tensor)
                    Dim ga(g.Length - 1) As Double
                    Dim gb(g.Length - 1) As Double

                    For i As Integer = 0 To g.Length - 1
                        If xa(i) >= xb(i) Then
                            ga(i) = g.Data(i)
                        Else
                            gb(i) = g.Data(i)
                        End If
                    Next

                    If a.RequiresGrad Then a.AccumulateGradient(KerasBackend.SumToShape(Tensor.Wrap(ga, shape), a.Shape))
                    If b.RequiresGrad Then b.AccumulateGradient(KerasBackend.SumToShape(Tensor.Wrap(gb, shape), b.Shape))
                End Sub)
        End Function

        ''' <summary>逐元素取最小值。</summary>
        Public Function minimum(a As Variable, b As Variable) As Variable
            If a.DType = DType.Float32 AndAlso b.DType = DType.Float32 Then Return opsF.minimum(a, b)
            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As Tensor = KerasBackend.BroadcastTo(a.Data, shape)
            Dim cb As Tensor = KerasBackend.BroadcastTo(b.Data, shape)
            Dim result As New Variable(Kernel().Minimum(ca, cb))
            Dim xa As Double() = ca.Data, xb As Double() = cb.Data

            Return GradientTape.Attach(result, {a, b}, "Minimum",
                Sub(g As Tensor)
                    Dim ga(g.Length - 1) As Double
                    Dim gb(g.Length - 1) As Double

                    For i As Integer = 0 To g.Length - 1
                        If xa(i) <= xb(i) Then
                            ga(i) = g.Data(i)
                        Else
                            gb(i) = g.Data(i)
                        End If
                    Next

                    If a.RequiresGrad Then a.AccumulateGradient(KerasBackend.SumToShape(Tensor.Wrap(ga, shape), a.Shape))
                    If b.RequiresGrad Then b.AccumulateGradient(KerasBackend.SumToShape(Tensor.Wrap(gb, shape), b.Shape))
                End Sub)
        End Function

#End Region

#Region "标量一元函数"

        ''' <summary>exp(x)。</summary>
        Public Function exp(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.exp(a)
            Dim y As Tensor = Kernel().Exp(a.Data)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "Exp",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(Kernel().Multiply(g, y))
                End Sub)
        End Function

        ''' <summary>log(x)。</summary>
        Public Function log(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.log(a)
            Dim result As New Variable(Kernel().Log(a.Data))

            Return GradientTape.Attach(result, {a}, "Log",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(Kernel().Divide(g, a.Data))
                End Sub)
        End Function

        ''' <summary>sqrt(x)。</summary>
        Public Function sqrt(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.sqrt(a)
            Dim y As Tensor = Kernel().Sqrt(a.Data)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "Sqrt",
                Sub(g As Tensor)
                    If a.RequiresGrad Then
                        a.AccumulateGradient(Kernel().Divide(g, Kernel().MultiplyScalar(y, 2.0)))
                    End If
                End Sub)
        End Function

        ''' <summary>x²。</summary>
        Public Function square(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.square(a)
            Dim result As New Variable(Kernel().Square(a.Data))

            Return GradientTape.Attach(result, {a}, "Square",
                Sub(g As Tensor)
                    If a.RequiresGrad Then
                        a.AccumulateGradient(Kernel().Multiply(g, Kernel().MultiplyScalar(a.Data, 2.0)))
                    End If
                End Sub)
        End Function

        ''' <summary>|x|。</summary>
        Public Function abs(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.abs(a)
            Dim result As New Variable(Kernel().Abs(a.Data))
            Dim x As Double() = a.Data.Data

            Return GradientTape.Attach(result, {a}, "Abs",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim d(g.Length - 1) As Double

                    For i As Integer = 0 To d.Length - 1
                        d(i) = If(x(i) > 0.0, g.Data(i), If(x(i) < 0.0, -g.Data(i), 0.0))
                    Next

                    a.AccumulateGradient(Tensor.Wrap(d, a.Shape))
                End Sub)
        End Function

        ''' <summary>x^p。</summary>
        Public Function power(a As Variable, exponent As Double) As Variable
            If a.DType = DType.Float32 Then Return opsF.power(a, exponent)
            Dim result As New Variable(Kernel().Pow(a.Data, exponent))
            Dim x As Double() = a.Data.Data
            Dim p1 As Double() = New Double(x.Length - 1) {}

            For i As Integer = 0 To x.Length - 1
                p1(i) = exponent * std.Pow(x(i), exponent - 1.0)
            Next

            Return GradientTape.Attach(result, {a}, "Pow",
                Sub(g As Tensor)
                    If a.RequiresGrad Then
                        a.AccumulateGradient(Kernel().Multiply(g, Tensor.Wrap(p1, a.Shape)))
                    End If
                End Sub)
        End Function

        ''' <summary>把数值裁剪到 [low, high]。</summary>
        Public Function clip(a As Variable, low As Double, high As Double) As Variable
            If a.DType = DType.Float32 Then Return opsF.clip(a, low, high)
            Dim result As New Variable(Kernel().Clip(a.Data, low, high))
            Dim x As Double() = a.Data.Data

            Return GradientTape.Attach(result, {a}, "Clip",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim d(g.Length - 1) As Double

                    For i As Integer = 0 To d.Length - 1
                        If x(i) >= low AndAlso x(i) <= high Then
                            d(i) = g.Data(i)
                        End If
                    Next

                    a.AccumulateGradient(Tensor.Wrap(d, a.Shape))
                End Sub)
        End Function

#End Region

#Region "激活函数"

        ''' <summary>ReLU。</summary>
        Public Function relu(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.relu(a)
            Dim y As Tensor = Kernel().Relu(a.Data)
            Dim mask As Tensor = Kernel().Heaviside(a.Data)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "ReLU",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(Kernel().Multiply(g, mask))
                End Sub)
        End Function

        ''' <summary>LeakyReLU：负半轴斜率为 <paramref name="alpha"/>。</summary>
        Public Function leaky_relu(a As Variable, Optional alpha As Double = 0.01) As Variable
            If a.DType = DType.Float32 Then Return opsF.leaky_relu(a, alpha)
            Dim result As New Variable(Kernel().LeakyRelu(a.Data, alpha))
            Dim x As Double() = a.Data.Data

            Return GradientTape.Attach(result, {a}, "LeakyReLU",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim d(g.Length - 1) As Double

                    For i As Integer = 0 To d.Length - 1
                        d(i) = If(x(i) > 0.0, g.Data(i), alpha * g.Data(i))
                    Next

                    a.AccumulateGradient(Tensor.Wrap(d, a.Shape))
                End Sub)
        End Function

        ''' <summary>ELU：负半轴 alpha*(exp(x)-1)。</summary>
        Public Function elu(a As Variable, Optional alpha As Double = 1.0) As Variable
            If a.DType = DType.Float32 Then Return opsF.elu(a, alpha)
            Dim y As Tensor = Kernel().Elu(a.Data, alpha)
            Dim result As New Variable(y)
            Dim x As Double() = a.Data.Data
            Dim v As Double() = y.Data

            Return GradientTape.Attach(result, {a}, "ELU",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim d(g.Length - 1) As Double

                    For i As Integer = 0 To d.Length - 1
                        d(i) = If(x(i) > 0.0, g.Data(i), g.Data(i) * (v(i) + alpha))
                    Next

                    a.AccumulateGradient(Tensor.Wrap(d, a.Shape))
                End Sub)
        End Function

        ''' <summary>GELU（tanh 近似）。</summary>
        Public Function gelu(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.gelu(a)
            Const c As Double = 0.7978845608028654      ' sqrt(2/pi)
            Const k As Double = 0.044715

            Dim result As New Variable(Kernel().Gelu(a.Data))
            Dim x As Double() = a.Data.Data
            Dim d(x.Length - 1) As Double

            For i As Integer = 0 To x.Length - 1
                Dim x3 As Double = x(i) * x(i) * x(i)
                Dim t As Double = std.Tanh(c * (x(i) + k * x3))
                d(i) = 0.5 * (1.0 + t) + 0.5 * x(i) * (1.0 - t * t) * c * (1.0 + 3.0 * k * x(i) * x(i))
            Next

            Dim derivative As Tensor = Tensor.Wrap(d, a.Shape)

            Return GradientTape.Attach(result, {a}, "GELU",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(Kernel().Multiply(g, derivative))
                End Sub)
        End Function

        ''' <summary>Swish / SiLU：x*sigmoid(x)。</summary>
        Public Function swish(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.swish(a)
            Dim result As New Variable(Kernel().Swish(a.Data))
            Dim x As Double() = a.Data.Data
            Dim s As Double() = Kernel().Sigmoid(a.Data).Data
            Dim d(x.Length - 1) As Double

            For i As Integer = 0 To x.Length - 1
                d(i) = s(i) + x(i) * s(i) * (1.0 - s(i))
            Next

            Dim derivative As Tensor = Tensor.Wrap(d, a.Shape)

            Return GradientTape.Attach(result, {a}, "Swish",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(Kernel().Multiply(g, derivative))
                End Sub)
        End Function

        ''' <summary>sigmoid。</summary>
        Public Function sigmoid(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.sigmoid(a)
            Dim y As Tensor = Kernel().Sigmoid(a.Data)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "Sigmoid",
                Sub(g As Tensor)
                    If a.RequiresGrad Then
                        Dim oneMinusY As Tensor = Kernel().AddScalar(Kernel().Negate(y), 1.0)
                        a.AccumulateGradient(Kernel().Multiply(g, Kernel().Multiply(y, oneMinusY)))
                    End If
                End Sub)
        End Function

        ''' <summary>tanh。</summary>
        Public Function tanh(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.tanh(a)
            Dim y As Tensor = Kernel().Tanh(a.Data)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "Tanh",
                Sub(g As Tensor)
                    If a.RequiresGrad Then
                        Dim oneMinusSquare As Tensor = Kernel().AddScalar(
                            Kernel().Negate(Kernel().Multiply(y, y)), 1.0)
                        a.AccumulateGradient(Kernel().Multiply(g, oneMinusSquare))
                    End If
                End Sub)
        End Function

        ''' <summary>softplus：log(1+exp(x))（数值稳定写法）。</summary>
        Public Function softplus(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.softplus(a)
            Dim x As Double() = a.Data.Data
            Dim y(x.Length - 1) As Double
            Dim d(x.Length - 1) As Double

            For i As Integer = 0 To x.Length - 1
                Dim v As Double = x(i)
                y(i) = std.Max(v, 0.0) + std.Log(1.0 + std.Exp(-std.Abs(v)))
                d(i) = 1.0 / (1.0 + std.Exp(-v))
            Next

            Dim result As New Variable(Tensor.Wrap(y, a.Shape))
            Dim derivative As Tensor = Tensor.Wrap(d, a.Shape)

            Return GradientTape.Attach(result, {a}, "Softplus",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(Kernel().Multiply(g, derivative))
                End Sub)
        End Function

        ''' <summary>沿指定轴的 softmax。</summary>
        Public Function softmax(a As Variable, Optional axis As Integer = -1) As Variable
            If a.DType = DType.Float32 Then Return opsF.softmax(a, axis)
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, a.Rank)
            Dim y As Tensor = Kernel().Softmax(a.Data, ax)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "Softmax",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim gy As Tensor = Kernel().Multiply(g, y)
                    Dim s As Tensor = Kernel().Sum(gy, ax, keepdims:=True)
                    Dim bs As Tensor = KerasBackend.BroadcastTo(s, y.Shape)
                    a.AccumulateGradient(Kernel().Multiply(y, Kernel().Subtract(g, bs)))
                End Sub)
        End Function

        ''' <summary>沿指定轴的 log-softmax。</summary>
        Public Function log_softmax(a As Variable, Optional axis As Integer = -1) As Variable
            If a.DType = DType.Float32 Then Return opsF.log_softmax(a, axis)
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, a.Rank)
            Dim y As Tensor = Kernel().LogSoftmax(a.Data, ax)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "LogSoftmax",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim s As Tensor = Kernel().Sum(g, ax, keepdims:=True)
                    Dim bs As Tensor = KerasBackend.BroadcastTo(s, y.Shape)
                    Dim e As Tensor = Kernel().Exp(y)
                    a.AccumulateGradient(Kernel().Subtract(g, Kernel().Multiply(e, bs)))
                End Sub)
        End Function

#End Region

#Region "矩阵运算与形状"

        ''' <summary>
        ''' 矩阵乘法：<c>[..., K] × [K, N] → [..., N]</c>（前导维自动展平）。
        ''' </summary>
        Public Function matmul(a As Variable, b As Variable) As Variable
            If a.DType = DType.Float32 AndAlso b.DType = DType.Float32 Then Return opsF.matmul(a, b)
            Call EnsureNumerical(a, NameOf(a))
            Call EnsureNumerical(b, NameOf(b))

            If a.Rank < 2 OrElse b.Rank <> 2 Then
                Throw New ArgumentException(
                    $"matmul 要求 a 至少二维、b 为二维，实际为 [{String.Join(", ", a.Shape)}] 与 " &
                    $"[{String.Join(", ", b.Shape)}]")
            End If

            Dim rows As Integer = a.Length \ a.Shape(a.Rank - 1)
            Dim cols As Integer = a.Shape(a.Rank - 1)
            Dim n As Integer = b.Shape(1)

            If cols <> b.Shape(0) Then
                Throw New ArgumentException($"matmul 维度不匹配：{cols} != {b.Shape(0)}")
            End If

            Dim a2 As Tensor = Tensor.Wrap(a.Data, rows, cols)
            Dim y2 As Tensor = Kernel().MatMul(a2, b.Data)
            Dim outShape(a.Rank - 1) As Integer

            For i As Integer = 0 To a.Rank - 2
                outShape(i) = a.Shape(i)
            Next

            outShape(a.Rank - 1) = n

            Dim result As New Variable(Tensor.Wrap(y2.Data, outShape))

            Return GradientTape.Attach(result, {a, b}, "MatMul",
                Sub(g As Tensor)
                    Dim g2 As Tensor = Tensor.Wrap(g.Data, rows, n)

                    If a.RequiresGrad Then
                        Dim da2 As Tensor = Kernel().MatMul(g2, Kernel().Transpose(b.Data))
                        a.AccumulateGradient(Tensor.Wrap(da2.Data, a.Shape))
                    End If

                    If b.RequiresGrad Then
                        b.AccumulateGradient(Kernel().MatMul(Kernel().Transpose(a2), g2))
                    End If
                End Sub)
        End Function

        ''' <summary>二维转置。</summary>
        Public Function transpose(a As Variable) As Variable
            If a.DType = DType.Float32 Then Return opsF.transpose(a)
            If a.Rank <> 2 Then
                Throw New ArgumentException($"transpose 目前只支持二维张量，实际为 [{String.Join(", ", a.Shape)}]")
            End If

            Dim result As New Variable(Kernel().Transpose(a.Data))

            Return GradientTape.Attach(result, {a}, "Transpose",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(Kernel().Transpose(g))
                End Sub)
        End Function

        ''' <summary>重排形状（<c>-1</c> 表示自动推断），零拷贝。</summary>
        Public Function reshape(a As Variable, ParamArray shape As Integer()) As Variable
            If a.DType = DType.Float32 Then Return opsF.reshape(a, shape)
            Dim resolved As Integer() = ResolveShape(a.Length, shape)
            Dim result As New Variable(Tensor.Wrap(a.Data, resolved))

            Return GradientTape.Attach(result, {a}, "Reshape",
                Sub(g As Tensor)
                    If a.RequiresGrad Then a.AccumulateGradient(Tensor.Wrap(g.Data, a.Shape))
                End Sub)
        End Function

        Private Function ResolveShape(total As Integer, shape As Integer()) As Integer()
            Dim known As Long = 1
            Dim missing As Integer = -1
            Dim result(shape.Length - 1) As Integer

            For i As Integer = 0 To shape.Length - 1
                If shape(i) = -1 Then
                    If missing >= 0 Then
                        Throw New ArgumentException("形状中最多只能有一个 -1", NameOf(shape))
                    End If

                    missing = i
                ElseIf shape(i) <= 0 Then
                    Throw New ArgumentException($"形状维度必须为正数：{shape(i)}", NameOf(shape))
                Else
                    result(i) = shape(i)
                    known *= shape(i)
                End If
            Next

            If missing >= 0 Then
                If known = 0 Then
                    Throw New ArgumentException("无法在含 0 维的形状中推断 -1", NameOf(shape))
                End If

                result(missing) = CInt(total \ known)
            End If

            If KerasBackend.SizeOf(result) <> total Then
                Throw New ArgumentException(
                    $"reshape 的元素总数不匹配：{total} vs {KerasBackend.SizeOf(result)}")
            End If

            Return result
        End Function

        ''' <summary>沿第 0 轴取行子集（数据整理用，不建图）。</summary>
        Public Function take_rows(t As Tensor, indices As Integer()) As Tensor
            Return KerasBackend.TakeRows(t, indices)
        End Function

#End Region

#Region "归约"

        ''' <summary>求和；<paramref name="axis"/> 为 <c>Nothing</c> 时整体求和。</summary>
        Public Function sum(a As Variable, Optional axis As Integer? = Nothing,
                            Optional keepdims As Boolean = False) As Variable
            If a.DType = DType.Float32 Then Return opsF.sum(a, axis, keepdims)
            Dim y As Tensor = Kernel().Sum(a.Data, axis, keepdims)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "Sum",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    If Not axis.HasValue Then
                        a.AccumulateGradient(KerasBackend.BroadcastTo(g, a.Shape))
                    Else
                        Dim ax As Integer = KerasBackend.NormalizeAxis(axis.Value, a.Rank)
                        a.AccumulateGradient(KerasBackend.ExpandAxis(g, ax, a.Shape))
                    End If
                End Sub)
        End Function

        ''' <summary>求均值；<paramref name="axis"/> 为 <c>Nothing</c> 时整体求均值。</summary>
        Public Function mean(a As Variable, Optional axis As Integer? = Nothing,
                             Optional keepdims As Boolean = False) As Variable
            If a.DType = DType.Float32 Then Return opsF.mean(a, axis, keepdims)
            Dim y As Tensor = Kernel().Mean(a.Data, axis, keepdims)
            Dim result As New Variable(y)

            Dim count As Double

            If Not axis.HasValue Then
                count = a.Length
            Else
                count = a.Shape(KerasBackend.NormalizeAxis(axis.Value, a.Rank))
            End If

            Return GradientTape.Attach(result, {a}, "Mean",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim scaled As Tensor = Kernel().DivideScalar(g, count)

                    If Not axis.HasValue Then
                        a.AccumulateGradient(KerasBackend.BroadcastTo(scaled, a.Shape))
                    Else
                        Dim ax As Integer = KerasBackend.NormalizeAxis(axis.Value, a.Rank)
                        a.AccumulateGradient(KerasBackend.ExpandAxis(scaled, ax, a.Shape))
                    End If
                End Sub)
        End Function

        ''' <summary>沿轴取最大值。</summary>
        Public Function max(a As Variable, Optional axis As Integer? = Nothing,
                            Optional keepdims As Boolean = False) As Variable
            If a.DType = DType.Float32 Then Return opsF.max(a, axis, keepdims)
            Dim y As Tensor = Kernel().Max(a.Data, axis, keepdims)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "Max",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    If Not axis.HasValue Then
                        Dim x As Double() = a.Data.Data
                        Dim d(a.Length - 1) As Double
                        Dim best As Double = x(0)
                        Dim count As Integer = 0

                        For i As Integer = 0 To x.Length - 1
                            If x(i) > best Then best = x(i)
                        Next

                        For i As Integer = 0 To x.Length - 1
                            If x(i) = best Then count += 1
                        Next

                        For i As Integer = 0 To x.Length - 1
                            If x(i) = best Then d(i) = g.Data(0) / count
                        Next

                        a.AccumulateGradient(Tensor.Wrap(d, a.Shape))
                    Else
                        Dim ax As Integer = KerasBackend.NormalizeAxis(axis.Value, a.Rank)
                        a.AccumulateGradient(ReduceExtremeBackward(g, a.Data, ax, takeMax:=True))
                    End If
                End Sub)
        End Function

        ''' <summary>沿轴取最小值。</summary>
        Public Function min(a As Variable, Optional axis As Integer? = Nothing,
                            Optional keepdims As Boolean = False) As Variable
            If a.DType = DType.Float32 Then Return opsF.min(a, axis, keepdims)
            Dim y As Tensor = Kernel().Min(a.Data, axis, keepdims)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {a}, "Min",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    If Not axis.HasValue Then
                        Dim x As Double() = a.Data.Data
                        Dim d(a.Length - 1) As Double
                        Dim best As Double = x(0)

                        For i As Integer = 0 To x.Length - 1
                            If x(i) < best Then best = x(i)
                        Next

                        Dim count As Integer = 0

                        For i As Integer = 0 To x.Length - 1
                            If x(i) = best Then count += 1
                        Next

                        For i As Integer = 0 To x.Length - 1
                            If x(i) = best Then d(i) = g.Data(0) / count
                        Next

                        a.AccumulateGradient(Tensor.Wrap(d, a.Shape))
                    Else
                        Dim ax As Integer = KerasBackend.NormalizeAxis(axis.Value, a.Rank)
                        a.AccumulateGradient(ReduceExtremeBackward(g, a.Data, ax, takeMax:=False))
                    End If
                End Sub)
        End Function

        Private Function ReduceExtremeBackward(g As Tensor, x As Tensor, axis As Integer,
                                              takeMax As Boolean) As Tensor
            Dim shape As Integer() = x.Shape
            Dim axisSize As Integer = shape(axis)
            Dim outer As Integer = 1, inner As Integer = 1

            For i As Integer = 0 To axis - 1
                outer *= shape(i)
            Next

            For i As Integer = axis + 1 To shape.Length - 1
                inner *= shape(i)
            Next

            Dim src As Double() = x.Data
            Dim gi As Double() = g.Data
            Dim d(x.Length - 1) As Double

            For o As Integer = 0 To outer - 1
                For i As Integer = 0 To inner - 1
                    Dim best As Double = If(takeMax, Double.NegativeInfinity, Double.PositiveInfinity)
                    Dim baseIndex As Integer = o * axisSize * inner + i

                    For k As Integer = 0 To axisSize - 1
                        Dim v As Double = src(baseIndex + k * inner)

                        If takeMax Then
                            If v > best Then best = v
                        Else
                            If v < best Then best = v
                        End If
                    Next

                    Dim count As Integer = 0

                    For k As Integer = 0 To axisSize - 1
                        Dim v As Double = src(baseIndex + k * inner)
                        If v = best Then count += 1
                    Next

                    Dim upstream As Double = gi(o * inner + i) / count

                    For k As Integer = 0 To axisSize - 1
                        Dim v As Double = src(baseIndex + k * inner)
                        If v = best Then d(baseIndex + k * inner) += upstream
                    Next
                Next
            Next

            Return Tensor.Wrap(d, shape)
        End Function

        ''' <summary>argmax（返回数值张量，不参与梯度）。</summary>
        Public Function argmax(a As Variable, Optional axis As Integer? = Nothing) As Tensor
            Return Kernel().ArgMax(a.Data, axis)
        End Function

#End Region

#Region "拼接、切片、填充"

        ''' <summary>沿指定轴拼接若干张量。</summary>
        Public Function concatenate(values As Variable(), Optional axis As Integer = -1) As Variable
            If values(0).DType = DType.Float32 Then Return opsF.concatenate(values, axis)
            If values Is Nothing OrElse values.Length = 0 Then
                Throw New ArgumentException("拼接至少需要一个输入", NameOf(values))
            End If

            Dim rank As Integer = values(0).Rank
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, rank)
            Dim parts(values.Length - 1) As Tensor

            For i As Integer = 0 To values.Length - 1
                parts(i) = values(i).Data
            Next

            Dim result As New Variable(Kernel().Concat(parts, ax))
            Dim sizes(values.Length - 1) As Integer

            For i As Integer = 0 To values.Length - 1
                sizes(i) = values(i).Shape(ax)
            Next

            Return GradientTape.Attach(result, values, "Concatenate",
                Sub(g As Tensor)
                    Dim offset As Integer = 0

                    For i As Integer = 0 To values.Length - 1
                        Dim item As Variable = values(i)

                        If item.RequiresGrad Then
                            item.AccumulateGradient(Kernel().Slice(g, ax, offset, sizes(i)))
                        End If

                        offset += sizes(i)
                    Next
                End Sub)
        End Function

        ''' <summary>沿新轴堆叠（结果秩 +1）。</summary>
        Public Function stack(values As Variable(), Optional axis As Integer = 0) As Variable
            If values(0).DType = DType.Float32 Then Return opsF.stack(values, axis)
            If values Is Nothing OrElse values.Length = 0 Then
                Throw New ArgumentException("堆叠至少需要一个输入", NameOf(values))
            End If

            Dim rank As Integer = values(0).Rank + 1
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, rank)
            Dim expanded(values.Length - 1) As Variable

            For i As Integer = 0 To values.Length - 1
                Dim s(rank - 1) As Integer
                Dim cursor As Integer = 0

                For d As Integer = 0 To rank - 1
                    If d = ax Then
                        s(d) = 1
                    Else
                        s(d) = values(i).Shape(cursor)
                        cursor += 1
                    End If
                Next

                expanded(i) = reshape(values(i), s)
            Next

            Return concatenate(expanded, ax)
        End Function

        ''' <summary>沿指定轴截取连续区间。</summary>
        Public Function slice(a As Variable, axis As Integer, start As Integer, length As Integer) As Variable
            If a.DType = DType.Float32 Then Return opsF.slice(a, axis, start, length)
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, a.Rank)
            Dim result As New Variable(Kernel().Slice(a.Data, ax, start, length))
            Dim shape As Integer() = a.Shape

            Return GradientTape.Attach(result, {a}, "Slice",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim axisSize As Integer = shape(ax)
                    Dim outer As Integer = 1, inner As Integer = 1

                    For i As Integer = 0 To ax - 1
                        outer *= shape(i)
                    Next

                    For i As Integer = ax + 1 To shape.Length - 1
                        inner *= shape(i)
                    Next

                    Dim d(KerasBackend.SizeOf(shape) - 1) As Double
                    Dim src As Double() = g.Data

                    For o As Integer = 0 To outer - 1
                        For k As Integer = 0 To length - 1
                            Dim srcBase As Integer = (o * length + k) * inner
                            Dim dstBase As Integer = (o * axisSize + start + k) * inner

                            For i As Integer = 0 To inner - 1
                                d(dstBase + i) += src(srcBase + i)
                            Next
                        Next
                    Next

                    a.AccumulateGradient(Tensor.Wrap(d, shape))
                End Sub)
        End Function

        ''' <summary>
        ''' 对 channel-last 四维张量做四周常量填充。
        ''' </summary>
        ''' <param name="x">输入 (N,H,W,C)</param>
        ''' <param name="top">上方补边</param>
        ''' <param name="bottom">下方补边</param>
        ''' <param name="left">左侧补边</param>
        ''' <param name="right">右侧补边</param>
        ''' <param name="value">填充值（池化 <c>same</c> 传 <c>-inf</c>）</param>
        Public Function pad(x As Variable, top As Integer, bottom As Integer,
                            left As Integer, right As Integer, Optional value As Double = 0.0) As Variable
            If x.DType = DType.Float32 Then Return opsF.pad(x, top, bottom, left, right, value)
            Dim result As New Variable(KerasBackend.PadTensor(x.Data, top, bottom, left, right, value))

            Return GradientTape.Attach(result, {x}, "Pad",
                Sub(g As Tensor)
                    If x.RequiresGrad Then
                        x.AccumulateGradient(KerasBackend.CropTensor(g, top, bottom, left, right))
                    End If
                End Sub)
        End Function

#End Region

#Region "卷积与池化"

        ''' <summary>
        ''' 二维卷积（channel-last）。输入 (N,H,W,C)，卷积核 (KH,KW,C,OutC)，偏置 (OutC)。
        ''' </summary>
        ''' <param name="x">输入</param>
        ''' <param name="filters">卷积核</param>
        ''' <param name="bias">偏置，可为 <c>Nothing</c></param>
        ''' <param name="stride">步长</param>
        ''' <param name="padding">四周零填充宽度（对称）</param>
        Public Function conv2d(x As Variable, filters As Variable, bias As Variable,
                               stride As Integer, padding As Integer) As Variable
            If x.DType = DType.Float32 AndAlso filters.DType = DType.Float32 Then Return opsF.conv2d(x, filters, bias, stride, padding)
            Dim y As Tensor = Kernel().Conv2D(x.Data, filters.Data,
                                              If(bias Is Nothing, Nothing, bias.Data), stride, padding)
            Dim result As New Variable(y)
            Dim inputs As Variable()

            If bias Is Nothing Then
                inputs = {x, filters}
            Else
                inputs = {x, filters, bias}
            End If

            Return GradientTape.Attach(result, inputs, "Conv2D",
                Sub(g As Tensor)
                    If x.RequiresGrad Then
                        x.AccumulateGradient(Kernel().Conv2DBackwardInput(
                            g, filters.Data, x.Shape, stride, padding))
                    End If

                    If filters.RequiresGrad Then
                        filters.AccumulateGradient(Kernel().Conv2DBackwardFilter(
                            g, x.Data, filters.Shape, stride, padding))
                    End If

                    If bias IsNot Nothing AndAlso bias.RequiresGrad Then
                        bias.AccumulateGradient(Kernel().Conv2DBackwardBias(g))
                    End If
                End Sub)
        End Function

        ''' <summary>二维最大池化（channel-last），越界位置按 -inf 处理。</summary>
        Public Function max_pool2d(x As Variable, size As Integer, stride As Integer,
                                   padding As Integer) As Variable
            If x.DType = DType.Float32 Then Return opsF.max_pool2d(x, size, stride, padding)
            Dim argMax As Tensor = Nothing
            Dim y As Tensor = Kernel().MaxPool2D(x.Data, size, stride, padding, argMax)
            Dim result As New Variable(y)

            Return GradientTape.Attach(result, {x}, "MaxPool2D",
                Sub(g As Tensor)
                    If x.RequiresGrad Then
                        x.AccumulateGradient(Kernel().MaxPool2DBackward(g, argMax, x.Shape))
                    End If
                End Sub)
        End Function

        ''' <summary>二维平均池化（channel-last），补边区不计入分母。</summary>
        Public Function average_pool2d(x As Variable, size As Integer, stride As Integer,
                                       padding As Integer) As Variable
            If x.DType = DType.Float32 Then Return opsF.average_pool2d(x, size, stride, padding)
            Return average_pool2d(x, size, stride, padding, padding, padding, padding)
        End Function

        ''' <summary>二维平均池化（支持不对称补边），补边区不计入分母。</summary>
        Public Function average_pool2d(x As Variable, size As Integer, stride As Integer,
                                       top As Integer, bottom As Integer,
                                       left As Integer, right As Integer) As Variable
            If x.DType = DType.Float32 Then Return opsF.average_pool2d(x, size, stride, top, bottom, left, right)
            If x.Rank <> 4 Then
                Throw New ArgumentException($"平均池化要求 (N,H,W,C)，实际为 [{String.Join(", ", x.Shape)}]")
            End If

            Dim n As Integer = x.Shape(0), h As Integer = x.Shape(1)
            Dim w As Integer = x.Shape(2), c As Integer = x.Shape(3)
            Dim outH As Integer = (h + top + bottom - size) \ stride + 1
            Dim outW As Integer = (w + left + right - size) \ stride + 1

            If outH <= 0 OrElse outW <= 0 Then
                Throw New ArgumentException($"平均池化输出尺寸非法：{outH}x{outW}")
            End If

            Dim result = New Tensor(n, outH, outW, c)
            Dim src As Double() = x.Data.Data
            Dim dst As Double() = result.Data
            Dim counts(outH * outW) As Integer

            For b As Integer = 0 To n - 1
                For oh As Integer = 0 To outH - 1
                    For ow As Integer = 0 To outW - 1
                        Dim count As Integer = 0

                        For kh As Integer = 0 To size - 1
                            Dim ih As Integer = oh * stride + kh - top
                            If ih < 0 OrElse ih >= h Then Continue For

                            For kw As Integer = 0 To size - 1
                                Dim iw As Integer = ow * stride + kw - left
                                If iw < 0 OrElse iw >= w Then Continue For

                                count += 1
                            Next
                        Next

                        counts(oh * outW + ow) = count

                        For ch As Integer = 0 To c - 1
                            Dim sum As Double = 0.0

                            For kh As Integer = 0 To size - 1
                                Dim ih As Integer = oh * stride + kh - top
                                If ih < 0 OrElse ih >= h Then Continue For

                                For kw As Integer = 0 To size - 1
                                    Dim iw As Integer = ow * stride + kw - left
                                    If iw < 0 OrElse iw >= w Then Continue For

                                    sum += src(((b * h + ih) * w + iw) * c + ch)
                                Next
                            Next

                            dst(((b * outH + oh) * outW + ow) * c + ch) = sum / count
                        Next
                    Next
                Next
            Next

            Return GradientTape.Attach(New Variable(result), {x}, "AveragePool2D",
                Sub(g As Tensor)
                    If Not x.RequiresGrad Then Return

                    Dim d(x.Length - 1) As Double
                    Dim gi As Double() = g.Data

                    For b As Integer = 0 To n - 1
                        For oh As Integer = 0 To outH - 1
                            For ow As Integer = 0 To outW - 1
                                Dim count As Integer = counts(oh * outW + ow)

                                For ch As Integer = 0 To c - 1
                                    Dim upstream As Double = gi(((b * outH + oh) * outW + ow) * c + ch) / count

                                    For kh As Integer = 0 To size - 1
                                        Dim ih As Integer = oh * stride + kh - top
                                        If ih < 0 OrElse ih >= h Then Continue For

                                        For kw As Integer = 0 To size - 1
                                            Dim iw As Integer = ow * stride + kw - left
                                            If iw < 0 OrElse iw >= w Then Continue For

                                            d(((b * h + ih) * w + iw) * c + ch) += upstream
                                        Next
                                    Next
                                Next
                            Next
                        Next
                    Next

                    x.AccumulateGradient(Tensor.Wrap(d, x.Shape))
                End Sub)
        End Function
#End Region

#Region "丢弃、查表"

        ''' <summary>Inverted dropout：训练时按 <paramref name="rate"/> 置零并放大 <c>1/(1-rate)</c>。</summary>
        Public Function dropout(x As Variable, rate As Double, training As Boolean) As Variable
            If x.DType = DType.Float32 Then Return opsF.dropout(x, rate, training)
            If Not training OrElse rate <= 0.0 Then
                Return x
            End If

            If rate >= 1.0 Then
                Throw New ArgumentOutOfRangeException(NameOf(rate), "dropout 比率必须小于 1")
            End If

            Dim scale As Double = 1.0 / (1.0 - rate)
            Dim mask(x.Length - 1) As Double

            For i As Integer = 0 To mask.Length - 1
                mask(i) = If(KerasBackend.NextDouble() < rate, 0.0, scale)
            Next

            Dim maskTensor As Tensor = Tensor.Wrap(mask, x.Shape)
            Dim result As New Variable(Kernel().Multiply(x.Data, maskTensor))

            Return GradientTape.Attach(result, {x}, "Dropout",
                Sub(g As Tensor)
                    If x.RequiresGrad Then
                        x.AccumulateGradient(Kernel().Multiply(g, maskTensor))
                    End If
                End Sub)
        End Function

        ''' <summary>
        ''' 按整数下标沿最后一维查表（稀疏交叉熵用）。
        ''' </summary>
        ''' <param name="a">形状 <c>[rows, cols]</c></param>
        ''' <param name="indices">长度 <c>rows</c> 的整数下标</param>
        Public Function gather_last(a As Variable, indices As Double()) As Variable
            If a.DType = DType.Float32 Then Return opsF.gather_last(a, indices)
            If a.Rank <> 2 Then
                Throw New ArgumentException($"gather_last 要求二维张量，实际为 [{String.Join(", ", a.Shape)}]")
            End If

            Dim rows As Integer = a.Shape(0)
            Dim cols As Integer = a.Shape(1)

            If indices.Length <> rows Then
                Throw new ArgumentException($"下标数量 {indices.Length} 与行数 {rows} 不一致", NameOf(indices))
            End If

            Dim picked As New Tensor(rows, 1)
            Dim dst As Double() = picked.Data
            Dim src As Double() = a.Data.Data
            Dim idx(rows - 1) As Integer

            For r As Integer = 0 To rows - 1
                idx(r) = CInt(std.Round(indices(r)))

                If idx(r) < 0 OrElse idx(r) >= cols Then
                    Throw New ArgumentOutOfRangeException(NameOf(indices), $"下标 {idx(r)} 超出列数 {cols}")
                End If

                dst(r) = src(r * cols + idx(r))
            Next

            Return GradientTape.Attach(New Variable(picked), {a}, "Gather",
                Sub(g As Tensor)
                    If Not a.RequiresGrad Then Return

                    Dim d(a.Length - 1) As Double

                    For r As Integer = 0 To rows - 1
                        d(r * cols + idx(r)) += g.Data(r)
                    Next

                    a.AccumulateGradient(Tensor.Wrap(d, a.Shape))
                End Sub)
        End Function

        ''' <summary>
        ''' Embedding 查表：<paramref name="table"/> 形状 <c>[inputDim, outputDim]</c>。
        ''' </summary>
        ''' <param name="table">嵌入矩阵</param>
        ''' <param name="ids">整数下标（形状任意，结果在其后追加 outputDim）</param>
        Public Function embedding_lookup(table As Variable, ids As Double()) As Variable
            If table.DType = DType.Float32 Then Return opsF.embedding_lookup(table, ids)
            If table.Rank <> 2 Then
                Throw New ArgumentException($"embedding 表必须二维，实际为 [{String.Join(", ", table.Shape)}]")
            End If

            Dim inputDim As Integer = table.Shape(0)
            Dim dimension As Integer = table.Shape(1)
            Dim count As Integer = ids.Length
            Dim buffer(count * dimension - 1) As Double
            Dim src As Double() = table.Data.Data
            Dim idx(count - 1) As Integer

            For i As Integer = 0 To count - 1
                idx(i) = CInt(std.Round(ids(i)))

                If idx(i) < 0 OrElse idx(i) >= inputDim Then
                    Throw New ArgumentOutOfRangeException(NameOf(ids), $"下标 {idx(i)} 超出词表大小 {inputDim}")
                End If

                For j As Integer = 0 To dimension - 1
                    buffer(i * dimension + j) = src(idx(i) * dimension + j)
                Next
            Next

            Dim values As New Tensor(buffer, count, dimension)
            Dim result As New Variable(values)
            Return GradientTape.Attach(result, {table}, "EmbeddingLookup",
                Sub(g As Tensor)
                    If Not table.RequiresGrad Then Return

                    Dim d(table.Length - 1) As Double
                    Dim gi As Double() = g.Data

                    For i As Integer = 0 To count - 1
                        For j As Integer = 0 To dimension - 1
                            d(idx(i) * dimension + j) += gi(i * dimension + j)
                        Next
                    Next

                    table.AccumulateGradient(Tensor.Wrap(d, table.Shape))
                End Sub)
        End Function

#End Region

    End Module

End Namespace
