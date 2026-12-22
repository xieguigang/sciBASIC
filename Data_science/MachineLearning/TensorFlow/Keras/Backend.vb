' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/Backend.vb
'
'  形状、广播、填充等底层工具。全部按行主序扁平下标计算，供 ops 与各层共用。
' /********************************************************************************/

Imports std = System.Math

Namespace Keras

    ''' <summary>
    ''' Keras 层与算子共用的形状/广播/填充工具。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 计算后端（<c>TensorComputeBase.MapBinary</c>）要求两个操作数形状完全相同，
    ''' 不提供 NumPy 式广播。这里把广播显式实现出来：前向用 <see cref="BroadcastTo"/>
    ''' 把较小的操作数展开，反向用 <see cref="SumToShape"/> 把梯度沿被广播的维度累加回去。
    ''' </para>
    ''' <para>
    ''' 所有下标都按行主序（C 顺序）计算，不使用 <c>Tensor.Item(indexes)</c>：
    ''' 后者走列主序路径，与 <c>GetFlatIndex</c> 不一致。
    ''' </para>
    ''' </remarks>
    Friend Module KerasBackend

        ''' <summary>形状的元素总数（带 32 位容量校验）。</summary>
        Friend Function SizeOf(shape As Integer()) As Integer
            Dim total As Long = 1

            For Each size As Integer In shape
                If size < 0 Then
                    Throw New ArgumentException($"形状中存在负数维度：{size}", NameOf(shape))
                End If

                total *= size

                If total > Integer.MaxValue Then
                    Throw New NotSupportedException(
                        $"形状 [{String.Join(", ", shape)}] 共 {total} 个元素，超过容量上限 {Integer.MaxValue}")
                End If
            Next

            Return CInt(total)
        End Function

        ''' <summary>行主序步长。</summary>
        Friend Function StridesOf(shape As Integer()) As Integer()
            Dim strides(shape.Length - 1) As Integer
            Dim distance As Integer = 1

            For d As Integer = shape.Length - 1 To 0 Step -1
                strides(d) = distance
                distance *= shape(d)
            Next

            Return strides
        End Function

        ''' <summary>把负轴（<c>-1</c> 表示最后一维）归一化为非负下标。</summary>
        Friend Function NormalizeAxis(axis As Integer, rank As Integer) As Integer
            If axis < 0 Then
                Return axis + rank
            End If

            Return axis
        End Function

        ''' <summary>计算两个形状广播后的结果形状（右对齐，逐维取最大值）。</summary>
        Friend Function BroadcastShape(a As Integer(), b As Integer()) As Integer()
            Dim rank As Integer = std.Max(a.Length, b.Length)
            Dim result(rank - 1) As Integer

            For i As Integer = 0 To rank - 1
                Dim da As Integer = AxisAt(a, i, rank)
                Dim db As Integer = AxisAt(b, i, rank)

                If da <> db AndAlso da <> 1 AndAlso db <> 1 Then
                    Throw New ArgumentException(
                        $"张量形状 [{String.Join(", ", a)}] 与 [{String.Join(", ", b)}] 无法广播")
                End If

                result(i) = std.Max(da, db)
            Next

            Return result
        End Function

        Private Function AxisAt(shape As Integer(), index As Integer, rank As Integer) As Integer
            Dim offset As Integer = rank - shape.Length

            If index < offset Then
                Return 1
            End If

            Return shape(index - offset)
        End Function

        ''' <summary>把张量广播到目标形状（形状已相同则原样返回）。</summary>
        Friend Function BroadcastTo(t As Tensor, shape As Integer()) As Tensor
            If t.Shape.SequenceEqual(shape) Then
                Return t
            End If

            Dim sourceShape As Integer() = t.Shape

            If shape.Length < sourceShape.Length Then
                Throw New ArgumentException(
                    $"无法把形状 [{String.Join(", ", sourceShape)}] 广播到更低秩的 [{String.Join(", ", shape)}]")
            End If

            Dim total As Integer = SizeOf(shape)
            Dim result(total - 1) As Double
            Dim source As Double() = t.Data
            Dim strides As Integer() = StridesOf(sourceShape)
            Dim offset As Integer = shape.Length - sourceShape.Length
            Dim coords(shape.Length - 1) As Integer

            For i As Integer = 0 To total - 1
                Dim rest As Integer = i

                For d As Integer = shape.Length - 1 To 0 Step -1
                    coords(d) = rest Mod shape(d)
                    rest \= shape(d)
                Next

                Dim sourceIndex As Integer = 0

                For d As Integer = 0 To sourceShape.Length - 1
                    Dim c As Integer = If(sourceShape(d) = 1, 0, coords(offset + d))
                    sourceIndex += c * strides(d)
                Next

                result(i) = source(sourceIndex)
            Next

            Return Tensor.Wrap(result, shape)
        End Function

        ''' <summary>把梯度沿被广播的维度累加回原始形状（<see cref="BroadcastTo"/> 的逆运算）。</summary>
        Friend Function SumToShape(gradient As Tensor, shape As Integer()) As Tensor
            If gradient.Shape.SequenceEqual(shape) Then
                Return gradient
            End If

            Dim sourceShape As Integer() = gradient.Shape
            Dim rank As Integer = sourceShape.Length

            If shape.Length > rank Then
                Throw New ArgumentException(
                    $"无法把形状 [{String.Join(", ", sourceShape)}] 的梯度归约到更高秩的 [{String.Join(", ", shape)}]")
            End If

            Dim result(SizeOf(shape) - 1) As Double
            Dim source As Double() = gradient.Data
            Dim targetStrides As Integer() = StridesOf(shape)
            Dim offset As Integer = rank - shape.Length
            Dim coords(rank - 1) As Integer

            For i As Integer = 0 To source.Length - 1
                Dim rest As Integer = i

                For d As Integer = rank - 1 To 0 Step -1
                    coords(d) = rest Mod sourceShape(d)
                    rest \= sourceShape(d)
                Next

                Dim targetIndex As Integer = 0

                For d As Integer = 0 To shape.Length - 1
                    Dim c As Integer = If(shape(d) = 1, 0, coords(offset + d))
                    targetIndex += c * targetStrides(d)
                Next

                result(targetIndex) += source(i)
            Next

            Return Tensor.Wrap(result, shape)
        End Function

        ''' <summary>
        ''' 把沿某个轴归约后的梯度还原成输入形状（<c>keepdims=False</c> 时先补回长度为 1 的维度）。
        ''' </summary>
        Friend Function ExpandAxis(gradient As Tensor, axis As Integer, shape As Integer()) As Tensor
            If gradient.Rank = shape.Length Then
                Return BroadcastTo(gradient, shape)
            End If

            Dim expanded(gradient.Rank) As Integer
            Dim cursor As Integer = 0

            For i As Integer = 0 To shape.Length - 1
                If i = axis Then
                    expanded(i) = 1
                Else
                    expanded(i) = gradient.Shape(cursor)
                    cursor += 1
                End If
            Next

            Return BroadcastTo(Tensor.Wrap(gradient.Data, expanded), shape)
        End Function

        ''' <summary>
        ''' 对 channel-last 的四维张量做四周常量填充：(N, H, W, C) → (N, H+top+bottom, W+left+right, C)。
        ''' </summary>
        Friend Function PadTensor(t As Tensor, top As Integer, bottom As Integer,
                                 left As Integer, right As Integer, value As Double) As Tensor
            If t.Rank <> 4 Then
                Throw New ArgumentException($"填充要求四维张量 (N,H,W,C)，实际为 [{String.Join(", ", t.Shape)}]")
            End If

            Dim n As Integer = t.Shape(0), h As Integer = t.Shape(1)
            Dim w As Integer = t.Shape(2), c As Integer = t.Shape(3)
            Dim outH As Integer = h + top + bottom
            Dim outW As Integer = w + left + right

            Dim result = New Tensor(n, outH, outW, c)

            If value <> 0 Then
                Call Array.Fill(result.Data, value)
            End If

            Dim src As Double() = t.Data
            Dim dst As Double() = result.Data

            For b As Integer = 0 To n - 1
                For y As Integer = 0 To h - 1
                    Dim srcRow As Integer = ((b * h + y) * w) * c
                    Dim dstRow As Integer = ((b * outH + y + top) * outW + left) * c
                    Call Array.Copy(src, srcRow, dst, dstRow, w * c)
                Next
            Next

            Return result
        End Function

        ''' <summary>裁掉 <see cref="PadTensor"/> 加出来的四周区域（用于把补边后的梯度还原）。</summary>
        Friend Function CropTensor(t As Tensor, top As Integer, bottom As Integer,
                                   left As Integer, right As Integer) As Tensor
            If t.Rank <> 4 Then
                Throw New ArgumentException($"裁剪要求四维张量 (N,H,W,C)，实际为 [{String.Join(", ", t.Shape)}]")
            End If

            Dim n As Integer = t.Shape(0), h As Integer = t.Shape(1)
            Dim w As Integer = t.Shape(2), c As Integer = t.Shape(3)
            Dim outH As Integer = h - top - bottom
            Dim outW As Integer = w - left - right

            If outH <= 0 OrElse outW <= 0 Then
                Throw New ArgumentException($"裁剪后尺寸非法：{outH}x{outW}")
            End If

            Dim result = New Tensor(n, outH, outW, c)
            Dim src As Double() = t.Data
            Dim dst As Double() = result.Data

            For b As Integer = 0 To n - 1
                For y As Integer = 0 To outH - 1
                    Dim srcRow As Integer = ((b * h + y + top) * w + left) * c
                    Dim dstRow As Integer = ((b * outH + y) * outW) * c
                    Call Array.Copy(src, srcRow, dst, dstRow, outW * c)
                Next
            Next

            Return result
        End Function

        ''' <summary>沿第 0 轴按行下标取子集（批切分 / 打乱用，不参与梯度）。</summary>
        Friend Function TakeRows(t As Tensor, indices As Integer()) As Tensor
            If t.Rank < 1 Then
                Throw New ArgumentException("取行要求至少一维张量")
            End If

            Dim rows As Integer = t.Shape(0)
            Dim rowSize As Integer = t.Length \ rows
            Dim shape As Integer() = CType(t.Shape.Clone(), Integer())
            shape(0) = indices.Length

            Dim result = New Tensor(shape)
            Dim src As Double() = t.Data
            Dim dst As Double() = result.Data

            For i As Integer = 0 To indices.Length - 1
                Dim index As Integer = indices(i)

                If index < 0 OrElse index >= rows Then
                    Throw New ArgumentOutOfRangeException(NameOf(indices), $"行下标 {index} 越界（共 {rows} 行）")
                End If

                Call Array.Copy(src, index * rowSize, dst, i * rowSize, rowSize)
            Next

            Return result
        End Function

        ''' <summary>把 <paramref name="source"/> 逐元素累加进 <paramref name="target"/>。</summary>
        Friend Sub AddInto(target As Double(), source As Double())
            If target.Length <> source.Length Then
                Throw New ArgumentException($"累加长度不一致：{target.Length} vs {source.Length}")
            End If

            For i As Integer = 0 To target.Length - 1
                target(i) += source(i)
            Next
        End Sub

        ''' <summary>整数标签的 one-hot 编码，返回 <c>[labels.Length, depth]</c>。</summary>
        Friend Function OneHotTensor(labels As Double(), depth As Integer) As Tensor
            Dim result = New Tensor(labels.Length, depth)
            Dim dst As Double() = result.Data

            For i As Integer = 0 To labels.Length - 1
                Dim label As Integer = CInt(std.Round(labels(i)))

                If label < 0 OrElse label >= depth Then
                    Throw New ArgumentOutOfRangeException(NameOf(labels),
                        $"标签 {label} 超出类别数 {depth}")
                End If

                dst(i * depth + label) = 1.0
            Next

            Return result
        End Function

        ''' <summary>沿最后一维求 argmax（标签预测用，不参与梯度）。</summary>
        Friend Function ArgMaxLastAxis(t As Tensor) As Integer()
            Dim rank As Integer = t.Rank
            Dim cols As Integer = t.Shape(rank - 1)
            Dim rows As Integer = t.Length \ cols
            Dim data As Double() = t.Data
            Dim result(rows - 1) As Integer

            For r As Integer = 0 To rows - 1
                Dim best As Integer = 0
                Dim bestValue As Double = data(r * cols)

                For c As Integer = 1 To cols - 1
                    Dim v As Double = data(r * cols + c)

                    If v > bestValue Then
                        bestValue = v
                        best = c
                    End If
                Next

                result(r) = best
            Next

            Return result
        End Function

        ''' <summary>最后一维的 argmax 下标，返回与输入同形（最后一维变为 1）的张量。</summary>
        Friend Function ArgMaxLastAxisTensor(t As Tensor) As Tensor
            Dim rank As Integer = t.Rank
            Dim cols As Integer = t.Shape(rank - 1)
            Dim rows As Integer = t.Length \ cols
            Dim idx As Integer() = ArgMaxLastAxis(t)
            Dim shape As Integer() = CType(t.Shape.Clone(), Integer())
            shape(rank - 1) = 1

            Dim result = New Tensor(shape)
            Dim dst As Double() = result.Data

            For r As Integer = 0 To rows - 1
                dst(r) = idx(r)
            Next

            Return result
        End Function

        ''' <summary>把张量包装成指定精度的 Variable。</summary>
        Friend Function AsVariable(t As Tensor, dtype As DType) As Variable
            If dtype = DType.Float32 Then
                Return New Variable(TensorF.FromDoubles(t.Data, t.Shape))
            End If

            Return New Variable(t)
        End Function

        ''' <summary>按精度创建零张量 Variable。</summary>
        Friend Function Zeros(shape As Integer(), dtype As DType) As Variable
            If dtype = DType.Float32 Then
                Return New Variable(TensorF.Zeros(shape))
            End If

            Return New Variable(Tensor.Zeros(shape))
        End Function

        ''' <summary>沿最后一维求 argmax（按扁平数据）。</summary>
        Friend Function ArgMaxLastAxis(data As Double(), cols As Integer) As Integer()
            Dim rows As Integer = data.Length \ cols
            Dim result(rows - 1) As Integer

            For r As Integer = 0 To rows - 1
                Dim best As Integer = 0
                Dim bestValue As Double = data(r * cols)

                For c As Integer = 1 To cols - 1
                    Dim v As Double = data(r * cols + c)

                    If v > bestValue Then
                        bestValue = v
                        best = c
                    End If
                Next

                result(r) = best
            Next

            Return result
        End Function

#Region "单精度广播与形状"

        ''' <summary>单精度广播展开。</summary>
        Friend Function BroadcastToF(t As TensorF, shape As Integer()) As TensorF
            If t.Shape.SequenceEqual(shape) Then
                Return t
            End If

            Dim sourceShape As Integer() = t.Shape

            If shape.Length < sourceShape.Length Then
                Throw New ArgumentException(
                    $"无法把形状 [{String.Join(", ", sourceShape)}] 广播到更低秩的 [{String.Join(", ", shape)}]")
            End If

            Dim total As Integer = SizeOf(shape)
            Dim result(total - 1) As Single
            Dim source As Single() = t.Data
            Dim strides As Integer() = StridesOf(sourceShape)
            Dim offset As Integer = shape.Length - sourceShape.Length
            Dim coords(shape.Length - 1) As Integer

            For i As Integer = 0 To total - 1
                Dim rest As Integer = i

                For d As Integer = shape.Length - 1 To 0 Step -1
                    coords(d) = rest Mod shape(d)
                    rest \= shape(d)
                Next

                Dim sourceIndex As Integer = 0

                For d As Integer = 0 To sourceShape.Length - 1
                    Dim c As Integer = If(sourceShape(d) = 1, 0, coords(offset + d))
                    sourceIndex += c * strides(d)
                Next

                result(i) = source(sourceIndex)
            Next

            Return TensorF.Wrap(result, shape)
        End Function

        ''' <summary>单精度梯度归约回原始形状。</summary>
        Friend Function SumToShapeF(gradient As TensorF, shape As Integer()) As TensorF
            If gradient.Shape.SequenceEqual(shape) Then
                Return gradient
            End If

            Dim sourceShape As Integer() = gradient.Shape
            Dim rank As Integer = sourceShape.Length

            If shape.Length > rank Then
                Throw New ArgumentException(
                    $"无法把形状 [{String.Join(", ", sourceShape)}] 的梯度归约到更高秩的 [{String.Join(", ", shape)}]")
            End If

            Dim result(SizeOf(shape) - 1) As Single
            Dim source As Single() = gradient.Data
            Dim targetStrides As Integer() = StridesOf(shape)
            Dim offset As Integer = rank - shape.Length
            Dim coords(rank - 1) As Integer

            For i As Integer = 0 To source.Length - 1
                Dim rest As Integer = i

                For d As Integer = rank - 1 To 0 Step -1
                    coords(d) = rest Mod sourceShape(d)
                    rest \= sourceShape(d)
                Next

                Dim targetIndex As Integer = 0

                For d As Integer = 0 To shape.Length - 1
                    Dim c As Integer = If(shape(d) = 1, 0, coords(offset + d))
                    targetIndex += c * targetStrides(d)
                Next

                result(targetIndex) += source(i)
            Next

            Return TensorF.Wrap(result, shape)
        End Function

        ''' <summary>单精度版本：把归约梯度还原成输入形状。</summary>
        Friend Function ExpandAxisF(gradient As TensorF, axis As Integer, shape As Integer()) As TensorF
            If gradient.Rank = shape.Length Then
                Return BroadcastToF(gradient, shape)
            End If

            Dim expanded(gradient.Rank) As Integer
            Dim cursor As Integer = 0

            For i As Integer = 0 To shape.Length - 1
                If i = axis Then
                    expanded(i) = 1
                Else
                    expanded(i) = gradient.Shape(cursor)
                    cursor += 1
                End If
            Next

            Return BroadcastToF(TensorF.Wrap(gradient.Data, expanded), shape)
        End Function

        ''' <summary>单精度四维补边。</summary>
        Friend Function PadTensorF(t As TensorF, top As Integer, bottom As Integer,
                                   left As Integer, right As Integer, value As Single) As TensorF
            Dim n As Integer = t.Shape(0), h As Integer = t.Shape(1)
            Dim w As Integer = t.Shape(2), c As Integer = t.Shape(3)
            Dim outH As Integer = h + top + bottom
            Dim outW As Integer = w + left + right

            Dim result = TensorF.Filled({n, outH, outW, c}, value)
            Dim src As Single() = t.Data
            Dim dst As Single() = result.Data

            For b As Integer = 0 To n - 1
                For y As Integer = 0 To h - 1
                    Dim srcRow As Integer = ((b * h + y) * w) * c
                    Dim dstRow As Integer = ((b * outH + y + top) * outW + left) * c
                    Call Array.Copy(src, srcRow, dst, dstRow, w * c)
                Next
            Next

            Return result
        End Function

        ''' <summary>单精度四维裁剪（补边的反向）。</summary>
        Friend Function CropTensorF(t As TensorF, top As Integer, bottom As Integer,
                                    left As Integer, right As Integer) As TensorF
            Dim n As Integer = t.Shape(0), h As Integer = t.Shape(1)
            Dim w As Integer = t.Shape(2), c As Integer = t.Shape(3)
            Dim outH As Integer = h - top - bottom
            Dim outW As Integer = w - left - right

            Dim result = New TensorF(n, outH, outW, c)
            Dim src As Single() = t.Data
            Dim dst As Single() = result.Data

            For b As Integer = 0 To n - 1
                For y As Integer = 0 To outH - 1
                    Dim srcRow As Integer = ((b * h + y + top) * w + left) * c
                    Dim dstRow As Integer = ((b * outH + y) * outW) * c
                    Call Array.Copy(src, srcRow, dst, dstRow, outW * c)
                Next
            Next

            Return result
        End Function

        ''' <summary>单精度按行取子集。</summary>
        Friend Function TakeRowsF(t As TensorF, indices As Integer()) As TensorF
            Dim rows As Integer = t.Shape(0)
            Dim rowSize As Integer = t.Length \ rows
            Dim shape As Integer() = CType(t.Shape.Clone(), Integer())
            shape(0) = indices.Length

            Dim result = New TensorF(shape)
            Dim src As Single() = t.Data
            Dim dst As Single() = result.Data

            For i As Integer = 0 To indices.Length - 1
                Call Array.Copy(src, indices(i) * rowSize, dst, i * rowSize, rowSize)
            Next

            Return result
        End Function

#End Region

#Region "随机数"

        <ThreadStatic>
        Private _rng As Random
        <ThreadStatic>
        Private _rngSeed As Integer
        Private ReadOnly _rngLock As New Object()

        ''' <summary>设置后续初始化/丢弃所用随机数种子（<c>keras.utils.set_random_seed</c>）。</summary>
        Friend Sub SetSeed(seed As Integer)
            SyncLock _rngLock
                _rngSeed = seed
                _rng = New Random(seed)
            End SyncLock
        End Sub

        Private Function Rng() As Random
            Dim value As Random = _rng

            If value Is Nothing Then
                SyncLock _rngLock
                    If _rng Is Nothing Then
                        _rngSeed = Environment.TickCount
                        _rng = New Random(_rngSeed)
                    End If

                    value = _rng
                End SyncLock
            End If

            Return value
        End Function

        ''' <summary>[0, 1) 均匀随机数。</summary>
        Friend Function NextDouble() As Double
            SyncLock _rngLock
                Return Rng().NextDouble()
            End SyncLock
        End Function

        ''' <summary>标准正态随机数（Box-Muller）。</summary>
        Friend Function NextNormal() As Double
            SyncLock _rngLock
                Dim u1 As Double = 1.0 - Rng().NextDouble()
                Dim u2 As Double = 1.0 - Rng().NextDouble()

                Return std.Sqrt(-2.0 * std.Log(u1)) * std.Cos(2.0 * std.PI * u2)
            End SyncLock
        End Function

#End Region

    End Module

End Namespace
