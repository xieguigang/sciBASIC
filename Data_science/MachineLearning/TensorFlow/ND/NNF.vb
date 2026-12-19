' ---------------------------------------------------------------------------
'  ND/NNF.vb
'
'  高维运行时激活/归一化算子（FP32 <see cref="TensorF"/> 版本）。
'  与 ND.NN 一一对应；softmax / layer_norm 内部用 Double 统计量计算后写回 Single，
'  避免长序列上的累积误差。
' ---------------------------------------------------------------------------

Imports std = System.Math

Namespace ND

    ''' <summary>高维深度学习算子（Single / FP32）。</summary>
    Public Module NNF

        Private ReadOnly Sqrt2DivPi As Double = std.Sqrt(2.0 / std.PI)

#Region "激活函数"

        Public Function relu(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Relu(t)
        End Function

        Public Function tanh(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Tanh(t)
        End Function

        Public Function sigmoid(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Sigmoid(t)
        End Function

        Public Function leaky_relu(t As TensorF, Optional alpha As Single = 0.01F) As TensorF
            Return OpsF.map_unary(t, Function(v) If(v >= 0.0F, v, alpha * v))
        End Function

        ''' <summary>SiLU / Swish：x * sigmoid(x)。</summary>
        Public Function silu(t As TensorF) As TensorF
            Return OpsF.multiply(t, sigmoid(t))
        End Function

        Public Function swish(t As TensorF) As TensorF
            Return silu(t)
        End Function

        ''' <summary>GELU（tanh 近似）。</summary>
        Public Function gelu(t As TensorF) As TensorF
            Return OpsF.map_unary(t, Function(v)
                                           Dim x As Double = CDbl(v)
                                           Dim u As Double = Sqrt2DivPi * (x + 0.044715 * x * x * x)
                                           Return CSng(0.5 * x * (1.0 + std.Tanh(u)))
                                       End Function)
        End Function

#End Region

#Region "Softmax / LogSoftmax"

        ''' <summary>沿任意轴的数值稳定 softmax。</summary>
        Public Function softmax(t As TensorF, Optional axis As Integer = -1) As TensorF
            Return SoftmaxCore(t, axis, logMode:=False)
        End Function

        ''' <summary>沿任意轴的数值稳定 log-softmax。</summary>
        Public Function log_softmax(t As TensorF, Optional axis As Integer = -1) As TensorF
            Return SoftmaxCore(t, axis, logMode:=True)
        End Function

        Private Function SoftmaxCore(t As TensorF, axis As Integer, logMode As Boolean) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim shape As Integer() = t.Shape
            Dim axisLen As Integer = shape(a)
            Dim outerCount As Integer = NDShape.ProductFrom(shape, 0, a)
            Dim innerCount As Integer = NDShape.ProductFrom(shape, a + 1, rank)
            Dim src As Single() = t.Data
            Dim dst(src.Length - 1) As Single

            For outer As Integer = 0 To outerCount - 1
                For inner As Integer = 0 To innerCount - 1
                    Dim maxValue As Double = Double.NegativeInfinity

                    For k As Integer = 0 To axisLen - 1
                        Dim v As Double = CDbl(src((outer * axisLen + k) * innerCount + inner))
                        If v > maxValue Then maxValue = v
                    Next

                    Dim sumExp As Double = 0.0

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        Dim e As Double = std.Exp(CDbl(src(pos)) - maxValue)
                        sumExp += e

                        If Not logMode Then dst(pos) = CSng(e)
                    Next

                    If logMode Then
                        Dim logSum As Double = maxValue + std.Log(sumExp)

                        For k As Integer = 0 To axisLen - 1
                            Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                            dst(pos) = CSng(CDbl(src(pos)) - logSum)
                        Next
                    Else
                        If sumExp = 0.0 Then sumExp = 1.0

                        For k As Integer = 0 To axisLen - 1
                            Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                            dst(pos) = CSng(CDbl(dst(pos)) / sumExp)
                        Next
                    End If
                Next
            Next

            Return TensorF.Wrap(dst, CType(shape.Clone(), Integer()))
        End Function

#End Region

#Region "归一化"

        ''' <summary>
        ''' Haiku 风格单轴 LayerNorm（FP32 输出，统计量用 Double）。
        ''' </summary>
        Public Function layer_norm(x As TensorF, scale As TensorF, offset As TensorF,
                                   Optional axis As Integer = -1,
                                   Optional eps As Double = 1.0E-5,
                                   Optional fastVariance As Boolean = False) As TensorF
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
                Throw New ArgumentException(
                    $"layer_norm 的 offset 长度 {offset.Length} 必须等于轴 {a} 的大小 {axisLen}", NameOf(offset))
            End If

            Dim outerCount As Integer = NDShape.ProductFrom(shape, 0, a)
            Dim innerCount As Integer = NDShape.ProductFrom(shape, a + 1, rank)
            Dim src As Single() = x.Data
            Dim dst(src.Length - 1) As Single
            Dim scaleData As Single() = If(scale Is Nothing, Nothing, scale.Data)
            Dim offsetData As Single() = If(offset Is Nothing, Nothing, offset.Data)
            Dim invN As Double = If(axisLen = 0, 0.0, 1.0 / axisLen)

            For outer As Integer = 0 To outerCount - 1
                For inner As Integer = 0 To innerCount - 1
                    Dim mean As Double = 0.0

                    For k As Integer = 0 To axisLen - 1
                        mean += CDbl(src((outer * axisLen + k) * innerCount + inner))
                    Next

                    mean *= invN

                    Dim variance As Double = 0.0

                    If fastVariance Then
                        Dim meanSquare As Double = 0.0

                        For k As Integer = 0 To axisLen - 1
                            Dim v As Double = CDbl(src((outer * axisLen + k) * innerCount + inner))
                            meanSquare += v * v
                        Next

                        variance = meanSquare * invN - mean * mean
                        If variance < 0.0 Then variance = 0.0
                    Else
                        For k As Integer = 0 To axisLen - 1
                            Dim v As Double = CDbl(src((outer * axisLen + k) * innerCount + inner)) - mean
                            variance += v * v
                        Next

                        variance *= invN
                    End If

                    Dim invStd As Double = 1.0 / std.Sqrt(variance + eps)

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        Dim y As Double = (CDbl(src(pos)) - mean) * invStd

                        If scaleData IsNot Nothing Then y *= CDbl(scaleData(k))
                        If offsetData IsNot Nothing Then y += CDbl(offsetData(k))

                        dst(pos) = CSng(y)
                    Next
                Next
            Next

            Return TensorF.Wrap(dst, CType(shape.Clone(), Integer()))
        End Function

        ''' <summary>无仿射参数的 LayerNorm。</summary>
        Public Function layer_norm(x As TensorF, Optional axis As Integer = -1,
                                   Optional eps As Double = 1.0E-5,
                                   Optional fastVariance As Boolean = False) As TensorF
            Return layer_norm(x, Nothing, Nothing, axis, eps, fastVariance)
        End Function

        ''' <summary>RMSNorm。</summary>
        Public Function rms_norm(x As TensorF, scale As TensorF,
                                 Optional axis As Integer = -1,
                                 Optional eps As Double = 1.0E-5) As TensorF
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
            Dim src As Single() = x.Data
            Dim dst(src.Length - 1) As Single
            Dim scaleData As Single() = If(scale Is Nothing, Nothing, scale.Data)
            Dim invN As Double = If(axisLen = 0, 0.0, 1.0 / axisLen)

            For outer As Integer = 0 To outerCount - 1
                For inner As Integer = 0 To innerCount - 1
                    Dim meanSquare As Double = 0.0

                    For k As Integer = 0 To axisLen - 1
                        Dim v As Double = CDbl(src((outer * axisLen + k) * innerCount + inner))
                        meanSquare += v * v
                    Next

                    Dim invRms As Double = 1.0 / std.Sqrt(meanSquare * invN + eps)

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        Dim y As Double = CDbl(src(pos)) * invRms
                        If scaleData IsNot Nothing Then y *= CDbl(scaleData(k))
                        dst(pos) = CSng(y)
                    Next
                Next
            Next

            Return TensorF.Wrap(dst, CType(shape.Clone(), Integer()))
        End Function

#End Region

#Region "编码与门控"

        ''' <summary>类别编码（对应 <c>jax.nn.one_hot</c>）。</summary>
        Public Function one_hot(indices As TensorF, depth As Integer, Optional axis As Integer = -1) As TensorF
            If indices Is Nothing Then Throw New ArgumentNullException(NameOf(indices))
            If depth < 0 Then Throw New ArgumentOutOfRangeException(NameOf(depth))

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

            Dim dst(NDShape.Size(outShape) - 1) As Single
            Dim outStrides As Integer() = NDShape.Strides(outShape)
            Dim src As Single() = indices.Data
            Dim coords(srcRank - 1) As Integer

            For i As Integer = 0 To src.Length - 1
                Dim label As Integer = CInt(std.Round(CDbl(src(i))))

                If label >= 0 AndAlso label < depth Then
                    Dim outOffset As Integer = 0

                    For d As Integer = 0 To srcRank - 1
                        Dim od As Integer = If(d < a, d, d + 1)
                        outOffset += coords(d) * outStrides(od)
                    Next

                    outOffset += label * outStrides(a)
                    dst(outOffset) = 1.0F
                End If

                If i <> src.Length - 1 Then
                    For d As Integer = srcRank - 1 To 0 Step -1
                        coords(d) += 1

                        If coords(d) < indices.Shape(d) Then Exit For

                        coords(d) = 0
                    Next
                End If
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>GLU：沿轴均分为两半，输出 sigmoid(a) * b。</summary>
        Public Function glu(t As TensorF, Optional axis As Integer = -1) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim parts As TensorF() = OpsF.split(t, 2, axis)
            Return OpsF.multiply(sigmoid(parts(0)), parts(1))
        End Function

        ''' <summary>SwiGLU：沿轴均分为两半，输出 swish(a) * b。</summary>
        Public Function swiglu(t As TensorF, Optional axis As Integer = -1) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim parts As TensorF() = OpsF.split(t, 2, axis)
            Return OpsF.multiply(silu(parts(0)), parts(1))
        End Function

        ''' <summary>掩码均值：sum(mask*value) / max(sum(mask), eps)。</summary>
        Public Function masked_mean(mask As TensorF, value As TensorF, Optional axes As Integer() = Nothing,
                                    Optional keepdims As Boolean = False, Optional eps As Double = 1.0E-10) As TensorF
            If mask Is Nothing Then Throw New ArgumentNullException(NameOf(mask))
            If value Is Nothing Then Throw New ArgumentNullException(NameOf(value))

            Dim broadcastMask As TensorF = mask
            If Not NDShape.ShapeEquals(mask.Shape, value.Shape) Then
                broadcastMask = OpsF.broadcast_to(mask, CType(value.Shape.Clone(), Integer()))
            End If

            Dim numerator As TensorF = OpsF.sum(OpsF.multiply(broadcastMask, value), axes, keepdims)
            Dim denominator As TensorF = OpsF.sum(broadcastMask, axes, keepdims)
            Dim safeDenominator As TensorF = OpsF.maximum(denominator, OpsF.full_like(denominator, CSng(eps)))

            Return OpsF.divide(numerator, safeDenominator)
        End Function

#End Region

    End Module

End Namespace
