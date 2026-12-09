' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\autograd\Functions.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports TensorKernel = Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute.ITensorCompute
Imports std = System.Math

Namespace autograd

    ''' <summary>
    ''' 可微算子库：每个方法返回带计算图的新 <see cref="Variable"/>，反向逻辑直接复用
    ''' <c>Tensor.computeKernel</c> 的既有算子。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 与 <c>Tensor</c> 上的同名运算符相比，这里显式处理两件 <c>Tensor</c> 不管的事：
    ''' 形状广播（后端要求两侧形状完全相同）与梯度传播（<c>Tensor</c> 只有 <c>Gradient</c> 字段，
    ''' 没有反传引擎）。
    ''' </para>
    ''' <para>
    ''' 所有方法在<b>没有输入需要梯度</b>或 <see cref="Torch.NoGrad"/> 作用域内退化为普通张量运算，
    ''' 不产生计算图。
    ''' </para>
    ''' </remarks>
    Public Module Functions

        ''' <summary>统一的算子后端。</summary>
        Friend ReadOnly Property Kernel As TensorKernel
            Get
                Return Tensor.computeKernel
            End Get
        End Property

        ''' <summary>构造输出变量并按需挂到计算图上。</summary>
        Private Function Make(data As Tensor, inputs As Variable(), op As String,
                              backward As Action(Of Tensor)) As Variable
            Dim requiresGrad As Boolean = Tape.Recording AndAlso AnyRequiresGrad(inputs)
            Dim result As New Variable(data, requiresGrad)

            Return Tape.Attach(result, inputs, op, backward)
        End Function

        Private Function AnyRequiresGrad(inputs As Variable()) As Boolean
            For Each input As Variable In inputs
                If input IsNot Nothing AndAlso input.RequiresGrad Then
                    Return True
                End If
            Next

            Return False
        End Function

        ''' <summary>把一个梯度的贡献累加到输入变量上。</summary>
        ''' <param name="input">目标变量</param>
        ''' <param name="gradient">梯度</param>
        Friend Sub AddGrad(input As Variable, gradient As Tensor)
            If input Is Nothing OrElse Not input.RequiresGrad Then
                Return
            End If

            Call input.AccumulateGradient(gradient)
        End Sub

#Region "逐元素 - 二元"

        ''' <summary>逐元素加法（支持 NumPy 式广播）。</summary>
        Public Function Add(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = BroadcastShape(a.Shape, b.Shape)
            Dim left As Tensor = BroadcastTo(a.Data, shape)
            Dim right As Tensor = BroadcastTo(b.Data, shape)
            Dim result As Tensor = Kernel.Add(left, right)

            Return Make(result, {a, b}, "Add",
                        Sub(g)
                            Call AddGrad(a, SumToShape(g, a.Shape))
                            Call AddGrad(b, SumToShape(g, b.Shape))
                        End Sub)
        End Function

        ''' <summary>逐元素减法（支持广播）。</summary>
        Public Function Subtract(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = BroadcastShape(a.Shape, b.Shape)
            Dim left As Tensor = BroadcastTo(a.Data, shape)
            Dim right As Tensor = BroadcastTo(b.Data, shape)
            Dim result As Tensor = Kernel.Subtract(left, right)

            Return Make(result, {a, b}, "Subtract",
                        Sub(g)
                            Call AddGrad(a, SumToShape(g, a.Shape))
                            Call AddGrad(b, Kernel.Negate(SumToShape(g, b.Shape)))
                        End Sub)
        End Function

        ''' <summary>逐元素乘法（支持广播）。</summary>
        Public Function Multiply(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = BroadcastShape(a.Shape, b.Shape)
            Dim left As Tensor = BroadcastTo(a.Data, shape)
            Dim right As Tensor = BroadcastTo(b.Data, shape)
            Dim result As Tensor = Kernel.Multiply(left, right)

            Return Make(result, {a, b}, "Multiply",
                        Sub(g)
                            Call AddGrad(a, SumToShape(Kernel.Multiply(g, right), a.Shape))
                            Call AddGrad(b, SumToShape(Kernel.Multiply(g, left), b.Shape))
                        End Sub)
        End Function

        ''' <summary>逐元素除法（支持广播）。</summary>
        Public Function Divide(a As Variable, b As Variable) As Variable
            Dim shape As Integer() = BroadcastShape(a.Shape, b.Shape)
            Dim left As Tensor = BroadcastTo(a.Data, shape)
            Dim right As Tensor = BroadcastTo(b.Data, shape)
            Dim result As Tensor = Kernel.Divide(left, right)

            Return Make(result, {a, b}, "Divide",
                        Sub(g)
                            Call AddGrad(a, SumToShape(Kernel.Divide(g, right), a.Shape))
                            Call AddGrad(b, Kernel.Negate(SumToShape(Kernel.Divide(Kernel.Multiply(g, result), right), b.Shape)))
                        End Sub)
        End Function

        ''' <summary>取负。</summary>
        Public Function Negate(x As Variable) As Variable
            Dim result As Tensor = Kernel.Negate(x.Data)

            Return Make(result, {x}, "Negate", Sub(g) Call AddGrad(x, Kernel.Negate(g)))
        End Function

        ''' <summary>绝对值。</summary>
        Public Function Abs(x As Variable) As Variable
            Dim result As Tensor = Kernel.Abs(x.Data)
            Dim sign As Tensor = Broadcast.SignOf(x.Data)

            Return Make(result, {x}, "Abs", Sub(g) Call AddGrad(x, Kernel.Multiply(g, sign)))
        End Function

        ''' <summary>幂（标量指数）。</summary>
        ''' <param name="x">底数</param>
        ''' <param name="exponent">指数</param>
        Public Function Power(x As Variable, exponent As Double) As Variable
            Dim result As Tensor = Kernel.Pow(x.Data, exponent)

            Return Make(result, {x}, "Pow",
                        Sub(g)
                            Dim baseGrad As Tensor = Kernel.Pow(x.Data, exponent - 1.0)
                            Call AddGrad(x, Kernel.MultiplyScalar(Kernel.Multiply(g, baseGrad), exponent))
                        End Sub)
        End Function

#End Region

#Region "矩阵"

        ''' <summary>二维矩阵乘法。</summary>
        Public Function MatMul(a As Variable, b As Variable) As Variable
            Dim result As Tensor = Kernel.MatMul(a.Data, b.Data)

            Return Make(result, {a, b}, "MatMul",
                        Sub(g)
                            Call AddGrad(a, Kernel.MatMul(g, Kernel.Transpose(b.Data)))
                            Call AddGrad(b, Kernel.MatMul(Kernel.Transpose(a.Data), g))
                        End Sub)
        End Function

        ''' <summary>二维转置。</summary>
        Public Function Transpose(x As Variable) As Variable
            Dim result As Tensor = Kernel.Transpose(x.Data)

            Return Make(result, {x}, "Transpose", Sub(g) Call AddGrad(x, Kernel.Transpose(g)))
        End Function

#End Region

#Region "归约"

        ''' <summary>求和。省略 <paramref name="axis"/> 时返回标量张量。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="axis">轴；省略表示整体求和</param>
        ''' <param name="keepdims">是否保留被归约的维度（长度为 1）</param>
        Public Function Sum(x As Variable, Optional axis As Integer? = Nothing,
                            Optional keepdims As Boolean = False) As Variable
            Dim result As Tensor = Kernel.Sum(x.Data, axis, keepdims)

            Return Make(result, {x}, "Sum",
                        Sub(g)
                            If axis.HasValue Then
                                Call AddGrad(x, ExpandAxis(g, NormalizeAxis(axis.Value, x.Rank), x.Shape))
                            Else
                                Call AddGrad(x, BroadcastTo(g, x.Shape))
                            End If
                        End Sub)
        End Function

        ''' <summary>求均值。省略 <paramref name="axis"/> 时返回标量张量。</summary>
        Public Function Mean(x As Variable, Optional axis As Integer? = Nothing,
                             Optional keepdims As Boolean = False) As Variable
            Dim result As Tensor = Kernel.Mean(x.Data, axis, keepdims)

            Return Make(result, {x}, "Mean",
                        Sub(g)
                            Dim count As Double = If(axis.HasValue, x.Shape(NormalizeAxis(axis.Value, x.Rank)), x.Length)
                            Dim expanded As Tensor

                            If axis.HasValue Then
                                expanded = ExpandAxis(g, NormalizeAxis(axis.Value, x.Rank), x.Shape)
                            Else
                                expanded = BroadcastTo(g, x.Shape)
                            End If

                            Call AddGrad(x, Kernel.MultiplyScalar(expanded, 1.0 / count))
                        End Sub)
        End Function

#End Region

#Region "形状"

        ''' <summary>改变形状（数据顺序不变）。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="shape">目标形状</param>
        Public Function Reshape(x As Variable, shape As Integer()) As Variable
            If SizeOf(shape) <> x.Length Then
                Throw New ArgumentException(
                    $"无法把 {x.Length} 个元素重塑为 [{String.Join(", ", shape)}]（共 {SizeOf(shape)} 个）")
            End If

            Dim result As Tensor = New Tensor(x.Data.Data, shape)

            Return Make(result, {x}, "Reshape",
                        Sub(g) Call AddGrad(x, New Tensor(g.Data, x.Shape)))
        End Function

#End Region

#Region "逐元素 - 一元"

        ''' <summary>自然指数。</summary>
        Public Function Exp(x As Variable) As Variable
            Dim result As Tensor = Kernel.Exp(x.Data)

            Return Make(result, {x}, "Exp", Sub(g) Call AddGrad(x, Kernel.Multiply(g, result)))
        End Function

        ''' <summary>自然对数。</summary>
        Public Function Log(x As Variable) As Variable
            Dim result As Tensor = Kernel.Log(x.Data)

            Return Make(result, {x}, "Log", Sub(g) Call AddGrad(x, Kernel.Divide(g, x.Data)))
        End Function

        ''' <summary>平方根。</summary>
        Public Function Sqrt(x As Variable) As Variable
            Dim result As Tensor = Kernel.Sqrt(x.Data)
            Dim doubleRoot As Tensor = Kernel.MultiplyScalar(result, 2.0)

            Return Make(result, {x}, "Sqrt", Sub(g) Call AddGrad(x, Kernel.Divide(g, doubleRoot)))
        End Function

        ''' <summary>双曲正切。</summary>
        Public Function Tanh(x As Variable) As Variable
            Dim result As Tensor = Kernel.Tanh(x.Data)
            Dim square As Tensor = Kernel.Multiply(result, result)
            Dim slope As Tensor = Kernel.Subtract(Tensor.Ones(result.Shape), square)

            Return Make(result, {x}, "Tanh", Sub(g) Call AddGrad(x, Kernel.Multiply(g, slope)))
        End Function

        ''' <summary>S 型函数。</summary>
        Public Function Sigmoid(x As Variable) As Variable
            Dim result As Tensor = Kernel.Sigmoid(x.Data)
            Dim complement As Tensor = Kernel.Subtract(Tensor.Ones(result.Shape), result)
            Dim slope As Tensor = Kernel.Multiply(result, complement)

            Return Make(result, {x}, "Sigmoid", Sub(g) Call AddGrad(x, Kernel.Multiply(g, slope)))
        End Function

        ''' <summary>ReLU。</summary>
        Public Function Relu(x As Variable) As Variable
            Dim result As Tensor = Kernel.Relu(x.Data)
            Dim slope As Tensor = MaskPositive(x.Data, 0.0)

            Return Make(result, {x}, "Relu", Sub(g) Call AddGrad(x, Kernel.Multiply(g, slope)))
        End Function

        ''' <summary>LeakyReLU。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="negativeSlope">负半轴斜率</param>
        Public Function LeakyRelu(x As Variable, Optional negativeSlope As Double = 0.01) As Variable
            Dim result As Tensor = Kernel.LeakyRelu(x.Data, negativeSlope)
            Dim slope As Tensor = MaskPositive(x.Data, negativeSlope)

            Return Make(result, {x}, "LeakyRelu", Sub(g) Call AddGrad(x, Kernel.Multiply(g, slope)))
        End Function

        ''' <summary>ELU。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="alpha">负半轴缩放系数</param>
        Public Function Elu(x As Variable, Optional alpha As Double = 1.0) As Variable
            Dim result As Tensor = Kernel.Elu(x.Data, alpha)
            Dim slope As Tensor = EluSlope(x.Data, result, alpha)

            Return Make(result, {x}, "Elu", Sub(g) Call AddGrad(x, Kernel.Multiply(g, slope)))
        End Function

        ''' <summary>GELU（tanh 近似，与 <c>computeKernel.Gelu</c> 的前向公式一致）。</summary>
        Public Function Gelu(x As Variable) As Variable
            Dim result As Tensor = Kernel.Gelu(x.Data)
            Dim slope As Tensor = GeluSlope(x.Data)

            Return Make(result, {x}, "Gelu", Sub(g) Call AddGrad(x, Kernel.Multiply(g, slope)))
        End Function

        ''' <summary>正半轴取 1、负半轴取 <paramref name="negative"/> 的导数掩码。</summary>
        Private Function MaskPositive(x As Tensor, negative As Double) As Tensor
            Dim result(x.Length - 1) As Double
            Dim source As Double() = x.Data

            For i As Integer = 0 To source.Length - 1
                result(i) = If(source(i) > 0.0, 1.0, negative)
            Next

            Return Tensor.Wrap(result, x.Shape)
        End Function

        Private Function EluSlope(x As Tensor, output As Tensor, alpha As Double) As Tensor
            Dim result(x.Length - 1) As Double
            Dim source As Double() = x.Data
            Dim values As Double() = output.Data

            For i As Integer = 0 To source.Length - 1
                result(i) = If(source(i) > 0.0, 1.0, values(i) + alpha)
            Next

            Return Tensor.Wrap(result, x.Shape)
        End Function

        ''' <summary>
        ''' <c>0.5x(1+tanh(c(x+0.044715x³)))</c> 的导数，其中 <c>c = √(2/π)</c>。
        ''' </summary>
        Private Function GeluSlope(x As Tensor) As Tensor
            Dim c As Double = std.Sqrt(2.0 / std.PI)
            Dim result(x.Length - 1) As Double
            Dim source As Double() = x.Data

            For i As Integer = 0 To source.Length - 1
                Dim v As Double = source(i)
                Dim u As Double = c * (v + 0.044715 * v * v * v)
                Dim t As Double = std.Tanh(u)
                Dim du As Double = c * (1.0 + 3.0 * 0.044715 * v * v)

                result(i) = 0.5 * (1.0 + t) + 0.5 * v * (1.0 - t * t) * du
            Next

            Return Tensor.Wrap(result, x.Shape)
        End Function

#End Region

#Region "归一化激活"

        ''' <summary>Softmax。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="axis">归一化轴，默认最后一维</param>
        Public Function Softmax(x As Variable, Optional axis As Integer = -1) As Variable
            Dim resolved As Integer = NormalizeAxis(axis, x.Rank)
            Dim result As Tensor = Kernel.Softmax(x.Data, resolved)

            Return Make(result, {x}, "Softmax",
                        Sub(g)
                            Dim weighted As Tensor = Kernel.Multiply(g, result)
                            Dim total As Tensor = Kernel.Sum(weighted, resolved, keepdims:=True)
                            Dim shifted As Tensor = Kernel.Subtract(g, BroadcastTo(total, g.Shape))
                            Call AddGrad(x, Kernel.Multiply(result, shifted))
                        End Sub)
        End Function

        ''' <summary>LogSoftmax。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="axis">归一化轴，默认最后一维</param>
        Public Function LogSoftmax(x As Variable, Optional axis As Integer = -1) As Variable
            Dim resolved As Integer = NormalizeAxis(axis, x.Rank)
            Dim result As Tensor = Kernel.LogSoftmax(x.Data, resolved)

            Return Make(result, {x}, "LogSoftmax",
                        Sub(g)
                            Dim total As Tensor = Kernel.Sum(g, resolved, keepdims:=True)
                            Dim spread As Tensor = Kernel.Multiply(Kernel.Exp(result), BroadcastTo(total, g.Shape))
                            Call AddGrad(x, Kernel.Subtract(g, spread))
                        End Sub)
        End Function

#End Region

#Region "卷积与池化"

        ''' <summary>
        ''' 二维卷积。权重张量使用 <b>PyTorch 布局</b> <c>[outC, inC, kH, kW]</c>，
        ''' 输入输出使用后端的 channel-last 布局 <c>[N, H, W, C]</c>。
        ''' </summary>
        ''' <param name="x">输入，形状 (N, H, W, C)</param>
        ''' <param name="weight">卷积核，形状 (outC, inC, kH, kW)</param>
        ''' <param name="bias">偏置，形状 (outC)；可为 Nothing</param>
        ''' <param name="stride">步长</param>
        ''' <param name="padding">零填充宽度</param>
        Public Function Conv2D(x As Variable, weight As Variable, Optional bias As Variable = Nothing,
                               Optional stride As Integer = 1, Optional padding As Integer = 0) As Variable
            If weight.Rank <> 4 Then
                Throw New ArgumentException($"卷积核必须是 4 维 [outC, inC, kH, kW]，实际为 [{String.Join(", ", weight.Shape)}]")
            End If

            Dim filter As Tensor = ToKernelLayout(weight.Data)
            Dim result As Tensor = Kernel.Conv2D(x.Data, filter, If(bias Is Nothing, Nothing, bias.Data), stride, padding)

            Return Make(result, {x, weight, bias}, "Conv2D",
                        Sub(g)
                            If x.RequiresGrad Then
                                Call AddGrad(x, Kernel.Conv2DBackwardInput(g, filter, x.Shape, stride, padding))
                            End If

                            If weight.RequiresGrad Then
                                Dim filterGrad As Tensor = Kernel.Conv2DBackwardFilter(g, x.Data, filter.Shape, stride, padding)
                                Call AddGrad(weight, ToWeightLayout(filterGrad))
                            End If

                            If bias IsNot Nothing Then
                                Call AddGrad(bias, Kernel.Conv2DBackwardBias(g))
                            End If
                        End Sub)
        End Function

        ''' <summary>二维最大池化。</summary>
        ''' <param name="x">输入，形状 (N, H, W, C)</param>
        ''' <param name="size">窗口边长</param>
        ''' <param name="stride">步长；0 或负数表示等于 <paramref name="size"/></param>
        ''' <param name="padding">零填充宽度</param>
        Public Function MaxPool2D(x As Variable, size As Integer, Optional stride As Integer = 0,
                                  Optional padding As Integer = 0) As Variable
            Dim resolvedStride As Integer = If(stride <= 0, size, stride)
            Dim argMax As Tensor = Nothing
            Dim result As Tensor = Kernel.MaxPool2D(x.Data, size, resolvedStride, padding, argMax)

            Return Make(result, {x}, "MaxPool2D",
                        Sub(g) Call AddGrad(x, Kernel.MaxPool2DBackward(g, argMax, x.Shape)))
        End Function

        ''' <summary>把 torch 布局的卷积核 <c>[outC, inC, kH, kW]</c> 重排为后端的 <c>[kH, kW, inC, outC]</c>。</summary>
        Friend Function ToKernelLayout(weight As Tensor) As Tensor
            Dim shape As Integer() = weight.Shape

            If shape.Length <> 4 Then
                Throw New ArgumentException($"卷积核必须是 4 维，实际为 [{String.Join(", ", shape)}]")
            End If

            Dim outC As Integer = shape(0), inC As Integer = shape(1)
            Dim kernelH As Integer = shape(2), kernelW As Integer = shape(3)
            Dim source As Double() = weight.Data
            Dim result(kernelH * kernelW * inC * outC - 1) As Double

            For oc As Integer = 0 To outC - 1
                For ic As Integer = 0 To inC - 1
                    For ky As Integer = 0 To kernelH - 1
                        For kx As Integer = 0 To kernelW - 1
                            result(((ky * kernelW + kx) * inC + ic) * outC + oc) =
                                source(((oc * inC + ic) * kernelH + ky) * kernelW + kx)
                        Next
                    Next
                Next
            Next

            Return Tensor.Wrap(result, kernelH, kernelW, inC, outC)
        End Function

        ''' <summary>把后端的 <c>[kH, kW, inC, outC]</c> 卷积核梯度重排回 torch 的 <c>[outC, inC, kH, kW]</c>。</summary>
        Friend Function ToWeightLayout(filter As Tensor) As Tensor
            Dim shape As Integer() = filter.Shape
            Dim kernelH As Integer = shape(0), kernelW As Integer = shape(1)
            Dim inC As Integer = shape(2), outC As Integer = shape(3)
            Dim source As Double() = filter.Data
            Dim result(outC * inC * kernelH * kernelW - 1) As Double

            For oc As Integer = 0 To outC - 1
                For ic As Integer = 0 To inC - 1
                    For ky As Integer = 0 To kernelH - 1
                        For kx As Integer = 0 To kernelW - 1
                            result(((oc * inC + ic) * kernelH + ky) * kernelW + kx) =
                                source(((ky * kernelW + kx) * inC + ic) * outC + oc)
                        Next
                    Next
                Next
            Next

            Return Tensor.Wrap(result, outC, inC, kernelH, kernelW)
        End Function

#End Region

#Region "查表与归一化层"

        ''' <summary>嵌入查表：<paramref name="indices"/> 的每个下标取 <paramref name="weight"/> 的一行。</summary>
        ''' <param name="weight">嵌入矩阵，形状 (num_embeddings, embedding_dim)</param>
        ''' <param name="indices">下标序列</param>
        Public Function Embedding(weight As Variable, indices As Integer()) As Variable
            If weight.Rank <> 2 Then
                Throw New ArgumentException($"嵌入矩阵必须是二维，实际为 [{String.Join(", ", weight.Shape)}]")
            End If

            Dim count As Integer = weight.Shape(0), vectorSize As Integer = weight.Shape(1)
            Dim source As Double() = weight.Data.Data
            Dim result(indices.Length * vectorSize - 1) As Double

            For i As Integer = 0 To indices.Length - 1
                Dim index As Integer = indices(i)

                If index < 0 OrElse index >= count Then
                    Throw New ArgumentOutOfRangeException(NameOf(indices),
                        $"第 {i} 个下标 {index} 越界（词表大小 {count}）")
                End If

                Call Array.Copy(source, index * vectorSize, result, i * vectorSize, vectorSize)
            Next

            Dim output As Tensor = New Tensor(result, indices.Length, vectorSize)

            Return Make(output, {weight}, "Embedding",
                        Sub(g)
                            Dim grad(weight.Length - 1) As Double
                            Dim upstream As Double() = g.Data

                            For i As Integer = 0 To indices.Length - 1
                                Dim offset As Integer = indices(i) * vectorSize

                                For d As Integer = 0 To vectorSize - 1
                                    grad(offset + d) += upstream(i * vectorSize + d)
                                Next
                            Next

                            Call AddGrad(weight, Tensor.Wrap(grad, weight.Shape))
                        End Sub)
        End Function

        ''' <summary>
        ''' 层归一化：对每个样本的最后若干维做标准化，再按 <paramref name="gamma"/> /
        ''' <paramref name="beta"/> 做仿射变换。
        ''' </summary>
        ''' <param name="x">输入（按 [样本数, 归一化维度之积] 看待）</param>
        ''' <param name="gamma">缩放参数，缺失表示不做仿射</param>
        ''' <param name="beta">平移参数，缺失表示不做仿射</param>
        ''' <param name="normalizedShape">被归一化的尾部形状</param>
        ''' <param name="eps">数值稳定项</param>
        Public Function LayerNorm(x As Variable, gamma As Variable, beta As Variable,
                                  normalizedShape As Integer(), Optional eps As Double = 1.0E-05) As Variable
            Dim vectorSize As Integer = SizeOf(normalizedShape)

            If vectorSize <= 0 OrElse x.Length Mod vectorSize <> 0 Then
                Throw New ArgumentException(
                    $"输入共 {x.Length} 个元素，不能被归一化形状 [{String.Join(", ", normalizedShape)}]（{vectorSize} 个元素）整除")
            End If

            Dim rows As Integer = x.Length \ vectorSize
            Dim source As Double() = x.Data.Data
            Dim gammaData As Double() = If(gamma Is Nothing, Nothing, gamma.Data.Data)
            Dim betaData As Double() = If(beta Is Nothing, Nothing, beta.Data.Data)
            Dim centered(rows * vectorSize - 1) As Double
            Dim inverse(rows - 1) As Double
            Dim result(rows * vectorSize - 1) As Double

            For r As Integer = 0 To rows - 1
                Dim offset As Integer = r * vectorSize
                Dim mean As Double = 0.0

                For d As Integer = 0 To vectorSize - 1
                    mean += source(offset + d)
                Next

                mean /= vectorSize

                Dim variance As Double = 0.0

                For d As Integer = 0 To vectorSize - 1
                    Dim delta As Double = source(offset + d) - mean
                    centered(offset + d) = delta
                    variance += delta * delta
                Next

                variance /= vectorSize
                inverse(r) = 1.0 / std.Sqrt(variance + eps)

                ' 这里把 centered 就地转成标准化后的 xhat，反向公式直接复用它
                For d As Integer = 0 To vectorSize - 1
                    centered(offset + d) *= inverse(r)

                    Dim value As Double = centered(offset + d)

                    If gammaData IsNot Nothing Then
                        value *= gammaData(d)
                    End If

                    If betaData IsNot Nothing Then
                        value += betaData(d)
                    End If

                    result(offset + d) = value
                Next
            Next

            Dim output As Tensor = New Tensor(result, x.Shape)

            Return Make(output, {x, gamma, beta}, "LayerNorm",
                        Sub(g)
                            Dim upstream As Double() = g.Data
                            Dim gradX(rows * vectorSize - 1) As Double
                            Dim gradGamma(vectorSize - 1) As Double
                            Dim gradBeta(vectorSize - 1) As Double

                            For r As Integer = 0 To rows - 1
                                Dim offset As Integer = r * vectorSize
                                Dim sumGrad As Double = 0.0
                                Dim sumGradCentered As Double = 0.0

                                For d As Integer = 0 To vectorSize - 1
                                    Dim gh As Double = upstream(offset + d)

                                    If gammaData IsNot Nothing Then
                                        gh *= gammaData(d)
                                    End If

                                    sumGrad += gh
                                    sumGradCentered += gh * centered(offset + d)
                                Next

                                For d As Integer = 0 To vectorSize - 1
                                    Dim gh As Double = upstream(offset + d)

                                    If gammaData IsNot Nothing Then
                                        gh *= gammaData(d)
                                    End If

                                    gradX(offset + d) = inverse(r) *
                                        (gh - sumGrad / vectorSize - centered(offset + d) * sumGradCentered / vectorSize)

                                    If gamma IsNot Nothing Then
                                        gradGamma(d) += upstream(offset + d) * centered(offset + d)
                                    End If

                                    If beta IsNot Nothing Then
                                        gradBeta(d) += upstream(offset + d)
                                    End If
                                Next
                            Next

                            Call AddGrad(x, Tensor.Wrap(gradX, x.Shape))

                            If gamma IsNot Nothing Then
                                Call AddGrad(gamma, Tensor.Wrap(gradGamma, gamma.Shape))
                            End If

                            If beta IsNot Nothing Then
                                Call AddGrad(beta, Tensor.Wrap(gradBeta, beta.Shape))
                            End If
                        End Sub)
        End Function

#End Region

#Region "损失函数"

        ''' <summary>交叉熵（输入为 logits，标签为类别下标）。</summary>
        ''' <param name="logits">形状 (N, C)</param>
        ''' <param name="labels">长度 N 的类别下标</param>
        ''' <param name="reduction"><c>mean</c> 或 <c>sum</c></param>
        Public Function CrossEntropy(logits As Variable, labels As Integer(),
                                     Optional reduction As String = "mean") As Variable
            If logits.Rank <> 2 Then
                Throw New ArgumentException($"交叉熵要求 logits 为二维 (N, C)，实际为 [{String.Join(", ", logits.Shape)}]")
            End If

            Dim rows As Integer = logits.Shape(0), classes As Integer = logits.Shape(1)

            If labels Is Nothing OrElse labels.Length <> rows Then
                Throw New ArgumentException($"标签个数必须等于样本数 {rows}", NameOf(labels))
            End If

            Dim scale As Double = ReductionScale(reduction, rows)
            Dim source As Double() = logits.Data.Data
            Dim probability(rows * classes - 1) As Double
            Dim loss As Double = 0.0

            For r As Integer = 0 To rows - 1
                Dim offset As Integer = r * classes
                Dim label As Integer = labels(r)

                If label < 0 OrElse label >= classes Then
                    Throw New ArgumentOutOfRangeException(NameOf(labels),
                        $"第 {r} 个标签 {label} 越界（类别数 {classes}）")
                End If

                Dim maxValue As Double = source(offset)

                For c As Integer = 1 To classes - 1
                    If source(offset + c) > maxValue Then
                        maxValue = source(offset + c)
                    End If
                Next

                Dim total As Double = 0.0

                For c As Integer = 0 To classes - 1
                    Dim e As Double = std.Exp(source(offset + c) - maxValue)
                    probability(offset + c) = e
                    total += e
                Next

                For c As Integer = 0 To classes - 1
                    probability(offset + c) /= total
                Next

                loss += -(source(offset + label) - maxValue - std.Log(total))
            Next

            loss *= scale

            Dim output As Tensor = Tensor.Scalar(loss)

            Return Make(output, {logits}, "CrossEntropy",
                        Sub(g)
                            Dim upstream As Double = g.Data(0) * scale
                            Dim grad(rows * classes - 1) As Double

                            For r As Integer = 0 To rows - 1
                                Dim offset As Integer = r * classes

                                For c As Integer = 0 To classes - 1
                                    grad(offset + c) = (probability(offset + c) - If(c = labels(r), 1.0, 0.0)) * upstream
                                Next
                            Next

                            Call AddGrad(logits, Tensor.Wrap(grad, logits.Shape))
                        End Sub)
        End Function

        ''' <summary>均方误差。</summary>
        ''' <param name="prediction">预测值</param>
        ''' <param name="target">目标值（形状必须相同）</param>
        ''' <param name="reduction"><c>mean</c> 或 <c>sum</c></param>
        Public Function MseLoss(prediction As Variable, target As Variable,
                                Optional reduction As String = "mean") As Variable
            If Not prediction.Shape.SequenceEqual(target.Shape) Then
                Throw New ArgumentException(
                    $"均方误差要求形状一致：[{String.Join(", ", prediction.Shape)}] 与 [{String.Join(", ", target.Shape)}]")
            End If

            Dim scale As Double = ReductionScale(reduction, prediction.Length)
            Dim expected As Double() = prediction.Data.Data
            Dim actual As Double() = target.Data.Data
            Dim difference(expected.Length - 1) As Double
            Dim loss As Double = 0.0

            For i As Integer = 0 To expected.Length - 1
                Dim delta As Double = expected(i) - actual(i)
                difference(i) = delta
                loss += delta * delta
            Next

            loss *= scale

            Dim output As Tensor = Tensor.Scalar(loss)

            Return Make(output, {prediction, target}, "MseLoss",
                        Sub(g)
                            Dim upstream As Double = g.Data(0) * scale * 2.0
                            Dim grad(expected.Length - 1) As Double
                            Dim targetGrad(expected.Length - 1) As Double

                            For i As Integer = 0 To expected.Length - 1
                                grad(i) = difference(i) * upstream
                                targetGrad(i) = -grad(i)
                            Next

                            Call AddGrad(prediction, Tensor.Wrap(grad, prediction.Shape))
                            Call AddGrad(target, Tensor.Wrap(targetGrad, target.Shape))
                        End Sub)
        End Function

        Private Function ReductionScale(reduction As String, count As Integer) As Double
            Select Case If(reduction, "mean").ToLowerInvariant()
                Case "mean"
                    Return 1.0 / count
                Case "sum"
                    Return 1.0
                Case Else
                    Throw New NotSupportedException($"不支持的 reduction 方式：'{reduction}'（仅支持 mean / sum）")
            End Select
        End Function

#End Region

    End Module

End Namespace
