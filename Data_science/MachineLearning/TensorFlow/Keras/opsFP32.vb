' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/opsFP32.vb
'
'  单精度（TensorF）可微算子。热路径直接走 ITensorComputeF；
'  后端缺失的内核（LeakyReLU/ELU/GELU/Swish/Pow/Slice/Concat 等）用 Single() 主机循环补齐。
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute
Imports std = System.Math

Namespace Keras

    ''' <summary>单精度算子实现（由 <see cref="ops"/> 按 dtype 分派）。</summary>
    Friend Module opsF

        Private Function KF() As ITensorComputeF
            Return TensorF.computeKernelF
        End Function

        Private Function Ensure(v As Variable, opName As String) As Variable
            If v Is Nothing Then
                Throw New ArgumentNullException(opName)
            End If

            If v.IsSymbolic Then
                Throw New InvalidOperationException(
                    $"符号张量不能参与数值运算（算子 {opName}）；请先构建模型再调用")
            End If

            If v.DType <> DType.Float32 Then
                Throw New ArgumentException(
                    $"FP32 算子 {opName} 收到了 {backend.name(v.DType)} 张量")
            End If

            Return v
        End Function

        Private Function Constant(value As Single) As Variable
            Return New Variable(TensorF.Scalar(value))
        End Function

#Region "逐元素算术"

        Friend Function add(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As TensorF = KerasBackend.BroadcastToF(a.DataF, shape)
            Dim cb As TensorF = KerasBackend.BroadcastToF(b.DataF, shape)
            Dim result As New Variable(KF().Add(ca, cb))

            Return GradientTape.AttachF(result, {a, b}, "Add",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KerasBackend.SumToShapeF(g, a.Shape))
                    If b.RequiresGrad Then b.AccumulateGradientF(KerasBackend.SumToShapeF(g, b.Shape))
                End Sub)
        End Function

        Friend Function add(a As Variable, scalar As Double) As Variable
            Return add(a, Constant(CSng(scalar)))
        End Function

        Friend Function subtract(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As TensorF = KerasBackend.BroadcastToF(a.DataF, shape)
            Dim cb As TensorF = KerasBackend.BroadcastToF(b.DataF, shape)
            Dim result As New Variable(KF().Subtract(ca, cb))

            Return GradientTape.AttachF(result, {a, b}, "Subtract",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KerasBackend.SumToShapeF(g, a.Shape))
                    If b.RequiresGrad Then
                        b.AccumulateGradientF(KerasBackend.SumToShapeF(KF().Negate(g), b.Shape))
                    End If
                End Sub)
        End Function

        Friend Function subtract(a As Variable, scalar As Double) As Variable
            Return subtract(a, Constant(CSng(scalar)))
        End Function

        Friend Function subtract(scalar As Double, b As Variable) As Variable
            Return subtract(Constant(CSng(scalar)), b)
        End Function

        Friend Function multiply(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As TensorF = KerasBackend.BroadcastToF(a.DataF, shape)
            Dim cb As TensorF = KerasBackend.BroadcastToF(b.DataF, shape)
            Dim result As New Variable(KF().Multiply(ca, cb))

            Return GradientTape.AttachF(result, {a, b}, "Multiply",
                Sub(g As TensorF)
                    If a.RequiresGrad Then
                        a.AccumulateGradientF(KerasBackend.SumToShapeF(KF().Multiply(g, cb), a.Shape))
                    End If
                    If b.RequiresGrad Then
                        b.AccumulateGradientF(KerasBackend.SumToShapeF(KF().Multiply(g, ca), b.Shape))
                    End If
                End Sub)
        End Function

        Friend Function multiply(a As Variable, scalar As Double) As Variable
            Return multiply(a, Constant(CSng(scalar)))
        End Function

        Friend Function divide(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As TensorF = KerasBackend.BroadcastToF(a.DataF, shape)
            Dim cb As TensorF = KerasBackend.BroadcastToF(b.DataF, shape)
            Dim result As New Variable(KF().Divide(ca, cb))

            Return GradientTape.AttachF(result, {a, b}, "Divide",
                Sub(g As TensorF)
                    If a.RequiresGrad Then
                        a.AccumulateGradientF(KerasBackend.SumToShapeF(KF().Divide(g, cb), a.Shape))
                    End If
                    If b.RequiresGrad Then
                        Dim q As TensorF = KF().Divide(ca, KF().Square(cb))
                        b.AccumulateGradientF(KerasBackend.SumToShapeF(KF().Negate(KF().Multiply(g, q)), b.Shape))
                    End If
                End Sub)
        End Function

        Friend Function divide(a As Variable, scalar As Double) As Variable
            Return divide(a, Constant(CSng(scalar)))
        End Function

        Friend Function divide(scalar As Double, b As Variable) As Variable
            Return divide(Constant(CSng(scalar)), b)
        End Function

        Friend Function negative(a As Variable) As Variable
            Dim result As New Variable(KF().Negate(a.DataF))

            Return GradientTape.AttachF(result, {a}, "Negate",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Negate(g))
                End Sub)
        End Function

        Friend Function maximum(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As TensorF = KerasBackend.BroadcastToF(a.DataF, shape)
            Dim cb As TensorF = KerasBackend.BroadcastToF(b.DataF, shape)
            Dim xa As Single() = ca.Data, xb As Single() = cb.Data
            Dim result As New Variable(KF().Maximum(ca, cb))

            Return GradientTape.AttachF(result, {a, b}, "Maximum",
                Sub(g As TensorF)
                    Dim ga(g.Length - 1) As Single
                    Dim gb(g.Length - 1) As Single

                    For i As Integer = 0 To g.Length - 1
                        If xa(i) >= xb(i) Then
                            ga(i) = g.Data(i)
                        Else
                            gb(i) = g.Data(i)
                        End If
                    Next

                    If a.RequiresGrad Then a.AccumulateGradientF(KerasBackend.SumToShapeF(TensorF.Wrap(ga, shape), a.Shape))
                    If b.RequiresGrad Then b.AccumulateGradientF(KerasBackend.SumToShapeF(TensorF.Wrap(gb, shape), b.Shape))
                End Sub)
        End Function

        Friend Function minimum(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = KerasBackend.BroadcastShape(a.Shape, b.Shape)
            Dim ca As TensorF = KerasBackend.BroadcastToF(a.DataF, shape)
            Dim cb As TensorF = KerasBackend.BroadcastToF(b.DataF, shape)
            Dim xa As Single() = ca.Data, xb As Single() = cb.Data
            Dim result As New Variable(KF().Minimum(ca, cb))

            Return GradientTape.AttachF(result, {a, b}, "Minimum",
                Sub(g As TensorF)
                    Dim ga(g.Length - 1) As Single
                    Dim gb(g.Length - 1) As Single

                    For i As Integer = 0 To g.Length - 1
                        If xa(i) <= xb(i) Then
                            ga(i) = g.Data(i)
                        Else
                            gb(i) = g.Data(i)
                        End If
                    Next

                    If a.RequiresGrad Then a.AccumulateGradientF(KerasBackend.SumToShapeF(TensorF.Wrap(ga, shape), a.Shape))
                    If b.RequiresGrad Then b.AccumulateGradientF(KerasBackend.SumToShapeF(TensorF.Wrap(gb, shape), b.Shape))
                End Sub)
        End Function

#End Region

#Region "标量一元函数"

        Friend Function exp(a As Variable) As Variable
            Dim y As TensorF = KF().Exp(a.DataF)
            Dim result As New Variable(y)

            Return GradientTape.AttachF(result, {a}, "Exp",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Multiply(g, y))
                End Sub)
        End Function

        Friend Function log(a As Variable) As Variable
            Dim result As New Variable(KF().Log(a.DataF))

            Return GradientTape.AttachF(result, {a}, "Log",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Divide(g, a.DataF))
                End Sub)
        End Function

        Friend Function sqrt(a As Variable) As Variable
            Dim y As TensorF = KF().Sqrt(a.DataF)
            Dim result As New Variable(y)

            Return GradientTape.AttachF(result, {a}, "Sqrt",
                Sub(g As TensorF)
                    If a.RequiresGrad Then
                        a.AccumulateGradientF(KF().Divide(g, KF().MultiplyScalar(y, 2.0F)))
                    End If
                End Sub)
        End Function

        Friend Function square(a As Variable) As Variable
            Dim result As New Variable(KF().Square(a.DataF))

            Return GradientTape.AttachF(result, {a}, "Square",
                Sub(g As TensorF)
                    If a.RequiresGrad Then
                        a.AccumulateGradientF(KF().Multiply(g, KF().MultiplyScalar(a.DataF, 2.0F)))
                    End If
                End Sub)
        End Function

        Friend Function abs(a As Variable) As Variable
            Dim result As New Variable(KF().Abs(a.DataF))
            Dim x As Single() = a.DataF.Data

            Return GradientTape.AttachF(result, {a}, "Abs",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    Dim d(g.Length - 1) As Single

                    For i As Integer = 0 To d.Length - 1
                        d(i) = If(x(i) > 0.0F, g.Data(i), If(x(i) < 0.0F, -g.Data(i), 0.0F))
                    Next

                    a.AccumulateGradientF(TensorF.Wrap(d, a.Shape))
                End Sub)
        End Function

        Friend Function power(a As Variable, exponent As Double) As Variable
            Dim x As Single() = a.DataF.Data
            Dim y(x.Length - 1) As Single
            Dim d(x.Length - 1) As Single

            For i As Integer = 0 To x.Length - 1
                y(i) = CSng(std.Pow(x(i), exponent))
                d(i) = CSng(exponent * std.Pow(x(i), exponent - 1.0))
            Next

            Dim result As New Variable(TensorF.Wrap(y, a.Shape))
            Dim derivative As TensorF = TensorF.Wrap(d, a.Shape)

            Return GradientTape.AttachF(result, {a}, "Pow",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Multiply(g, derivative))
                End Sub)
        End Function

        Friend Function clip(a As Variable, low As Double, high As Double) As Variable
            Dim result As New Variable(KF().Clip(a.DataF, CSng(low), CSng(high)))
            Dim x As Single() = a.DataF.Data

            Return GradientTape.AttachF(result, {a}, "Clip",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    Dim d(g.Length - 1) As Single

                    For i As Integer = 0 To d.Length - 1
                        If x(i) >= low AndAlso x(i) <= high Then
                            d(i) = g.Data(i)
                        End If
                    Next

                    a.AccumulateGradientF(TensorF.Wrap(d, a.Shape))
                End Sub)
        End Function

#End Region

#Region "激活函数"

        Friend Function relu(a As Variable) As Variable
            Dim x As Single() = a.DataF.Data
            Dim mask(x.Length - 1) As Single

            For i As Integer = 0 To x.Length - 1
                mask(i) = If(x(i) > 0.0F, 1.0F, 0.0F)
            Next

            Dim maskTensor As TensorF = TensorF.Wrap(mask, a.Shape)
            Dim result As New Variable(KF().Relu(a.DataF))

            Return GradientTape.AttachF(result, {a}, "ReLU",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Multiply(g, maskTensor))
                End Sub)
        End Function

        Friend Function leaky_relu(a As Variable, Optional alpha As Double = 0.01) As Variable
            Dim x As Single() = a.DataF.Data
            Dim y(x.Length - 1) As Single
            Dim d(x.Length - 1) As Single

            For i As Integer = 0 To x.Length - 1
                If x(i) > 0.0F Then
                    y(i) = x(i)
                    d(i) = 1.0F
                Else
                    y(i) = CSng(alpha) * x(i)
                    d(i) = CSng(alpha)
                End If
            Next

            Dim result As New Variable(TensorF.Wrap(y, a.Shape))
            Dim derivative As TensorF = TensorF.Wrap(d, a.Shape)

            Return GradientTape.AttachF(result, {a}, "LeakyReLU",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Multiply(g, derivative))
                End Sub)
        End Function

        Friend Function elu(a As Variable, Optional alpha As Double = 1.0) As Variable
            Dim x As Single() = a.DataF.Data
            Dim y(x.Length - 1) As Single
            Dim d(x.Length - 1) As Single

            For i As Integer = 0 To x.Length - 1
                If x(i) > 0.0F Then
                    y(i) = x(i)
                    d(i) = 1.0F
                Else
                    y(i) = CSng(alpha * (std.Exp(x(i)) - 1.0))
                    d(i) = y(i) + CSng(alpha)
                End If
            Next

            Dim result As New Variable(TensorF.Wrap(y, a.Shape))
            Dim derivative As TensorF = TensorF.Wrap(d, a.Shape)

            Return GradientTape.AttachF(result, {a}, "ELU",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Multiply(g, derivative))
                End Sub)
        End Function

        Friend Function gelu(a As Variable) As Variable
            Const c As Double = 0.7978845608028654
            Const k As Double = 0.044715

            Dim x As Single() = a.DataF.Data
            Dim y(x.Length - 1) As Single
            Dim d(x.Length - 1) As Single

            For i As Integer = 0 To x.Length - 1
                Dim xv As Double = x(i)
                Dim t As Double = std.Tanh(c * (xv + k * xv * xv * xv))
                y(i) = CSng(0.5 * xv * (1.0 + t))
                d(i) = CSng(0.5 * (1.0 + t) + 0.5 * xv * (1.0 - t * t) * c * (1.0 + 3.0 * k * xv * xv))
            Next

            Dim result As New Variable(TensorF.Wrap(y, a.Shape))
            Dim derivative As TensorF = TensorF.Wrap(d, a.Shape)

            Return GradientTape.AttachF(result, {a}, "GELU",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Multiply(g, derivative))
                End Sub)
        End Function

        Friend Function swish(a As Variable) As Variable
            Dim x As Single() = a.DataF.Data
            Dim s As Single() = KF().Sigmoid(a.DataF).Data
            Dim y(x.Length - 1) As Single
            Dim d(x.Length - 1) As Single

            For i As Integer = 0 To x.Length - 1
                y(i) = x(i) * s(i)
                d(i) = s(i) + x(i) * s(i) * (1.0F - s(i))
            Next

            Dim result As New Variable(TensorF.Wrap(y, a.Shape))
            Dim derivative As TensorF = TensorF.Wrap(d, a.Shape)

            Return GradientTape.AttachF(result, {a}, "Swish",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Multiply(g, derivative))
                End Sub)
        End Function

        Friend Function sigmoid(a As Variable) As Variable
            Dim y As TensorF = KF().Sigmoid(a.DataF)
            Dim result As New Variable(y)

            Return GradientTape.AttachF(result, {a}, "Sigmoid",
                Sub(g As TensorF)
                    If a.RequiresGrad Then
                        Dim oneMinus As TensorF = KF().AddScalar(KF().Negate(y), 1.0F)
                        a.AccumulateGradientF(KF().Multiply(g, KF().Multiply(y, oneMinus)))
                    End If
                End Sub)
        End Function

        Friend Function tanh(a As Variable) As Variable
            Dim y As TensorF = KF().Tanh(a.DataF)
            Dim result As New Variable(y)

            Return GradientTape.AttachF(result, {a}, "Tanh",
                Sub(g As TensorF)
                    If a.RequiresGrad Then
                        Dim oneMinus As TensorF = KF().AddScalar(KF().Negate(KF().Multiply(y, y)), 1.0F)
                        a.AccumulateGradientF(KF().Multiply(g, oneMinus))
                    End If
                End Sub)
        End Function

        Friend Function softplus(a As Variable) As Variable
            Dim x As Single() = a.DataF.Data
            Dim y(x.Length - 1) As Single
            Dim d(x.Length - 1) As Single

            For i As Integer = 0 To x.Length - 1
                Dim v As Double = x(i)
                y(i) = CSng(std.Max(v, 0.0) + std.Log(1.0 + std.Exp(-std.Abs(v))))
                d(i) = CSng(1.0 / (1.0 + std.Exp(-v)))
            Next

            Dim result As New Variable(TensorF.Wrap(y, a.Shape))
            Dim derivative As TensorF = TensorF.Wrap(d, a.Shape)

            Return GradientTape.AttachF(result, {a}, "Softplus",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Multiply(g, derivative))
                End Sub)
        End Function

        Friend Function softmax(a As Variable, Optional axis As Integer = -1) As Variable
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, a.Rank)
            Dim y As TensorF = KF().Softmax(a.DataF, ax)
            Dim result As New Variable(y)

            Return GradientTape.AttachF(result, {a}, "Softmax",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    Dim gy As TensorF = KF().Multiply(g, y)
                    Dim s As TensorF = KF().Sum(gy, ax, keepdims:=True)
                    Dim bs As TensorF = KerasBackend.BroadcastToF(s, y.Shape)
                    a.AccumulateGradientF(KF().Multiply(y, KF().Subtract(g, bs)))
                End Sub)
        End Function

        Friend Function log_softmax(a As Variable, Optional axis As Integer = -1) As Variable
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, a.Rank)
            Dim y As TensorF = KF().LogSoftmax(a.DataF, ax)
            Dim result As New Variable(y)

            Return GradientTape.AttachF(result, {a}, "LogSoftmax",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    Dim s As TensorF = KF().Sum(g, ax, keepdims:=True)
                    Dim bs As TensorF = KerasBackend.BroadcastToF(s, y.Shape)
                    Dim e As TensorF = KF().Exp(y)
                    a.AccumulateGradientF(KF().Subtract(g, KF().Multiply(e, bs)))
                End Sub)
        End Function

#End Region

#Region "矩阵与形状"

        Friend Function matmul(a As Variable, b As Variable) As Variable
            If a.Rank < 2 OrElse b.Rank <> 2 Then
                Throw New ArgumentException("matmul 要求 a 至少二维、b 为二维")
            End If

            Dim rows As Integer = a.Length \ a.Shape(a.Rank - 1)
            Dim cols As Integer = a.Shape(a.Rank - 1)
            Dim n As Integer = b.Shape(1)

            If cols <> b.Shape(0) Then
                Throw New ArgumentException($"matmul 维度不匹配：{cols} != {b.Shape(0)}")
            End If

            Dim a2 As TensorF = TensorF.Wrap(a.DataF.Data, {rows, cols})
            Dim y2 As TensorF = KF().MatMul(a2, b.DataF)
            Dim outShape(a.Rank - 1) As Integer

            For i As Integer = 0 To a.Rank - 2
                outShape(i) = a.Shape(i)
            Next

            outShape(a.Rank - 1) = n

            Dim result As New Variable(TensorF.Wrap(y2.Data, outShape))

            Return GradientTape.AttachF(result, {a, b}, "MatMul",
                Sub(g As TensorF)
                    Dim g2 As TensorF = TensorF.Wrap(g.Data, {rows, n})

                    If a.RequiresGrad Then
                        Dim da2 As TensorF = KF().MatMul(g2, KF().Transpose(b.DataF))
                        a.AccumulateGradientF(TensorF.Wrap(da2.Data, a.Shape))
                    End If

                    If b.RequiresGrad Then
                        b.AccumulateGradientF(KF().MatMul(KF().Transpose(a2), g2))
                    End If
                End Sub)
        End Function

        Friend Function transpose(a As Variable) As Variable
            If a.Rank <> 2 Then
                Throw New ArgumentException("transpose 目前只支持二维张量")
            End If

            Dim result As New Variable(KF().Transpose(a.DataF))

            Return GradientTape.AttachF(result, {a}, "Transpose",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(KF().Transpose(g))
                End Sub)
        End Function

        Friend Function reshape(a As Variable, ParamArray shape As Integer()) As Variable
            Dim resolved As Integer() = ResolveShape(a.Length, shape)
            Dim result As New Variable(TensorF.Wrap(a.DataF.Data, resolved))

            Return GradientTape.AttachF(result, {a}, "Reshape",
                Sub(g As TensorF)
                    If a.RequiresGrad Then a.AccumulateGradientF(TensorF.Wrap(g.Data, a.Shape))
                End Sub)
        End Function

        Private Function ResolveShape(total As Integer, shape As Integer()) As Integer()
            Dim known As Long = 1
            Dim missing As Integer = -1
            Dim result(shape.Length - 1) As Integer

            For i As Integer = 0 To shape.Length - 1
                If shape(i) = -1 Then
                    If missing >= 0 Then
                        Throw New ArgumentException("形状中最多只能有一个 -1")
                    End If

                    missing = i
                Else
                    result(i) = shape(i)
                    known *= shape(i)
                End If
            Next

            If missing >= 0 Then
                result(missing) = CInt(total \ known)
            End If

            If KerasBackend.SizeOf(result) <> total Then
                Throw New ArgumentException(
                    $"reshape 的元素总数不匹配：{total} vs {KerasBackend.SizeOf(result)}")
            End If

            Return result
        End Function

        Friend Function take_rows(t As TensorF, indices As Integer()) As TensorF
            Return KerasBackend.TakeRowsF(t, indices)
        End Function

#End Region

#Region "归约"

        Friend Function sum(a As Variable, Optional axis As Integer? = Nothing,
                            Optional keepdims As Boolean = False) As Variable
            Dim result As New Variable(KF().Sum(a.DataF, axis, keepdims))

            Return GradientTape.AttachF(result, {a}, "Sum",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    If Not axis.HasValue Then
                        a.AccumulateGradientF(KerasBackend.BroadcastToF(g, a.Shape))
                    Else
                        Dim ax As Integer = KerasBackend.NormalizeAxis(axis.Value, a.Rank)
                        a.AccumulateGradientF(KerasBackend.ExpandAxisF(g, ax, a.Shape))
                    End If
                End Sub)
        End Function

        Friend Function mean(a As Variable, Optional axis As Integer? = Nothing,
                             Optional keepdims As Boolean = False) As Variable
            Dim result As New Variable(KF().Mean(a.DataF, axis, keepdims))
            Dim count As Double

            If Not axis.HasValue Then
                count = a.Length
            Else
                count = a.Shape(KerasBackend.NormalizeAxis(axis.Value, a.Rank))
            End If

            Return GradientTape.AttachF(result, {a}, "Mean",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    Dim scaled As TensorF = KF().DivideScalar(g, CSng(count))

                    If Not axis.HasValue Then
                        a.AccumulateGradientF(KerasBackend.BroadcastToF(scaled, a.Shape))
                    Else
                        Dim ax As Integer = KerasBackend.NormalizeAxis(axis.Value, a.Rank)
                        a.AccumulateGradientF(KerasBackend.ExpandAxisF(scaled, ax, a.Shape))
                    End If
                End Sub)
        End Function

        Friend Function max(a As Variable, Optional axis As Integer? = Nothing,
                            Optional keepdims As Boolean = False) As Variable
            Dim result As New Variable(KF().Max(a.DataF, axis, keepdims))

            Return GradientTape.AttachF(result, {a}, "Max",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    If Not axis.HasValue Then
                        Dim x As Single() = a.DataF.Data
                        Dim d(a.Length - 1) As Single
                        Dim best As Single = x(0)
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

                        a.AccumulateGradientF(TensorF.Wrap(d, a.Shape))
                    Else
                        Dim ax As Integer = KerasBackend.NormalizeAxis(axis.Value, a.Rank)
                        a.AccumulateGradientF(ReduceExtremeBackward(g, a.DataF, ax, takeMax:=True))
                    End If
                End Sub)
        End Function

        Friend Function min(a As Variable, Optional axis As Integer? = Nothing,
                            Optional keepdims As Boolean = False) As Variable
            Dim result As New Variable(KF().Min(a.DataF, axis, keepdims))

            Return GradientTape.AttachF(result, {a}, "Min",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    If Not axis.HasValue Then
                        Dim x As Single() = a.DataF.Data
                        Dim d(a.Length - 1) As Single
                        Dim best As Single = x(0)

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

                        a.AccumulateGradientF(TensorF.Wrap(d, a.Shape))
                    Else
                        Dim ax As Integer = KerasBackend.NormalizeAxis(axis.Value, a.Rank)
                        a.AccumulateGradientF(ReduceExtremeBackward(g, a.DataF, ax, takeMax:=False))
                    End If
                End Sub)
        End Function

        Private Function ReduceExtremeBackward(g As TensorF, x As TensorF, axis As Integer,
                                              takeMax As Boolean) As TensorF
            Dim shape As Integer() = x.Shape
            Dim axisSize As Integer = shape(axis)
            Dim outer As Integer = 1, inner As Integer = 1

            For i As Integer = 0 To axis - 1
                outer *= shape(i)
            Next

            For i As Integer = axis + 1 To shape.Length - 1
                inner *= shape(i)
            Next

            Dim src As Single() = x.Data
            Dim gi As Single() = g.Data
            Dim d(x.Length - 1) As Single

            For o As Integer = 0 To outer - 1
                For i As Integer = 0 To inner - 1
                    Dim best As Single = If(takeMax, Single.NegativeInfinity, Single.PositiveInfinity)
                    Dim baseIndex As Integer = o * axisSize * inner + i

                    For k As Integer = 0 To axisSize - 1
                        Dim v As Single = src(baseIndex + k * inner)

                        If takeMax Then
                            If v > best Then best = v
                        Else
                            If v < best Then best = v
                        End If
                    Next

                    Dim count As Integer = 0

                    For k As Integer = 0 To axisSize - 1
                        If src(baseIndex + k * inner) = best Then count += 1
                    Next

                    Dim upstream As Single = gi(o * inner + i) / count

                    For k As Integer = 0 To axisSize - 1
                        If src(baseIndex + k * inner) = best Then
                            d(baseIndex + k * inner) += upstream
                        End If
                    Next
                Next
            Next

            Return TensorF.Wrap(d, shape)
        End Function

        Friend Function argmax(a As Variable, Optional axis As Integer? = Nothing) As TensorF
            Return KF().ArgMax(a.DataF, axis)
        End Function

#End Region

#Region "拼接、切片、填充"

        Friend Function concatenate(values As Variable(), Optional axis As Integer = -1) As Variable
            Dim rank As Integer = values(0).Rank
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, rank)
            Dim sizes(values.Length - 1) As Integer
            Dim axisSize As Integer = 0

            For i As Integer = 0 To values.Length - 1
                sizes(i) = values(i).Shape(ax)
                axisSize += sizes(i)
            Next

            Dim outShape As Integer() = CType(values(0).Shape.Clone(), Integer())
            outShape(ax) = axisSize

            Dim outer As Integer = 1, inner As Integer = 1

            For i As Integer = 0 To ax - 1
                outer *= outShape(i)
            Next

            For i As Integer = ax + 1 To outShape.Length - 1
                inner *= outShape(i)
            Next

            Dim buffer(KerasBackend.SizeOf(outShape) - 1) As Single
            Dim offset As Integer = 0

            For v As Integer = 0 To values.Length - 1
                Dim src As Single() = values(v).DataF.Data

                For o As Integer = 0 To outer - 1
                    Dim srcRow As Integer = o * sizes(v) * inner
                    Dim dstRow As Integer = (o * axisSize + offset) * inner
                    Call Array.Copy(src, srcRow, buffer, dstRow, sizes(v) * inner)
                Next

                offset += sizes(v)
            Next

            Dim result As New Variable(TensorF.Wrap(buffer, outShape))

            Return GradientTape.AttachF(result, values, "Concatenate",
                Sub(g As TensorF)
                    Dim start As Integer = 0

                    For v As Integer = 0 To values.Length - 1
                        If values(v).RequiresGrad Then
                            values(v).AccumulateGradientF(SliceF(g, ax, start, sizes(v), outShape))
                        End If

                        start += sizes(v)
                    Next
                End Sub)
        End Function

        Friend Function stack(values As Variable(), Optional axis As Integer = 0) As Variable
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

        Friend Function slice(a As Variable, axis As Integer, start As Integer, length As Integer) As Variable
            Dim ax As Integer = KerasBackend.NormalizeAxis(axis, a.Rank)
            Dim result As New Variable(SliceF(a.DataF, ax, start, length, a.Shape))
            Dim shape As Integer() = a.Shape

            Return GradientTape.AttachF(result, {a}, "Slice",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    Dim axisSize As Integer = shape(ax)
                    Dim outer As Integer = 1, inner As Integer = 1

                    For i As Integer = 0 To ax - 1
                        outer *= shape(i)
                    Next

                    For i As Integer = ax + 1 To shape.Length - 1
                        inner *= shape(i)
                    Next

                    Dim d(KerasBackend.SizeOf(shape) - 1) As Single
                    Dim src As Single() = g.Data

                    For o As Integer = 0 To outer - 1
                        For k As Integer = 0 To length - 1
                            Dim srcBase As Integer = (o * length + k) * inner
                            Dim dstBase As Integer = (o * axisSize + start + k) * inner

                            For i As Integer = 0 To inner - 1
                                d(dstBase + i) += src(srcBase + i)
                            Next
                        Next
                    Next

                    a.AccumulateGradientF(TensorF.Wrap(d, shape))
                End Sub)
        End Function

        Private Function SliceF(t As TensorF, axis As Integer, start As Integer,
                                length As Integer, shape As Integer()) As TensorF
            Dim axisSize As Integer = shape(axis)
            Dim outer As Integer = 1, inner As Integer = 1

            For i As Integer = 0 To axis - 1
                outer *= shape(i)
            Next

            For i As Integer = axis + 1 To shape.Length - 1
                inner *= shape(i)
            Next

            Dim outShape As Integer() = CType(shape.Clone(), Integer())
            outShape(axis) = length
            Dim buffer(KerasBackend.SizeOf(outShape) - 1) As Single
            Dim src As Single() = t.Data

            For o As Integer = 0 To outer - 1
                Dim srcRow As Integer = (o * axisSize + start) * inner
                Dim dstRow As Integer = (o * length) * inner
                Call Array.Copy(src, srcRow, buffer, dstRow, length * inner)
            Next

            Return TensorF.Wrap(buffer, outShape)
        End Function

        Friend Function pad(x As Variable, top As Integer, bottom As Integer,
                            left As Integer, right As Integer, Optional value As Double = 0.0) As Variable
            Dim result As New Variable(
                KerasBackend.PadTensorF(x.DataF, top, bottom, left, right, CSng(value)))

            Return GradientTape.AttachF(result, {x}, "Pad",
                Sub(g As TensorF)
                    If x.RequiresGrad Then
                        x.AccumulateGradientF(KerasBackend.CropTensorF(g, top, bottom, left, right))
                    End If
                End Sub)
        End Function

#End Region

#Region "卷积与池化"

        Friend Function conv2d(x As Variable, filters As Variable, bias As Variable,
                               stride As Integer, padding As Integer) As Variable
            Dim y As TensorF = KF().Conv2D(x.DataF, filters.DataF,
                                           If(bias Is Nothing, Nothing, bias.DataF), stride, padding)
            Dim result As New Variable(y)
            Dim inputs As Variable()

            If bias Is Nothing Then
                inputs = {x, filters}
            Else
                inputs = {x, filters, bias}
            End If

            Return GradientTape.AttachF(result, inputs, "Conv2D",
                Sub(g As TensorF)
                    If x.RequiresGrad Then
                        x.AccumulateGradientF(KF().Conv2DBackwardInput(
                            g, filters.DataF, x.Shape, stride, padding))
                    End If

                    If filters.RequiresGrad Then
                        filters.AccumulateGradientF(KF().Conv2DBackwardFilter(
                            g, x.DataF, filters.Shape, stride, padding))
                    End If

                    If bias IsNot Nothing AndAlso bias.RequiresGrad Then
                        bias.AccumulateGradientF(KF().Conv2DBackwardBias(g))
                    End If
                End Sub)
        End Function

        Friend Function max_pool2d(x As Variable, size As Integer, stride As Integer,
                                   padding As Integer) As Variable
            Dim argMax As TensorF = Nothing
            Dim y As TensorF = KF().MaxPool2D(x.DataF, size, stride, padding, argMax)

            Return GradientTape.AttachF(New Variable(y), {x}, "MaxPool2D",
                Sub(g As TensorF)
                    If x.RequiresGrad Then
                        x.AccumulateGradientF(KF().MaxPool2DBackward(g, argMax, x.Shape))
                    End If
                End Sub)
        End Function

        Friend Function average_pool2d(x As Variable, size As Integer, stride As Integer,
                                       padding As Integer) As Variable
            Return average_pool2d(x, size, stride, padding, padding, padding, padding)
        End Function

        Friend Function average_pool2d(x As Variable, size As Integer, stride As Integer,
                                       top As Integer, bottom As Integer,
                                       left As Integer, right As Integer) As Variable
            Dim n As Integer = x.Shape(0), h As Integer = x.Shape(1)
            Dim w As Integer = x.Shape(2), c As Integer = x.Shape(3)
            Dim outH As Integer = (h + top + bottom - size) \ stride + 1
            Dim outW As Integer = (w + left + right - size) \ stride + 1

            If outH <= 0 OrElse outW <= 0 Then
                Throw New ArgumentException($"平均池化输出尺寸非法：{outH}x{outW}")
            End If

            Dim result = New TensorF(n, outH, outW, c)
            Dim src As Single() = x.DataF.Data
            Dim dst As Single() = result.Data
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

                            dst(((b * outH + oh) * outW + ow) * c + ch) = CSng(sum / count)
                        Next
                    Next
                Next
            Next

            Return GradientTape.AttachF(New Variable(result), {x}, "AveragePool2D",
                Sub(g As TensorF)
                    If Not x.RequiresGrad Then Return

                    Dim d(x.Length - 1) As Single
                    Dim gi As Single() = g.Data

                    For b As Integer = 0 To n - 1
                        For oh As Integer = 0 To outH - 1
                            For ow As Integer = 0 To outW - 1
                                Dim count As Integer = counts(oh * outW + ow)

                                For ch As Integer = 0 To c - 1
                                    Dim upstream As Single = gi(((b * outH + oh) * outW + ow) * c + ch) / count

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

                    x.AccumulateGradientF(TensorF.Wrap(d, x.Shape))
                End Sub)
        End Function

#End Region

#Region "丢弃、查表"

        Friend Function dropout(x As Variable, rate As Double, training As Boolean) As Variable
            If Not training OrElse rate <= 0.0 Then
                Return x
            End If

            Dim scale As Single = CSng(1.0 / (1.0 - rate))
            Dim mask(x.Length - 1) As Single

            For i As Integer = 0 To mask.Length - 1
                mask(i) = If(KerasBackend.NextDouble() < rate, 0.0F, scale)
            Next

            Dim maskTensor As TensorF = TensorF.Wrap(mask, x.Shape)
            Dim result As New Variable(KF().Multiply(x.DataF, maskTensor))

            Return GradientTape.AttachF(result, {x}, "Dropout",
                Sub(g As TensorF)
                    If x.RequiresGrad Then
                        x.AccumulateGradientF(KF().Multiply(g, maskTensor))
                    End If
                End Sub)
        End Function

        Friend Function gather_last(a As Variable, indices As Double()) As Variable
            If a.Rank <> 2 Then
                Throw New ArgumentException("gather_last 要求二维张量")
            End If

            Dim rows As Integer = a.Shape(0)
            Dim cols As Integer = a.Shape(1)

            If indices.Length <> rows Then
                Throw New ArgumentException($"下标数量 {indices.Length} 与行数 {rows} 不一致")
            End If

            Dim picked As New TensorF(rows, 1)
            Dim dst As Single() = picked.Data
            Dim src As Single() = a.DataF.Data
            Dim idx(rows - 1) As Integer

            For r As Integer = 0 To rows - 1
                idx(r) = CInt(std.Round(indices(r)))
                dst(r) = src(r * cols + idx(r))
            Next

            Return GradientTape.AttachF(New Variable(picked), {a}, "Gather",
                Sub(g As TensorF)
                    If Not a.RequiresGrad Then Return

                    Dim d(a.Length - 1) As Single

                    For r As Integer = 0 To rows - 1
                        d(r * cols + idx(r)) += g.Data(r)
                    Next

                    a.AccumulateGradientF(TensorF.Wrap(d, a.Shape))
                End Sub)
        End Function

        Friend Function embedding_lookup(table As Variable, ids As Double()) As Variable
            If table.Rank <> 2 Then
                Throw New ArgumentException("embedding 表必须二维")
            End If

            Dim inputDim As Integer = table.Shape(0)
            Dim dimension As Integer = table.Shape(1)
            Dim count As Integer = ids.Length
            Dim buffer(count * dimension - 1) As Single
            Dim src As Single() = table.DataF.Data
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

            Dim values As New TensorF(buffer, count, dimension)
            Dim result As New Variable(values)

            Return GradientTape.AttachF(result, {table}, "EmbeddingLookup",
                Sub(g As TensorF)
                    If Not table.RequiresGrad Then Return

                    Dim d(table.Length - 1) As Single
                    Dim gi As Single() = g.Data

                    For i As Integer = 0 To count - 1
                        For j As Integer = 0 To dimension - 1
                            d(idx(i) * dimension + j) += gi(i * dimension + j)
                        Next
                    Next

                    table.AccumulateGradientF(TensorF.Wrap(d, table.Shape))
                End Sub)
        End Function

#End Region

    End Module

End Namespace
