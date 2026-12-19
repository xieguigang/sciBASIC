' ---------------------------------------------------------------------------
'  ND/NN.vb
'
'  高维运行时激活/归一化算子（FP64 <see cref="Tensor"/> 版本）：
'    * 激活：relu / tanh / sigmoid / leaky_relu / silu(swish) / gelu
'    * 任意轴 softmax / log_softmax
'    * Haiku 风格单轴 LayerNorm（支持 fastVariance 与任意归一化轴）
'    * one_hot（axis 可指定）、GLU / SwiGLU、masked_mean
' ---------------------------------------------------------------------------

Imports std = System.Math

Namespace ND

    ''' <summary>高维深度学习算子（Double / FP64）。</summary>
    Public Module NN

        Private ReadOnly Sqrt2DivPi As Double = std.Sqrt(2.0 / std.PI)

#Region "激活函数"

        Public Function relu(t As Tensor) As Tensor
            Return Tensor.computeKernel.Relu(t)
        End Function

        Public Function tanh(t As Tensor) As Tensor
            Return Tensor.computeKernel.Tanh(t)
        End Function

        Public Function sigmoid(t As Tensor) As Tensor
            Return Tensor.computeKernel.Sigmoid(t)
        End Function

        ''' <summary>LeakyReLU：x &gt;= 0 取 x，否则取 alpha*x。</summary>
        Public Function leaky_relu(t As Tensor, Optional alpha As Double = 0.01) As Tensor
            Return Ops.map_unary(t, Function(v) If(v >= 0.0, v, alpha * v))
        End Function

        ''' <summary>SiLU / Swish：x * sigmoid(x)。</summary>
        Public Function silu(t As Tensor) As Tensor
            Return Ops.multiply(t, sigmoid(t))
        End Function

        ''' <summary>Swish 是 SiLU 的别名。</summary>
        Public Function swish(t As Tensor) As Tensor
            Return silu(t)
        End Function

        ''' <summary>GELU（tanh 近似，与 PyTorch/HuggingFace 常见公式一致）。</summary>
        Public Function gelu(t As Tensor) As Tensor
            Return Ops.map_unary(t, Function(v)
                                          Dim u As Double = Sqrt2DivPi * (v + 0.044715 * v * v * v)
                                          Return 0.5 * v * (1.0 + std.Tanh(u))
                                      End Function)
        End Function

#End Region

#Region "Softmax / LogSoftmax"

        ''' <summary>沿任意轴的数值稳定 softmax。</summary>
        Public Function softmax(t As Tensor, Optional axis As Integer = -1) As Tensor
            Return SoftmaxCore(t, axis, logMode:=False)
        End Function

        ''' <summary>沿任意轴的数值稳定 log-softmax。</summary>
        Public Function log_softmax(t As Tensor, Optional axis As Integer = -1) As Tensor
            Return SoftmaxCore(t, axis, logMode:=True)
        End Function

        Private Function SoftmaxCore(t As Tensor, axis As Integer, logMode As Boolean) As Tensor
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim shape As Integer() = t.Shape
            Dim axisLen As Integer = shape(a)
            Dim outerCount As Integer = NDShape.ProductFrom(shape, 0, a)
            Dim innerCount As Integer = NDShape.ProductFrom(shape, a + 1, rank)
            Dim src As Double() = t.Data
            Dim dst(src.Length - 1) As Double

            For outer As Integer = 0 To outerCount - 1
                For inner As Integer = 0 To innerCount - 1
                    Dim maxValue As Double = Double.NegativeInfinity

                    For k As Integer = 0 To axisLen - 1
                        Dim v As Double = src((outer * axisLen + k) * innerCount + inner)
                        If v > maxValue Then maxValue = v
                    Next

                    Dim sumExp As Double = 0.0

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        Dim e As Double = std.Exp(src(pos) - maxValue)
                        sumExp += e

                        If Not logMode Then dst(pos) = e
                    Next

                    If logMode Then
                        Dim logSum As Double = maxValue + std.Log(sumExp)

                        For k As Integer = 0 To axisLen - 1
                            Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                            dst(pos) = src(pos) - logSum
                        Next
                    Else
                        If sumExp = 0.0 Then sumExp = 1.0

                        For k As Integer = 0 To axisLen - 1
                            Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                            dst(pos) /= sumExp
                        Next
                    End If
                Next
            Next

            Return Tensor.Wrap(dst, CType(shape.Clone(), Integer()))
        End Function

#End Region

#Region "归一化"

        ''' <summary>
        ''' Haiku 风格单轴 LayerNorm：
        ''' 沿 <paramref name="axis"/> 归一化，scale/offset 为长度等于该轴大小的向量
        ''' （与 jnp 的广播语义一致）；<paramref name="fastVariance"/> 为 True 时使用
        ''' 快速方差公式 E[x²] − E[x]²（对应 Haiku 的 use_fast_variance）。
        ''' </summary>
        Public Function layer_norm(x As Tensor, scale As Tensor, offset As Tensor,
                                   Optional axis As Integer = -1,
                                   Optional eps As Double = 1.0E-5,
                                   Optional fastVariance As Boolean = False) As Tensor
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))

            Dim rank As Integer = x.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim shape As Integer() = x.Shape
            Dim axisLen As Integer = shape(a)

            If scale IsNot Nothing AndAlso scale.Length <> axisLen Then
                Throw New ArgumentException(
                    $"layer_norm 的 scale 长度 {scale.Length} 必须等于轴 {a} 的大小 {axisLen}", NameOf(scale))
            End If

            If offset IsNot Nothing AndAlso offset.Length <> axisLen Then
                Throw new ArgumentException(
                    $"layer_norm 的 offset 长度 {offset.Length} 必须等于轴 {a} 的大小 {axisLen}", NameOf(offset))
            End If

            Dim outerCount As Integer = NDShape.ProductFrom(shape, 0, a)
            Dim innerCount As Integer = NDShape.ProductFrom(shape, a + 1, rank)
            Dim src As Double() = x.Data
            Dim dst(src.Length - 1) As Double
            Dim scaleData As Double() = If(scale Is Nothing, Nothing, scale.Data)
            Dim offsetData As Double() = If(offset Is Nothing, Nothing, offset.Data)
            Dim invN As Double = If(axisLen = 0, 0.0, 1.0 / axisLen)

            For outer As Integer = 0 To outerCount - 1
                For inner As Integer = 0 To innerCount - 1
                    Dim mean As Double = 0.0

                    For k As Integer = 0 To axisLen - 1
                        mean += src((outer * axisLen + k) * innerCount + inner)
                    Next

                    mean *= invN

                    Dim variance As Double = 0.0

                    If fastVariance Then
                        Dim meanSquare As Double = 0.0

                        For k As Integer = 0 To axisLen - 1
                            Dim v As Double = src((outer * axisLen + k) * innerCount + inner)
                            meanSquare += v * v
                        Next

                        variance = meanSquare * invN - mean * mean
                        If variance < 0.0 Then variance = 0.0
                    Else
                        For k As Integer = 0 To axisLen - 1
                            Dim v As Double = src((outer * axisLen + k) * innerCount + inner) - mean
                            variance += v * v
                        Next

                        variance *= invN
                    End If

                    Dim invStd As Double = 1.0 / std.Sqrt(variance + eps)

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        Dim y As Double = (src(pos) - mean) * invStd

                        If scaleData IsNot Nothing Then y *= scaleData(k)
                        If offsetData IsNot Nothing Then y += offsetData(k)

                        dst(pos) = y
                    Next
                Next
            Next

            Return Tensor.Wrap(dst, CType(shape.Clone(), Integer()))
        End Function

        ''' <summary>无仿射参数的 LayerNorm（等价于 scale=1, offset=0）。</summary>
        Public Function layer_norm(x As Tensor, Optional axis As Integer = -1,
                                   Optional eps As Double = 1.0E-5,
                                   Optional fastVariance As Boolean = False) As Tensor
            Return layer_norm(x, Nothing, Nothing, axis, eps, fastVariance)
        End Function

        ''' <summary>RMSNorm：x / sqrt(mean(x²) + eps) * scale。</summary>
        Public Function rms_norm(x As Tensor, scale As Tensor,
                                 Optional axis As Integer = -1,
                                 Optional eps As Double = 1.0E-5) As Tensor
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))

            Dim rank As Integer = x.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim shape As Integer() = x.Shape
            Dim axisLen As Integer = shape(a)

            If scale IsNot Nothing AndAlso scale.Length <> axisLen Then
                Throw New ArgumentException(
                    $"rms_norm 的 scale 长度 {scale.Length} 必须等于轴 {a} 的大小 {axisLen}", NameOf(scale))
            End If

            Dim outerCount As Integer = NDShape.ProductFrom(shape, 0, a)
            Dim innerCount As Integer = NDShape.ProductFrom(shape, a + 1, rank)
            Dim src As Double() = x.Data
            Dim dst(src.Length - 1) As Double
            Dim scaleData As Double() = If(scale Is Nothing, Nothing, scale.Data)
            Dim invN As Double = If(axisLen = 0, 0.0, 1.0 / axisLen)

            For outer As Integer = 0 To outerCount - 1
                For inner As Integer = 0 To innerCount - 1
                    Dim meanSquare As Double = 0.0

                    For k As Integer = 0 To axisLen - 1
                        Dim v As Double = src((outer * axisLen + k) * innerCount + inner)
                        meanSquare += v * v
                    Next

                    Dim invRms As Double = 1.0 / std.Sqrt(meanSquare * invN + eps)

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        Dim y As Double = src(pos) * invRms
                        If scaleData IsNot Nothing Then y *= scaleData(k)
                        dst(pos) = y
                    Next
                Next
            Next

            Return Tensor.Wrap(dst, CType(shape.Clone(), Integer()))
        End Function

#End Region

#Region "编码与门控"

        ''' <summary>
        ''' 类别编码（对应 <c>jax.nn.one_hot</c>）：
        ''' 输出在 <paramref name="axis"/> 位置插入长度为 depth 的维度；
        ''' 越界下标产生全零向量（与原实现一致，不抛异常）。
        ''' </summary>
        Public Function one_hot(indices As Tensor, depth As Integer, Optional axis As Integer = -1) As Tensor
            If indices Is Nothing Then Throw New ArgumentNullException(NameOf(indices))
            If depth < 0 Then Throw New ArgumentOutOfRangeException(NameOf(depth))

            Return OneHotCore(indices, depth, axis)
        End Function

        Private Function OneHotCore(indices As Tensor, depth As Integer, axis As Integer) As Tensor
            Dim srcRank As Integer = indices.Rank
            Dim outRank As Integer = srcRank + 1
            Dim a As Integer = NDShape.NormalizeInsertAxis(axis, srcRank)
            Dim outShape(outRank - 1) As Integer
            Dim cursor As Integer = 0

            For d As Integer = 0 To outRank - 1
                If d = a Then
                    outShape(d) = depth
                Else
                    outShape(d) = indices.Shape(cursor)
                    cursor += 1
                End If
            Next

            Dim dst(NDShape.Size(outShape) - 1) As Double
            Dim outStrides As Integer() = NDShape.Strides(outShape)
            Dim src As Double() = indices.Data
            Dim coords(srcRank - 1) As Integer

            For i As Integer = 0 To src.Length - 1
                Dim label As Integer = CInt(std.Round(src(i)))

                If label >= 0 AndAlso label < depth Then
                    Dim outOffset As Integer = 0

                    For d As Integer = 0 To srcRank - 1
                        Dim od As Integer = If(d < a, d, d + 1)
                        outOffset += coords(d) * outStrides(od)
                    Next

                    outOffset += label * outStrides(a)
                    dst(outOffset) = 1.0
                End If

                If i <> src.Length - 1 Then
                    For d As Integer = srcRank - 1 To 0 Step -1
                        coords(d) += 1

                        If coords(d) < indices.Shape(d) Then Exit For

                        coords(d) = 0
                    Next
                End If
            Next

            Return Tensor.Wrap(dst, outShape)
        End Function

        ''' <summary>GLU：沿轴均分为两半，输出 sigmoid(a) * b。</summary>
        Public Function glu(t As Tensor, Optional axis As Integer = -1) As Tensor
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim parts As Tensor() = Ops.split(t, 2, axis)
            Return Ops.multiply(sigmoid(parts(0)), parts(1))
        End Function

        ''' <summary>SwiGLU：沿轴均分为两半，输出 swish(a) * b（AlphaFold3 TransitionBlock）。</summary>
        Public Function swiglu(t As Tensor, Optional axis As Integer = -1) As Tensor
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim parts As Tensor() = Ops.split(t, 2, axis)
            Return Ops.multiply(silu(parts(0)), parts(1))
        End Function

        ''' <summary>
        ''' 掩码均值（<c>utils.mask_mean</c> 等价）：sum(mask*value) / max(sum(mask), eps)。
        ''' mask 可沿任意维广播到 value 的形状。
        ''' </summary>
        Public Function masked_mean(mask As Tensor, value As Tensor, Optional axes As Integer() = Nothing,
                                    Optional keepdims As Boolean = False, Optional eps As Double = 1.0E-10) As Tensor
            If mask Is Nothing Then Throw New ArgumentNullException(NameOf(mask))
            If value Is Nothing Then Throw New ArgumentNullException(NameOf(value))

            Dim broadcastMask As Tensor = mask
            If Not NDShape.ShapeEquals(mask.Shape, value.Shape) Then
                broadcastMask = Ops.broadcast_to(mask, CType(value.Shape.Clone(), Integer()))
            End If

            Dim numerator As Tensor = Ops.sum(Ops.multiply(broadcastMask, value), axes, keepdims)
            Dim denominator As Tensor = Ops.sum(broadcastMask, axes, keepdims)
            Dim safeDenominator As Tensor = Ops.maximum(denominator, Ops.full_like(denominator, eps))

            Return Ops.divide(numerator, safeDenominator)
        End Function

#End Region

    End Module

End Namespace
