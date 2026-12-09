' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\autograd\Broadcast.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace autograd

    ''' <summary>
    ''' 形状与广播工具。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 计算后端（<c>TensorComputeBase.MapBinary</c>）要求两个操作数<b>形状完全相同</b>，
    ''' 不做 NumPy 式广播。这里把广播显式实现出来：前向用 <see cref="BroadcastTo"/> 把较小的
    ''' 操作数展开，反向用 <see cref="SumToShape"/> 把梯度沿被广播的维度累加回去。
    ''' </para>
    ''' <para>
    ''' 所有下标都按<b>行主序</b>计算，不使用 <c>Tensor.Item(indexes)</c>——后者走的是列主序路径
    ''' （<c>Tensor.Get1DInd</c>），与 <c>GetFlatIndex</c> 不一致。
    ''' </para>
    ''' </remarks>
    Friend Module Broadcast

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
                        $"形状 [{String.Join(", ", shape)}] 共 {total} 个元素，超过单个数组的容量上限 {Integer.MaxValue}")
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

        ''' <summary>把负维度（<c>-1</c> 表示最后一维）归一化为非负下标。</summary>
        Friend Function NormalizeAxis(axis As Integer, rank As Integer) As Integer
            If axis < 0 Then
                Return axis + rank
            End If

            Return axis
        End Function

        ''' <summary>计算两个形状广播后的结果形状（NumPy 规则：右对齐，逐维取最大值）。</summary>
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

        ''' <summary>
        ''' 把张量广播到目标形状（按需复制；形状已相同则原样返回）。
        ''' </summary>
        ''' <param name="t">源张量</param>
        ''' <param name="shape">目标形状</param>
        Friend Function BroadcastTo(t As Tensor, shape As Integer()) As Tensor
            If t.Shape.SequenceEqual(shape) Then
                Return t
            End If

            Dim sourceShape As Integer() = t.Shape

            If shape.Length < sourceShape.Length Then
                Throw New ArgumentException(
                    $"无法把形状 [{String.Join(", ", sourceShape)}] 广播到更高维的 [{String.Join(", ", shape)}]")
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

        ''' <summary>
        ''' 把梯度沿"被广播的维度"累加回原始形状（<see cref="BroadcastTo"/> 的逆运算）。
        ''' </summary>
        ''' <param name="gradient">上游梯度</param>
        ''' <param name="shape">原始（广播前）形状</param>
        Friend Function SumToShape(gradient As Tensor, shape As Integer()) As Tensor
            If gradient.Shape.SequenceEqual(shape) Then
                Return gradient
            End If

            Dim sourceShape As Integer() = gradient.Shape
            Dim rank As Integer = sourceShape.Length

            If shape.Length > rank Then
                Throw New ArgumentException(
                    $"无法把形状 [{String.Join(", ", sourceShape)}] 的梯度归约到更高维的 [{String.Join(", ", shape)}]")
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
        ''' <param name="gradient">上游梯度</param>
        ''' <param name="axis">被归约的轴（已归一化）</param>
        ''' <param name="shape">归约前的输入形状</param>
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

        ''' <summary>逐元素取符号（-1 / 0 / 1）。</summary>
        Friend Function SignOf(t As Tensor) As Tensor
            Dim result(t.Length - 1) As Double
            Dim source As Double() = t.Data

            For i As Integer = 0 To source.Length - 1
                Dim v As Double = source(i)
                result(i) = If(v > 0.0, 1.0, If(v < 0.0, -1.0, 0.0))
            Next

            Return Tensor.Wrap(result, t.Shape)
        End Function

    End Module

End Namespace
