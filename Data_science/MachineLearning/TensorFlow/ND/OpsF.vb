' ---------------------------------------------------------------------------
'  ND/OpsF.vb
'
'  高维（N-D）张量运行时算子（FP32 <see cref="TensorF"/> 版本）。
'  与 ND.Ops 保持一一对应的 API，用于 AlphaFold3 的 FP32 推理主路径。
'  已有单精度计算后端的算子（exp/log/sqrt/激活等）优先走后端内核；
'  其余缺项（任意轴转置、广播、索引、规约、einsum 等）在本模块用主机循环实现。
' ---------------------------------------------------------------------------

Imports std = System.Math

Namespace ND

    ''' <summary>高维张量算子（Single / FP32）。</summary>
    Public Module OpsF

#Region "工厂与创建"

        ''' <summary>创建与输入同形状的全零张量。</summary>
        Public Function zeros_like(t As TensorF) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            Return TensorF.Zeros(CType(t.Shape.Clone(), Integer()))
        End Function

        ''' <summary>创建与输入同形状的全一张量。</summary>
        Public Function ones_like(t As TensorF) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            Return TensorF.Ones(CType(t.Shape.Clone(), Integer()))
        End Function

        ''' <summary>创建填充指定值的张量。</summary>
        Public Function full(shape As Integer(), value As Single) As TensorF
            Return TensorF.Filled(shape, value)
        End Function

        ''' <summary>创建与输入同形状、填充指定值的张量。</summary>
        Public Function full_like(t As TensorF, value As Single) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            Return TensorF.Filled(CType(t.Shape.Clone(), Integer()), value)
        End Function

        ''' <summary>等差序列（一维）。</summary>
        Public Function arange(start As Single, [stop] As Single, Optional stepSize As Single = 1.0F) As TensorF
            If stepSize = 0.0F Then Throw New ArgumentException("arange 的 step 不能为 0", NameOf(stepSize))

            Dim startD As Double = start, stopD As Double = [stop], stepD As Double = stepSize
            Dim count As Integer

            If stepD > 0 Then
                count = If(stopD <= startD, 0, CInt(std.Ceiling((stopD - startD) / stepD)))
            Else
                count = If(stopD >= startD, 0, CInt(std.Ceiling((startD - stopD) / (-stepD))))
            End If

            Dim result As New TensorF(New Integer() {count})
            Dim dst As Single() = result.Data

            For i As Integer = 0 To count - 1
                dst(i) = CSng(startD + i * stepD)
            Next

            Return result
        End Function

        ''' <summary>等间距序列（一维，含两端点）。</summary>
        Public Function linspace(start As Single, [stop] As Single, num As Integer) As TensorF
            If num < 0 Then Throw New ArgumentOutOfRangeException(NameOf(num))
            If num = 0 Then Return New TensorF(New Integer() {0})

            Dim result As New TensorF(New Integer() {num})
            Dim dst As Single() = result.Data

            If num = 1 Then
                dst(0) = start
                Return result
            End If

            Dim startD As Double = start, stopD As Double = [stop]
            Dim stepValue As Double = (stopD - startD) / (num - 1)

            For i As Integer = 0 To num - 1
                dst(i) = CSng(startD + i * stepValue)
            Next

            Return result
        End Function

#End Region

#Region "逐元素一元/二元运算"

        ''' <summary>对每个元素应用同一个标量函数（保留形状）。</summary>
        Public Function map_unary(t As TensorF, op As Func(Of Single, Single)) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If op Is Nothing Then Throw New ArgumentNullException(NameOf(op))

            Dim src As Single() = t.Data
            Dim dst(src.Length - 1) As Single

            For i As Integer = 0 To src.Length - 1
                dst(i) = op(src(i))
            Next

            Return TensorF.Wrap(dst, CType(t.Shape.Clone(), Integer()))
        End Function

        Public Function negate(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Negate(t)
        End Function

        Public Function abs(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Abs(t)
        End Function

        Public Function square(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Square(t)
        End Function

        Public Function sqrt(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Sqrt(t)
        End Function

        Public Function exp(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Exp(t)
        End Function

        Public Function log(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Log(t)
        End Function

        Public Function tanh(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Tanh(t)
        End Function

        Public Function sigmoid(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Sigmoid(t)
        End Function

        Public Function reciprocal(t As TensorF) As TensorF
            Return TensorF.computeKernelF.Reciprocal(t)
        End Function

        ''' <summary>逐元素正弦（后端无单精度内核，主机实现）。</summary>
        Public Function sin(t As TensorF) As TensorF
            Return map_unary(t, Function(v) CSng(std.Sin(CDbl(v))))
        End Function

        ''' <summary>逐元素余弦。</summary>
        Public Function cos(t As TensorF) As TensorF
            Return map_unary(t, Function(v) CSng(std.Cos(CDbl(v))))
        End Function

        ''' <summary>逐元素幂运算。</summary>
        Public Function power(t As TensorF, exponent As Double) As TensorF
            Return map_unary(t, Function(v) CSng(std.Pow(CDbl(v), exponent)))
        End Function

        ''' <summary>逐元素反双曲正弦（AtomCrossAttention 电荷特征）。</summary>
        Public Function arcsinh(t As TensorF) As TensorF
            Return map_unary(t, Function(v) CSng(std.Asinh(CDbl(v))))
        End Function

        ''' <summary>逐元素反正切（MSA deletion 特征）。</summary>
        Public Function arctan(t As TensorF) As TensorF
            Return map_unary(t, Function(v) CSng(std.Atan(CDbl(v))))
        End Function

        Public Function add_scalar(t As TensorF, value As Single) As TensorF
            Return TensorF.computeKernelF.AddScalar(t, value)
        End Function

        Public Function multiply_scalar(t As TensorF, value As Single) As TensorF
            Return TensorF.computeKernelF.MultiplyScalar(t, value)
        End Function

        Public Function divide_scalar(t As TensorF, value As Single) As TensorF
            Return TensorF.computeKernelF.DivideScalar(t, value)
        End Function

        Public Function clip(t As TensorF, low As Single, high As Single) As TensorF
            Return TensorF.computeKernelF.Clip(t, low, high)
        End Function

        Public Function add(a As TensorF, b As TensorF) As TensorF
            Return MapBinaryBroadcast(a, b, Function(x, y) x + y)
        End Function

        Public Function subtract(a As TensorF, b As TensorF) As TensorF
            Return MapBinaryBroadcast(a, b, Function(x, y) x - y)
        End Function

        Public Function multiply(a As TensorF, b As TensorF) As TensorF
            Return MapBinaryBroadcast(a, b, Function(x, y) x * y)
        End Function

        Public Function divide(a As TensorF, b As TensorF) As TensorF
            Return MapBinaryBroadcast(a, b, Function(x, y) x / y)
        End Function

        Public Function maximum(a As TensorF, b As TensorF) As TensorF
            Return MapBinaryBroadcast(a, b, Function(x, y) std.Max(x, y))
        End Function

        Public Function minimum(a As TensorF, b As TensorF) As TensorF
            Return MapBinaryBroadcast(a, b, Function(x, y) std.Min(x, y))
        End Function

        Private Function MapBinaryBroadcast(a As TensorF, b As TensorF, op As Func(Of Single, Single, Single)) As TensorF
            If a Is Nothing Then Throw New ArgumentNullException(NameOf(a))
            If b Is Nothing Then Throw New ArgumentNullException(NameOf(b))
            If op Is Nothing Then Throw New ArgumentNullException(NameOf(op))

            Dim aShape As Integer() = a.Shape
            Dim bShape As Integer() = b.Shape

            If NDShape.ShapeEquals(aShape, bShape) Then
                Dim sameA As Single() = a.Data
                Dim sameB As Single() = b.Data
                Dim sameDst(sameA.Length - 1) As Single

                For i As Integer = 0 To sameA.Length - 1
                    sameDst(i) = op(sameA(i), sameB(i))
                Next

                Return TensorF.Wrap(sameDst, CType(aShape.Clone(), Integer()))
            End If

            Dim outShape As Integer() = NDShape.BroadcastShape(aShape, bShape)
            Dim total As Integer = NDShape.Size(outShape)
            Dim rank As Integer = outShape.Length
            Dim strideA As Integer() = NDShape.BroadcastStrides(aShape, outShape)
            Dim strideB As Integer() = NDShape.BroadcastStrides(bShape, outShape)
            Dim dst(total - 1) As Single
            Dim coords(rank - 1) As Integer
            Dim offA As Integer = 0
            Dim offB As Integer = 0
            Dim srcA As Single() = a.Data
            Dim srcB As Single() = b.Data

            For i As Integer = 0 To total - 1
                dst(i) = op(srcA(offA), srcB(offB))

                For d As Integer = rank - 1 To 0 Step -1
                    coords(d) += 1
                    offA += strideA(d)
                    offB += strideB(d)

                    If coords(d) < outShape(d) Then Exit For

                    coords(d) = 0
                    offA -= outShape(d) * strideA(d)
                    offB -= outShape(d) * strideB(d)
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>NumPy 式广播的条件选择。</summary>
        Public Function [where](condition As TensorF, x As TensorF, y As TensorF) As TensorF
            If condition Is Nothing Then Throw New ArgumentNullException(NameOf(condition))
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If y Is Nothing Then Throw New ArgumentNullException(NameOf(y))

            Dim outShape As Integer() = NDShape.BroadcastShapes(New Integer()() {condition.Shape, x.Shape, y.Shape})
            Dim total As Integer = NDShape.Size(outShape)
            Dim rank As Integer = outShape.Length
            Dim strideC As Integer() = NDShape.BroadcastStrides(condition.Shape, outShape)
            Dim strideX As Integer() = NDShape.BroadcastStrides(x.Shape, outShape)
            Dim strideY As Integer() = NDShape.BroadcastStrides(y.Shape, outShape)
            Dim dst(total - 1) As Single
            Dim coords(rank - 1) As Integer
            Dim offC As Integer = 0, offX As Integer = 0, offY As Integer = 0
            Dim condData As Single() = condition.Data
            Dim xData As Single() = x.Data
            Dim yData As Single() = y.Data

            For i As Integer = 0 To total - 1
                dst(i) = If(condData(offC) <> 0.0F, xData(offX), yData(offY))

                For d As Integer = rank - 1 To 0 Step -1
                    coords(d) += 1
                    offC += strideC(d)
                    offX += strideX(d)
                    offY += strideY(d)

                    If coords(d) < outShape(d) Then Exit For

                    coords(d) = 0
                    offC -= outShape(d) * strideC(d)
                    offX -= outShape(d) * strideX(d)
                    offY -= outShape(d) * strideY(d)
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>沿最后一维的三维向量交叉积。</summary>
        Public Function cross(a As TensorF, b As TensorF) As TensorF
            If a Is Nothing Then Throw New ArgumentNullException(NameOf(a))
            If b Is Nothing Then Throw New ArgumentNullException(NameOf(b))

            Dim aRank As Integer = a.Rank
            Dim bRank As Integer = b.Rank

            If aRank < 1 OrElse a.Shape(aRank - 1) <> 3 Then
                Throw New ArgumentException($"cross 要求 a 的最后一维大小为 3，实际形状 {NDShape.ShapeText(a.Shape)}", NameOf(a))
            End If

            If bRank < 1 OrElse b.Shape(bRank - 1) <> 3 Then
                Throw New ArgumentException($"cross 要求 b 的最后一维大小为 3，实际形状 {NDShape.ShapeText(b.Shape)}", NameOf(b))
            End If

            Dim batchA As Integer() = New Integer() {}
            Dim batchB As Integer() = New Integer() {}

            If aRank > 1 Then
                ReDim batchA(aRank - 2)
                For d As Integer = 0 To aRank - 2
                    batchA(d) = a.Shape(d)
                Next
            End If

            If bRank > 1 Then
                ReDim batchB(bRank - 2)
                For d As Integer = 0 To bRank - 2
                    batchB(d) = b.Shape(d)
                Next
            End If

            Dim batchShape As Integer() = NDShape.BroadcastShapes(New Integer()() {batchA, batchB})
            Dim fullStrideA As Integer() = NDShape.Strides(a.Shape)
            Dim fullStrideB As Integer() = NDShape.Strides(b.Shape)
            Dim batchStrideA As Integer() = New Integer() {}
            Dim batchStrideB As Integer() = New Integer() {}
            Dim batchTotal As Integer = NDShape.Size(batchShape)
            Dim batchRank As Integer = batchShape.Length
            Dim lastStrideA As Integer = fullStrideA(aRank - 1)
            Dim lastStrideB As Integer = fullStrideB(bRank - 1)
            Dim outShape(batchShape.Length) As Integer

            If batchRank > 0 Then
                ReDim batchStrideA(batchRank - 1)
                ReDim batchStrideB(batchRank - 1)

                Dim offsetA As Integer = batchRank - batchA.Length
                Dim offsetB As Integer = batchRank - batchB.Length

                For d As Integer = 0 To batchRank - 1
                    Dim sa As Integer = d - offsetA
                    Dim sb As Integer = d - offsetB

                    If sa >= 0 AndAlso batchA(sa) <> 1 Then
                        batchStrideA(d) = fullStrideA(sa)
                    Else
                        batchStrideA(d) = 0
                    End If

                    If sb >= 0 AndAlso batchB(sb) <> 1 Then
                        batchStrideB(d) = fullStrideB(sb)
                    Else
                        batchStrideB(d) = 0
                    End If
                Next
            End If

            For d As Integer = 0 To batchShape.Length - 1
                outShape(d) = batchShape(d)
            Next

            outShape(batchShape.Length) = 3

            Dim dst(batchTotal * 3 - 1) As Single
            Dim dataA As Single() = a.Data
            Dim dataB As Single() = b.Data

            If batchRank = 0 Then
                AppendCross(dst, 0, dataA, dataB, 0, 0, lastStrideA, lastStrideB)
                Return TensorF.Wrap(dst, outShape)
            End If

            Dim coords(batchRank - 1) As Integer
            Dim offA As Integer = 0
            Dim offB As Integer = 0

            For o As Integer = 0 To batchTotal - 1
                AppendCross(dst, o * 3, dataA, dataB,
                            offA, offB, lastStrideA, lastStrideB)

                For d As Integer = batchRank - 1 To 0 Step -1
                    coords(d) += 1
                    offA += batchStrideA(d)
                    offB += batchStrideB(d)

                    If coords(d) < batchShape(d) Then Exit For

                    coords(d) = 0
                    offA -= batchShape(d) * batchStrideA(d)
                    offB -= batchShape(d) * batchStrideB(d)
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        Private Sub AppendCross(dst As Single(), dstOffset As Integer,
                                a As Single(), b As Single(),
                                offA As Integer, offB As Integer,
                                strideA As Integer, strideB As Integer)
            Dim ax As Single = a(offA)
            Dim ay As Single = a(offA + strideA)
            Dim az As Single = a(offA + 2 * strideA)
            Dim bx As Single = b(offB)
            Dim by As Single = b(offB + strideB)
            Dim bz As Single = b(offB + 2 * strideB)

            dst(dstOffset) = ay * bz - az * by
            dst(dstOffset + 1) = az * bx - ax * bz
            dst(dstOffset + 2) = ax * by - ay * bx
        End Sub

        ''' <summary>向量/张量范数（对应 <c>jnp.linalg.norm</c>）。</summary>
        Public Function norm(t As TensorF, Optional axes As Integer() = Nothing,
                             Optional keepdims As Boolean = False) As TensorF
            Return sqrt(sum(square(t), axes, keepdims))
        End Function

        ''' <summary>沿单个轴求 L2 范数。</summary>
        Public Function norm(t As TensorF, axis As Integer, Optional keepdims As Boolean = False) As TensorF
            Return sqrt(sum(square(t), New Integer() {axis}, keepdims))
        End Function

#End Region

#Region "形状与布局"

        ''' <summary>把张量广播到目标形状（显式物化数据）。</summary>
        Public Function broadcast_to(t As TensorF, shape As Integer()) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If shape Is Nothing Then Throw New ArgumentNullException(NameOf(shape))

            Dim srcShape As Integer() = t.Shape

            If NDShape.ShapeEquals(srcShape, shape) Then
                Return TensorF.Wrap(CType(t.Data.Clone(), Single()), CType(shape.Clone(), Integer()))
            End If

            Dim total As Integer = NDShape.Size(shape)
            Dim rank As Integer = shape.Length
            Dim stride As Integer() = NDShape.BroadcastStrides(srcShape, shape)
            Dim dst(total - 1) As Single
            Dim src As Single() = t.Data
            Dim coords(rank - 1) As Integer
            Dim off As Integer = 0

            For i As Integer = 0 To total - 1
                dst(i) = src(off)

                For d As Integer = rank - 1 To 0 Step -1
                    coords(d) += 1
                    off += stride(d)

                    If coords(d) < shape(d) Then Exit For

                    coords(d) = 0
                    off -= shape(d) * stride(d)
                Next
            Next

            Return TensorF.Wrap(dst, CType(shape.Clone(), Integer()))
        End Function

        ''' <summary>NumPy <c>tile</c>。</summary>
        Public Function tile(t As TensorF, reps As Integer()) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If reps Is Nothing Then Throw New ArgumentNullException(NameOf(reps))

            For Each r As Integer In reps
                If r < 0 Then Throw New ArgumentException($"tile 的重复次数不能为负：{r}", NameOf(reps))
            Next

            Dim newRank As Integer = std.Max(t.Rank, reps.Length)
            Dim padT As Integer = newRank - t.Rank
            Dim padR As Integer = newRank - reps.Length
            Dim srcShape(newRank - 1) As Integer
            Dim outShape(newRank - 1) As Integer

            For d As Integer = 0 To newRank - 1
                Dim td As Integer = If(d < padT, 1, t.Shape(d - padT))
                Dim rd As Integer = If(d < padR, 1, reps(d - padR))
                srcShape(d) = td
                outShape(d) = td * rd
            Next

            Dim total As Integer = NDShape.Size(outShape)
            Dim srcStrides As Integer() = NDShape.Strides(srcShape)
            Dim src As Single() = t.Data
            Dim dst(total - 1) As Single
            Dim coords(newRank - 1) As Integer

            For i As Integer = 0 To total - 1
                Dim srcOffset As Integer = 0

                For d As Integer = 0 To newRank - 1
                    If srcStrides(d) <> 0 Then
                        srcOffset += (coords(d) Mod srcShape(d)) * srcStrides(d)
                    End If
                Next

                dst(i) = src(srcOffset)

                For d As Integer = newRank - 1 To 0 Step -1
                    coords(d) += 1

                    If coords(d) < outShape(d) Then Exit For

                    coords(d) = 0
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>任意置换轴转置；perm 为 Nothing 时反转全部轴。</summary>
        Public Function transpose(t As TensorF, Optional perm As Integer() = Nothing) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim p(rank - 1) As Integer

            If perm Is Nothing Then
                For d As Integer = 0 To rank - 1
                    p(d) = rank - 1 - d
                Next
            Else
                If perm.Length <> rank Then
                    Throw New ArgumentException($"转置置换长度 {perm.Length} 与维度数 {rank} 不一致", NameOf(perm))
                End If

                Dim seen(rank - 1) As Boolean

                For d As Integer = 0 To rank - 1
                    Dim a As Integer = NDShape.NormalizeAxis(perm(d), rank)

                    If seen(a) Then
                        Throw New ArgumentException($"转置置换中存在重复轴 {a}", NameOf(perm))
                    End If

                    seen(a) = True
                    p(d) = a
                Next
            End If

            Dim outShape(rank - 1) As Integer
            Dim isIdentity As Boolean = True

            For d As Integer = 0 To rank - 1
                outShape(d) = t.Shape(p(d))
                If p(d) <> d Then isIdentity = False
            Next

            If isIdentity Then
                Return TensorF.Wrap(CType(t.Data.Clone(), Single()), outShape)
            End If

            Dim total As Integer = NDShape.Size(outShape)
            Dim srcStrides As Integer() = NDShape.Strides(t.Shape)
            Dim stepStrides(rank - 1) As Integer

            For d As Integer = 0 To rank - 1
                stepStrides(d) = srcStrides(p(d))
            Next

            Dim src As Single() = t.Data
            Dim dst(total - 1) As Single
            Dim coords(rank - 1) As Integer
            Dim off As Integer = 0

            For i As Integer = 0 To total - 1
                dst(i) = src(off)

                For d As Integer = rank - 1 To 0 Step -1
                    coords(d) += 1
                    off += stepStrides(d)

                    If coords(d) < outShape(d) Then Exit For

                    coords(d) = 0
                    off -= outShape(d) * stepStrides(d)
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>交换两个轴。</summary>
        Public Function swapaxes(t As TensorF, axis1 As Integer, axis2 As Integer) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim a1 As Integer = NDShape.NormalizeAxis(axis1, rank)
            Dim a2 As Integer = NDShape.NormalizeAxis(axis2, rank)
            Dim perm(rank - 1) As Integer

            For d As Integer = 0 To rank - 1
                perm(d) = d
            Next

            Dim tmp As Integer = perm(a1)
            perm(a1) = perm(a2)
            perm(a2) = tmp

            Return transpose(t, perm)
        End Function

        ''' <summary>重塑形状（支持一个 -1）；零拷贝视图。</summary>
        Public Function reshape(t As TensorF, ParamArray newShape As Integer()) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If newShape Is Nothing OrElse newShape.Length = 0 Then
                Throw New ArgumentException("reshape 的新形状不能为空", NameOf(newShape))
            End If

            Dim shape As Integer() = CType(newShape.Clone(), Integer())
            Dim negIndex As Integer = -1

            For i As Integer = 0 To shape.Length - 1
                If shape(i) = -1 Then
                    If negIndex >= 0 Then Throw New ArgumentException("只能有一个维度为 -1", NameOf(newShape))
                    negIndex = i
                ElseIf shape(i) < 0 Then
                    Throw New ArgumentException($"新形状中存在非法维度 {shape(i)}", NameOf(newShape))
                End If
            Next

            If negIndex >= 0 Then
                Dim known As Long = 1

                For i As Integer = 0 To shape.Length - 1
                    If i <> negIndex Then known *= shape(i)
                Next

                If known = 0 OrElse t.Length Mod known <> 0 Then
                    Throw New ArgumentException(
                        $"无法推断 -1 维度：元素数 {t.Length} 与已知维度乘积 {known} 不整除", NameOf(newShape))
                End If

                shape(negIndex) = CInt(t.Length \ known)
            End If

            If NDShape.Size(shape) <> t.Length Then
                Throw New ArgumentException(
                    $"无法把形状 {NDShape.ShapeText(t.Shape)} 重塑为 {NDShape.ShapeText(shape)}（元素数 {t.Length}）",
                    NameOf(newShape))
            End If

            Return TensorF.Wrap(t.Data, shape)
        End Function

        ''' <summary>在指定位置插入长度为 1 的维度；零拷贝视图。</summary>
        Public Function expand_dims(t As TensorF, axis As Integer) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeInsertAxis(axis, rank)
            Dim newShape(rank) As Integer
            Dim cursor As Integer = 0

            For d As Integer = 0 To rank
                If d = a Then
                    newShape(d) = 1
                Else
                    newShape(d) = t.Shape(cursor)
                    cursor += 1
                End If
            Next

            Return TensorF.Wrap(t.Data, newShape)
        End Function

        ''' <summary>删除指定单轴（要求该轴大小为 1）；零拷贝视图。</summary>
        Public Function squeeze(t As TensorF, axis As Integer) As TensorF
            Return squeeze(t, New Integer() {axis})
        End Function

        ''' <summary>删除长度为 1 的维度；零拷贝视图。</summary>
        Public Function squeeze(t As TensorF, Optional axes As Integer() = Nothing) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim remove(rank - 1) As Boolean

            If axes Is Nothing Then
                For d As Integer = 0 To rank - 1
                    remove(d) = (t.Shape(d) = 1)
                Next
            Else
                For Each ax As Integer In axes
                    Dim a As Integer = NDShape.NormalizeAxis(ax, rank)

                    If t.Shape(a) <> 1 Then
                        Throw New ArgumentException($"轴 {a} 的大小为 {t.Shape(a)}，不是 1，无法 squeeze", NameOf(axes))
                    End If

                    remove(a) = True
                Next
            End If

            Dim shapeList As New List(Of Integer)()

            For d As Integer = 0 To rank - 1
                If Not remove(d) Then shapeList.Add(t.Shape(d))
            Next

            If shapeList.Count = 0 Then shapeList.Add(1)

            Return TensorF.Wrap(t.Data, shapeList.ToArray())
        End Function

        ''' <summary>沿指定轴拼接多个张量。</summary>
        Public Function concatenate(tensors As TensorF(), axis As Integer) As TensorF
            If tensors Is Nothing OrElse tensors.Length = 0 Then
                Throw New ArgumentException("至少需要一个张量", NameOf(tensors))
            End If

            For Each item As TensorF In tensors
                If item Is Nothing Then Throw New ArgumentNullException(NameOf(tensors), "张量数组中含有空项")
            Next

            If tensors.Length = 1 Then
                Return TensorF.Wrap(CType(tensors(0).Data.Clone(), Single()), CType(tensors(0).Shape.Clone(), Integer()))
            End If

            Dim rank As Integer = tensors(0).Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim refShape As Integer() = tensors(0).Shape
            Dim outShape As Integer() = CType(refShape.Clone(), Integer())
            outShape(a) = 0

            For Each item As TensorF In tensors
                If item.Rank <> rank Then
                    Throw New ArgumentException(
                        $"所有张量的维度数必须相同：参考 {rank} 维，遇到 {item.Rank} 维", NameOf(tensors))
                End If

                For d As Integer = 0 To rank - 1
                    If d <> a AndAlso item.Shape(d) <> refShape(d) Then
                        Throw New ArgumentException(
                            $"拼接轴之外的维度不匹配：轴 {d} 上 {refShape(d)} vs {item.Shape(d)}", NameOf(tensors))
                    End If
                Next

                outShape(a) += item.Shape(a)
            Next

            Dim preAxis As Integer = NDShape.ProductFrom(outShape, 0, a)
            Dim postAxis As Integer = NDShape.ProductFrom(outShape, a + 1, rank)
            Dim dst(NDShape.Size(outShape) - 1) As Single
            Dim dstOffset As Integer = 0

            For block As Integer = 0 To preAxis - 1
                For Each item As TensorF In tensors
                    Dim axisLen As Integer = item.Shape(a)
                    Dim copyLen As Integer = axisLen * postAxis
                    Dim srcBase As Integer = block * copyLen
                    Call Array.Copy(item.Data, srcBase, dst, dstOffset, copyLen)
                    dstOffset += copyLen
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>沿新轴堆叠多个同形张量。</summary>
        Public Function stack(tensors As TensorF(), axis As Integer) As TensorF
            If tensors Is Nothing OrElse tensors.Length = 0 Then
                Throw New ArgumentException("至少需要一个张量", NameOf(tensors))
            End If

            For Each item As TensorF In tensors
                If item Is Nothing Then Throw New ArgumentNullException(NameOf(tensors), "张量数组中含有空项")
            Next

            Dim rank As Integer = tensors(0).Rank
            Dim refShape As Integer() = tensors(0).Shape
            Dim a As Integer = NDShape.NormalizeInsertAxis(axis, rank)

            For idx As Integer = 1 To tensors.Length - 1
                If Not NDShape.ShapeEquals(tensors(idx).Shape, refShape) Then
                    Throw New ArgumentException(
                        $"堆叠要求所有张量同形：{NDShape.ShapeText(refShape)} vs {NDShape.ShapeText(tensors(idx).Shape)}",
                        NameOf(tensors))
                End If
            Next

            Dim outShape(rank) As Integer
            Dim cursor As Integer = 0

            For d As Integer = 0 To rank
                If d = a Then
                    outShape(d) = tensors.Length
                Else
                    outShape(d) = refShape(cursor)
                    cursor += 1
                End If
            Next

            Dim preSize As Integer = NDShape.ProductFrom(refShape, 0, a)
            Dim postSize As Integer = NDShape.ProductFrom(refShape, a, rank)
            Dim dst(NDShape.Size(outShape) - 1) As Single
            Dim numTensors As Integer = tensors.Length

            For i As Integer = 0 To preSize - 1
                For j As Integer = 0 To numTensors - 1
                    Dim srcStart As Integer = i * postSize
                    Dim dstStart As Integer = (i * numTensors + j) * postSize
                    Call Array.Copy(tensors(j).Data, srcStart, dst, dstStart, postSize)
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>一维拼接追加。</summary>
        Public Function append(t As TensorF, values As TensorF) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            If t.Rank <> 1 OrElse values.Rank <> 1 Then Throw New ArgumentException("append 目前只支持一维张量")

            Return concatenate(New TensorF() {t, values}, 0)
        End Function

        ''' <summary>在一维张量末尾追加标量。</summary>
        Public Function append(t As TensorF, value As Single) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If t.Rank <> 1 Then Throw New ArgumentException("append 目前只支持一维张量", NameOf(t))

            Dim src As Single() = t.Data
            Dim dst(src.Length) As Single
            Call Array.Copy(src, dst, src.Length)
            dst(src.Length) = value
            Return TensorF.Wrap(dst, New Integer() {dst.Length})
        End Function

        ''' <summary>沿指定轴等分切分。</summary>
        Public Function split(t As TensorF, numSplits As Integer, Optional axis As Integer = 0) As TensorF()
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If numSplits <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(numSplits))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim axisSize As Integer = t.Shape(a)

            If axisSize Mod numSplits <> 0 Then
                Throw New ArgumentException($"轴 {a} 的大小 {axisSize} 不能被 {numSplits} 整除", NameOf(numSplits))
            End If

            Dim splitSize As Integer = axisSize \ numSplits
            Dim preAxis As Integer = NDShape.ProductFrom(t.Shape, 0, a)
            Dim postAxis As Integer = NDShape.ProductFrom(t.Shape, a + 1, rank)
            Dim subShape As Integer() = CType(t.Shape.Clone(), Integer())
            subShape(a) = splitSize
            Dim results(numSplits - 1) As TensorF

            For s As Integer = 0 To numSplits - 1
                Dim subData(preAxis * splitSize * postAxis - 1) As Single
                Dim dstOffset As Integer = 0
                Dim blockLen As Integer = splitSize * postAxis

                For block As Integer = 0 To preAxis - 1
                    Dim srcBase As Integer = (block * axisSize + s * splitSize) * postAxis
                    Call Array.Copy(t.Data, srcBase, subData, dstOffset, blockLen)
                    dstOffset += blockLen
                Next

                results(s) = TensorF.Wrap(subData, CType(subShape.Clone(), Integer()))
            Next

            Return results
        End Function

        ''' <summary>按边界下标沿指定轴切分。</summary>
        Public Function split(t As TensorF, indices As Integer(), Optional axis As Integer = 0) As TensorF()
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If indices Is Nothing Then Throw New ArgumentNullException(NameOf(indices))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim axisSize As Integer = t.Shape(a)
            Dim bounds As New List(Of Integer)()

            For Each idx As Integer In indices
                If idx < 0 OrElse idx > axisSize Then
                    Throw New ArgumentOutOfRangeException(NameOf(indices), $"切分下标 {idx} 超出轴大小 {axisSize}")
                End If

                If bounds.Count > 0 AndAlso idx < bounds(bounds.Count - 1) Then
                    Throw New ArgumentException("切分下标必须单调不降", NameOf(indices))
                End If

                bounds.Add(idx)
            Next

            Dim edges As New List(Of Integer)()
            edges.Add(0)
            edges.AddRange(bounds)
            edges.Add(axisSize)

            Dim segments As New List(Of TensorF)()
            Dim preAxis As Integer = NDShape.ProductFrom(t.Shape, 0, a)
            Dim postAxis As Integer = NDShape.ProductFrom(t.Shape, a + 1, rank)

            For s As Integer = 0 To edges.Count - 2
                Dim startIdx As Integer = edges(s)
                Dim endIdx As Integer = edges(s + 1)
                Dim segLen As Integer = endIdx - startIdx
                Dim subShape As Integer() = CType(t.Shape.Clone(), Integer())
                subShape(a) = segLen
                Dim subData(preAxis * segLen * postAxis - 1) As Single
                Dim dstOffset As Integer = 0
                Dim blockLen As Integer = segLen * postAxis

                For block As Integer = 0 To preAxis - 1
                    Dim srcBase As Integer = (block * axisSize + startIdx) * postAxis
                    Call Array.Copy(t.Data, srcBase, subData, dstOffset, blockLen)
                    dstOffset += blockLen
                Next

                segments.Add(TensorF.Wrap(subData, subShape))
            Next

            Return segments.ToArray()
        End Function

#End Region

#Region "索引与散射"

        ''' <summary>沿指定轴按下标取元素（1D 下标）。</summary>
        Public Function take(t As TensorF, indices As Integer(), axis As Integer) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If indices Is Nothing Then Throw New ArgumentNullException(NameOf(indices))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim axisSize As Integer = t.Shape(a)
            Dim outShape As Integer() = CType(t.Shape.Clone(), Integer())
            outShape(a) = indices.Length
            Dim preAxis As Integer = NDShape.ProductFrom(t.Shape, 0, a)
            Dim postAxis As Integer = NDShape.ProductFrom(t.Shape, a + 1, rank)
            Dim dst(NDShape.Size(outShape) - 1) As Single
            Dim dstOffset As Integer = 0

            For outer As Integer = 0 To preAxis - 1
                For k As Integer = 0 To indices.Length - 1
                    Dim idx As Integer = indices(k)
                    If idx < 0 Then idx += axisSize
                    If idx < 0 OrElse idx >= axisSize Then
                        Throw New ArgumentOutOfRangeException(NameOf(indices), $"索引 {indices(k)} 超出轴 {a} 大小 {axisSize}")
                    End If

                    Dim srcBase As Integer = (outer * axisSize + idx) * postAxis
                    Call Array.Copy(t.Data, srcBase, dst, dstOffset, postAxis)
                    dstOffset += postAxis
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>沿指定轴用任意形状的索引张量取元素。</summary>
        Public Function take(t As TensorF, indices As TensorF, axis As Integer) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If indices Is Nothing Then Throw New ArgumentNullException(NameOf(indices))

            Dim idxValues As Integer() = NDShape.ToIndices(indices.Data)
            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim axisSize As Integer = t.Shape(a)
            Dim outShapeList As New List(Of Integer)()

            For d As Integer = 0 To a - 1
                outShapeList.Add(t.Shape(d))
            Next

            For Each extent As Integer In indices.Shape
                outShapeList.Add(extent)
            Next

            For d As Integer = a + 1 To rank - 1
                outShapeList.Add(t.Shape(d))
            Next

            Dim outShape As Integer() = outShapeList.ToArray()
            Dim preAxis As Integer = NDShape.ProductFrom(t.Shape, 0, a)
            Dim postAxis As Integer = NDShape.ProductFrom(t.Shape, a + 1, rank)
            Dim dst(NDShape.Size(outShape) - 1) As Single
            Dim dstOffset As Integer = 0

            For outer As Integer = 0 To preAxis - 1
                For k As Integer = 0 To idxValues.Length - 1
                    Dim idx As Integer = idxValues(k)
                    If idx < 0 Then idx += axisSize
                    If idx < 0 OrElse idx >= axisSize Then
                        Throw New ArgumentOutOfRangeException(NameOf(indices), $"索引 {idx} 超出轴 {a} 大小 {axisSize}")
                    End If

                    Dim srcBase As Integer = (outer * axisSize + idx) * postAxis
                    Call Array.Copy(t.Data, srcBase, dst, dstOffset, postAxis)
                    dstOffset += postAxis
                Next
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>按元素下标沿轴取元素（要求 indices 与输入同形）。</summary>
        Public Function take_along_axis(t As TensorF, indices As TensorF, axis As Integer) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If indices Is Nothing Then Throw New ArgumentNullException(NameOf(indices))

            If Not NDShape.ShapeEquals(t.Shape, indices.Shape) Then
                Throw New ArgumentException(
                    $"take_along_axis 目前要求 indices 与输入同形：{NDShape.ShapeText(t.Shape)} vs {NDShape.ShapeText(indices.Shape)}")
            End If

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim axisSize As Integer = t.Shape(a)
            Dim strides As Integer() = NDShape.Strides(t.Shape)
            Dim total As Integer = t.Length
            Dim src As Single() = t.Data
            Dim idxData As Single() = indices.Data
            Dim dst(total - 1) As Single
            Dim coords(rank - 1) As Integer

            For i As Integer = 0 To total - 1
                Dim idx As Integer = CInt(std.Round(CDbl(idxData(i))))
                If idx < 0 Then idx += axisSize
                If idx < 0 OrElse idx >= axisSize Then
                    Throw New ArgumentOutOfRangeException(NameOf(indices), $"索引 {idx} 超出轴 {a} 大小 {axisSize}")
                End If

                Dim srcOffset As Integer = 0

                For d As Integer = 0 To rank - 1
                    Dim c As Integer = If(d = a, idx, coords(d))
                    srcOffset += c * strides(d)
                Next

                dst(i) = src(srcOffset)

                For d As Integer = rank - 1 To 0 Step -1
                    coords(d) += 1

                    If coords(d) < t.Shape(d) Then Exit For

                    coords(d) = 0
                Next
            Next

            Dim outShape As Integer() = CType(t.Shape.Clone(), Integer())
            Return TensorF.Wrap(dst, outShape)
        End Function

        ''' <summary>二维矩阵按行/列下标集合设置常量。</summary>
        Public Function scatter_set2d(t As TensorF, rows As Integer(), cols As Integer(), value As Single) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If rows Is Nothing Then Throw New ArgumentNullException(NameOf(rows))
            If cols Is Nothing Then Throw New ArgumentNullException(NameOf(cols))
            If t.Rank <> 2 Then Throw New ArgumentException($"scatter_set2d 要求二维张量，实际 {NDShape.ShapeText(t.Shape)}", NameOf(t))
            If rows.Length <> cols.Length Then Throw New ArgumentException("rows 与 cols 长度必须一致")

            Dim nRows As Integer = t.Shape(0)
            Dim nCols As Integer = t.Shape(1)
            Dim dst As Single() = CType(t.Data.Clone(), Single())

            For k As Integer = 0 To rows.Length - 1
                Dim r As Integer = rows(k)
                Dim c As Integer = cols(k)

                If r < 0 OrElse r >= nRows OrElse c < 0 OrElse c >= nCols Then
                    Throw New ArgumentOutOfRangeException(NameOf(rows), $"下标 ({r}, {c}) 超出矩阵大小 [{nRows}, {nCols}]")
                End If

                dst(r * nCols + c) = value
            Next

            Return TensorF.Wrap(dst, CType(t.Shape.Clone(), Integer()))
        End Function

        ''' <summary>行/列下标以张量形式给出的二维散射设置。</summary>
        Public Function scatter_set2d(t As TensorF, rows As TensorF, cols As TensorF, value As Single) As TensorF
            If rows Is Nothing Then Throw New ArgumentNullException(NameOf(rows))
            If cols Is Nothing Then Throw New ArgumentNullException(NameOf(cols))
            Return scatter_set2d(t, NDShape.ToIndices(rows.Data), NDShape.ToIndices(cols.Data), value)
        End Function

        ''' <summary>沿指定轴返回排序下标。</summary>
        Public Function argsort(t As TensorF, Optional axis As Integer = -1, Optional descending As Boolean = False) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim axisLen As Integer = t.Shape(a)
            Dim outerCount As Integer = NDShape.ProductFrom(t.Shape, 0, a)
            Dim innerCount As Integer = NDShape.ProductFrom(t.Shape, a + 1, rank)
            Dim src As Single() = t.Data
            Dim dst(src.Length - 1) As Single

            For outer As Integer = 0 To outerCount - 1
                For inner As Integer = 0 To innerCount - 1
                    Dim keys(axisLen - 1) As Single
                    Dim idx(axisLen - 1) As Integer

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        keys(k) = src(pos)
                        idx(k) = k
                    Next

                    Call Array.Sort(keys, idx)

                    If descending Then
                        Call Array.Reverse(idx)
                    End If

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        dst(pos) = idx(k)
                    Next
                Next
            Next

            Return TensorF.Wrap(dst, CType(t.Shape.Clone(), Integer()))
        End Function

#End Region

#Region "规约"

        Private Enum ReduceKindF
            Sum = 0
            Mean = 1
            Max = 2
            Min = 3
            Prod = 4
        End Enum

        Public Function sum(t As TensorF, Optional axes As Integer() = Nothing, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, axes, keepdims, ReduceKindF.Sum)
        End Function

        Public Function sum(t As TensorF, axis As Integer, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, New Integer() {axis}, keepdims, ReduceKindF.Sum)
        End Function

        Public Function mean(t As TensorF, Optional axes As Integer() = Nothing, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, axes, keepdims, ReduceKindF.Mean)
        End Function

        Public Function mean(t As TensorF, axis As Integer, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, New Integer() {axis}, keepdims, ReduceKindF.Mean)
        End Function

        Public Function max(t As TensorF, Optional axes As Integer() = Nothing, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, axes, keepdims, ReduceKindF.Max)
        End Function

        Public Function max(t As TensorF, axis As Integer, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, New Integer() {axis}, keepdims, ReduceKindF.Max)
        End Function

        Public Function min(t As TensorF, Optional axes As Integer() = Nothing, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, axes, keepdims, ReduceKindF.Min)
        End Function

        Public Function min(t As TensorF, axis As Integer, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, New Integer() {axis}, keepdims, ReduceKindF.Min)
        End Function

        Public Function prod(t As TensorF, Optional axes As Integer() = Nothing, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, axes, keepdims, ReduceKindF.Prod)
        End Function

        Public Function prod(t As TensorF, axis As Integer, Optional keepdims As Boolean = False) As TensorF
            Return ReduceCore(t, New Integer() {axis}, keepdims, ReduceKindF.Prod)
        End Function

        Private Function ReduceCore(t As TensorF, axes As Integer(), keepdims As Boolean, kind As ReduceKindF) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim srcShape As Integer() = t.Shape
            Dim reduced(rank - 1) As Boolean

            If axes Is Nothing Then
                For d As Integer = 0 To rank - 1
                    reduced(d) = True
                Next
            Else
                For Each ax As Integer In axes
                    reduced(NDShape.NormalizeAxis(ax, rank)) = True
                Next
            End If

            Dim keepShape(rank - 1) As Integer
            Dim outList As New List(Of Integer)()
            Dim reducedCount As Long = 1

            For d As Integer = 0 To rank - 1
                If reduced(d) Then
                    keepShape(d) = 1
                    reducedCount *= srcShape(d)
                Else
                    keepShape(d) = srcShape(d)
                    outList.Add(srcShape(d))
                End If
            Next

            If outList.Count = 0 Then outList.Add(1)

            Dim outShape As Integer() = outList.ToArray()
            Dim outStrides As Integer() = NDShape.Strides(keepShape)
            Dim dst(NDShape.Size(keepShape) - 1) As Single

            Select Case kind
                Case ReduceKindF.Max
                    Call Array.Fill(dst, CSng(Double.NegativeInfinity))
                Case ReduceKindF.Min
                    Call Array.Fill(dst, CSng(Double.PositiveInfinity))
                Case ReduceKindF.Prod
                    Call Array.Fill(dst, 1.0F)
            End Select

            Dim src As Single() = t.Data
            Dim total As Integer = src.Length
            Dim coords(rank - 1) As Integer
            Dim outIdx As Integer = 0

            For i As Integer = 0 To total - 1
                Dim value As Single = src(i)

                Select Case kind
                    Case ReduceKindF.Sum, ReduceKindF.Mean
                        dst(outIdx) += value
                    Case ReduceKindF.Max
                        If value > dst(outIdx) Then dst(outIdx) = value
                    Case ReduceKindF.Min
                        If value < dst(outIdx) Then dst(outIdx) = value
                    Case ReduceKindF.Prod
                        dst(outIdx) *= value
                End Select

                If i <> total - 1 Then
                    For d As Integer = rank - 1 To 0 Step -1
                        coords(d) += 1

                        If Not reduced(d) Then outIdx += outStrides(d)

                        If coords(d) < srcShape(d) Then Exit For

                        coords(d) = 0

                        If Not reduced(d) Then outIdx -= srcShape(d) * outStrides(d)
                    Next
                End If
            Next

            If kind = ReduceKindF.Mean Then
                Dim factor As Single = If(reducedCount = 0, 0.0F, CSng(1.0 / reducedCount))

                For i As Integer = 0 To dst.Length - 1
                    dst(i) *= factor
                Next
            End If

            If keepdims Then
                Return TensorF.Wrap(dst, keepShape)
            Else
                Return TensorF.Wrap(dst, outShape)
            End If
        End Function

        ''' <summary>沿指定轴求最大值的下标（结果以浮点存储）。</summary>
        Public Function argmax(t As TensorF, Optional axis As Integer = -1, Optional keepdims As Boolean = False) As TensorF
            Return ArgReduce(t, axis, keepdims, findMax:=True)
        End Function

        ''' <summary>沿指定轴求最小值的下标。</summary>
        Public Function argmin(t As TensorF, Optional axis As Integer = -1, Optional keepdims As Boolean = False) As TensorF
            Return ArgReduce(t, axis, keepdims, findMax:=False)
        End Function

        Private Function ArgReduce(t As TensorF, axis As Integer, keepdims As Boolean, findMax As Boolean) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim srcShape As Integer() = t.Shape
            Dim axisLen As Integer = srcShape(a)
            Dim strides As Integer() = NDShape.Strides(srcShape)
            Dim keepShape As Integer() = CType(srcShape.Clone(), Integer())
            keepShape(a) = 1
            Dim outList As New List(Of Integer)()

            For d As Integer = 0 To rank - 1
                If d <> a Then outList.Add(srcShape(d))
            Next

            If outList.Count = 0 Then outList.Add(1)

            Dim outShape As Integer() = outList.ToArray()
            Dim totalOut As Integer = NDShape.Size(keepShape)
            Dim dst(totalOut - 1) As Single
            Dim src As Single() = t.Data

            For outIdx As Integer = 0 To totalOut - 1
                Dim rest As Integer = outIdx
                Dim baseOffset As Integer = 0

                For d As Integer = rank - 1 To 0 Step -1
                    Dim coord As Integer = rest Mod keepShape(d)
                    rest \= keepShape(d)

                    If d <> a Then baseOffset += coord * strides(d)
                Next

                Dim bestIdx As Integer = 0
                Dim bestValue As Single = src(baseOffset)

                For k As Integer = 1 To axisLen - 1
                    Dim v As Single = src(baseOffset + k * strides(a))
                    Dim better As Boolean = If(findMax, v > bestValue, v < bestValue)

                    If better Then
                        bestValue = v
                        bestIdx = k
                    End If
                Next

                dst(outIdx) = bestIdx
            Next

            If keepdims Then
                Return TensorF.Wrap(dst, keepShape)
            Else
                Return TensorF.Wrap(dst, outShape)
            End If
        End Function

        ''' <summary>沿指定轴的累加和。</summary>
        Public Function cumsum(t As TensorF, Optional axis As Integer = -1) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))

            Dim rank As Integer = t.Rank
            Dim a As Integer = NDShape.NormalizeAxis(axis, rank)
            Dim axisLen As Integer = t.Shape(a)
            Dim outerCount As Integer = NDShape.ProductFrom(t.Shape, 0, a)
            Dim innerCount As Integer = NDShape.ProductFrom(t.Shape, a + 1, rank)
            Dim src As Single() = t.Data
            Dim dst(src.Length - 1) As Single

            For outer As Integer = 0 To outerCount - 1
                For inner As Integer = 0 To innerCount - 1
                    Dim running As Single = 0.0F

                    For k As Integer = 0 To axisLen - 1
                        Dim pos As Integer = (outer * axisLen + k) * innerCount + inner
                        running += src(pos)
                        dst(pos) = running
                    Next
                Next
            Next

            Return TensorF.Wrap(dst, CType(t.Shape.Clone(), Integer()))
        End Function

#End Region

#Region "填充"

        ''' <summary>常量填充。</summary>
        Public Function pad(t As TensorF, before As Integer(), after As Integer(), Optional value As Single = 0.0F) As TensorF
            If t Is Nothing Then Throw New ArgumentNullException(NameOf(t))
            If before Is Nothing OrElse after Is Nothing Then
                Throw New ArgumentNullException(NameOf(before))
            End If

            Dim rank As Integer = t.Rank
            If before.Length <> rank OrElse after.Length <> rank Then
                Throw New ArgumentException($"pad 的 before/after 长度必须等于维度数 {rank}")
            End If

            Dim srcShape As Integer() = t.Shape
            Dim outShape(rank - 1) As Integer

            For d As Integer = 0 To rank - 1
                If before(d) < 0 OrElse after(d) < 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(before), "填充量不能为负")
                End If

                outShape(d) = srcShape(d) + before(d) + after(d)
            Next

            Dim total As Integer = NDShape.Size(outShape)
            Dim srcStrides As Integer() = NDShape.Strides(srcShape)
            Dim src As Single() = t.Data
            Dim dst(total - 1) As Single
            Dim coords(rank - 1) As Integer

            For i As Integer = 0 To total - 1
                Dim inside As Boolean = True
                Dim srcOffset As Integer = 0

                For d As Integer = 0 To rank - 1
                    Dim c As Integer = coords(d) - before(d)

                    If c < 0 OrElse c >= srcShape(d) Then
                        inside = False
                        Exit For
                    End If

                    srcOffset += c * srcStrides(d)
                Next

                dst(i) = If(inside, src(srcOffset), value)

                If i <> total - 1 Then
                    For d As Integer = rank - 1 To 0 Step -1
                        coords(d) += 1

                        If coords(d) < outShape(d) Then Exit For

                        coords(d) = 0
                    Next
                End If
            Next

            Return TensorF.Wrap(dst, outShape)
        End Function

#End Region

    End Module

End Namespace
