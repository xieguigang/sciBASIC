' ---------------------------------------------------------------------------
'  ND/NDShape.vb
'
'  AlphaFold3 移植运行时（A 层）的形状规划工具：
'    * 行主序（C 顺序）步长；与 Tensor / TensorF 的底层存储一致
'    * 通用 NumPy 式广播（支持任意秩与 size-1 维度广播）
'    * 轴归一化与形状校验
'
'  注意：Tensor.Item(indexes) 的私有 Get1DInd 按"第一维变化最快"计算，
'  与底层行主序存储不一致；因此本命名空间统一按行主序步长直接访问 Data 数组。
' ---------------------------------------------------------------------------

Imports std = System.Math

Namespace ND

    ''' <summary>
    ''' 高维运行时共用的形状/步长/广播工具。
    ''' </summary>
    Public Module NDShape

        ''' <summary>形状的元素总数（64 位累乘并校验 32 位容量上限）。</summary>
        Public Function Size(shape As Integer()) As Integer
            Dim total As Long = 1

            If shape IsNot Nothing Then
                For Each n As Integer In shape
                    If n < 0 Then
                        Throw New ArgumentException($"形状中存在负数维度：{n}", NameOf(shape))
                    End If

                    total *= n

                    If total > Integer.MaxValue Then
                        Throw New NotSupportedException(
                            $"形状 [{ShapeText(shape)}] 共 {total} 个元素，超过容量上限 {Integer.MaxValue}")
                    End If
                Next
            End If

            Return CInt(total)
        End Function

        ''' <summary>行主序步长：最后一维步长为 1，越靠前的维度步长越大。</summary>
        Public Function Strides(shape As Integer()) As Integer()
            Dim rank As Integer = If(shape Is Nothing, 0, shape.Length)

            If rank = 0 Then
                Return New Integer() {}
            End If

            Dim result(rank - 1) As Integer
            Dim stride As Integer = 1

            For d As Integer = rank - 1 To 0 Step -1
                result(d) = stride
                stride *= shape(d)
            Next

            Return result
        End Function

        ''' <summary>把负轴（-1 表示最后一维）归一化到 [0, rank)。</summary>
        Public Function NormalizeAxis(axis As Integer, rank As Integer) As Integer
            Dim a As Integer = If(axis < 0, axis + rank, axis)

            If a < 0 OrElse a >= rank Then
                Throw New ArgumentOutOfRangeException(
                    NameOf(axis),
                    $"轴 {axis} 超出维度数 {rank} 的范围（有效范围 [-{rank}, {rank - 1}]）")
            End If

            Return a
        End Function

        ''' <summary>
        ''' 归一化可插入轴的轴下标（允许取 rank，例如 <c>expand_dims</c> / <c>stack</c>）。
        ''' </summary>
        Public Function NormalizeInsertAxis(axis As Integer, rank As Integer) As Integer
            Dim a As Integer = If(axis < 0, axis + rank + 1, axis)

            If a < 0 OrElse a > rank Then
                Throw New ArgumentOutOfRangeException(
                    NameOf(axis),
                    $"插入轴 {axis} 超出维度数 {rank} 的范围（有效范围 [-{rank + 1}, {rank}]）")
            End If

            Return a
        End Function

        ''' <summary>计算多个形状广播后的结果形状（右对齐，逐维取最大）。</summary>
        Public Function BroadcastShapes(shapes As IEnumerable(Of Integer())) As Integer()
            If shapes Is Nothing Then
                Throw New ArgumentNullException(NameOf(shapes))
            End If

            Dim list As New List(Of Integer())()
            Dim rank As Integer = 0

            For Each s As Integer() In shapes
                If s IsNot Nothing Then
                    list.Add(s)
                    If s.Length > rank Then rank = s.Length
                End If
            Next

            If list.Count = 0 Then
                Return New Integer() {}
            End If

            Dim result(rank - 1) As Integer

            For i As Integer = 0 To rank - 1
                Dim extent As Integer = 1

                For Each s As Integer() In list
                    Dim v As Integer = AxisAt(s, i, rank)

                    If v <> extent AndAlso v <> 1 AndAlso extent <> 1 Then
                        Throw New ArgumentException(
                            $"张量形状 {ShapeText(s)} 无法参与广播：轴 {i} 上已有维度 {extent}，遇到 {v}")
                    End If

                    If v > extent Then extent = v
                Next

                result(i) = extent
            Next

            Return result
        End Function

        ''' <summary>计算两个形状广播后的结果形状。</summary>
        Public Function BroadcastShape(a As Integer(), b As Integer()) As Integer()
            Return BroadcastShapes(New Integer()() {a, b})
        End Function

        Private Function AxisAt(shape As Integer(), index As Integer, rank As Integer) As Integer
            Dim offset As Integer = rank - shape.Length

            If index < offset Then
                Return 1
            End If

            Return shape(index - offset)
        End Function

        ''' <summary>
        ''' 把源形状的步长映射到目标（广播后）形状：
        ''' 被广播维度（源维度为 1 或缺失）步长取 0，因此同一坐标数组可以直接
        ''' 与目标形状的坐标做点积得到源数组的偏移。
        ''' </summary>
        Public Function BroadcastStrides(sourceShape As Integer(), targetShape As Integer()) As Integer()
            If targetShape Is Nothing Then
                Throw New ArgumentNullException(NameOf(targetShape))
            End If

            If sourceShape Is Nothing Then
                sourceShape = New Integer() {}
            End If

            If sourceShape.Length > targetShape.Length Then
                Throw New ArgumentException(
                    $"无法把更高秩的形状 {ShapeText(sourceShape)} 广播到 {ShapeText(targetShape)}")
            End If

            Dim offset As Integer = targetShape.Length - sourceShape.Length
            Dim srcStrides As Integer() = Strides(sourceShape)
            Dim result(targetShape.Length - 1) As Integer

            If targetShape.Length = 0 Then
                Return result
            End If

            For d As Integer = 0 To targetShape.Length - 1
                Dim srcAxis As Integer = d - offset

                If srcAxis < 0 Then
                    result(d) = 0
                Else
                    Dim srcDim As Integer = sourceShape(srcAxis)
                    Dim dstDim As Integer = targetShape(d)

                    If srcDim = dstDim Then
                        result(d) = srcStrides(srcAxis)
                    ElseIf srcDim = 1 Then
                        result(d) = 0
                    Else
                        Throw New ArgumentException(
                            $"形状 {ShapeText(sourceShape)} 的第 {srcAxis} 维（{srcDim}）无法广播到 {dstDim}")
                    End If
                End If
            Next

            Return result
        End Function

        ''' <summary>两个形状是否完全相同。</summary>
        Public Function ShapeEquals(a As Integer(), b As Integer()) As Boolean
            If a Is Nothing OrElse b Is Nothing Then
                Return a Is b
            End If

            If a.Length <> b.Length Then
                Return False
            End If

            For i As Integer = 0 To a.Length - 1
                If a(i) <> b(i) Then Return False
            Next

            Return True
        End Function

        ''' <summary>形状的文本表示：[d0, d1, ...]。</summary>
        Public Function ShapeText(shape As Integer()) As String
            If shape Is Nothing Then Return "<null>"
            Return "[" & String.Join(", ", shape) & "]"
        End Function

        ''' <summary>从 start 到 endExclusive（不含）的维度乘积。</summary>
        Public Function ProductFrom(shape As Integer(), start As Integer, endExclusive As Integer) As Integer
            Dim total As Long = 1

            For i As Integer = start To endExclusive - 1
                total *= shape(i)
            Next

            Return CInt(total)
        End Function

        ''' <summary>按数值下标的通用整数转换：用于把存储为浮点的索引张量转成 Integer()。</summary>
        Public Function ToIndices(values As Double()) As Integer()
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))

            Dim result(values.Length - 1) As Integer

            For i As Integer = 0 To values.Length - 1
                Dim v As Double = values(i)

                If Double.IsNaN(v) OrElse Double.IsInfinity(v) Then
                    Throw New ArgumentException($"索引中出现非有限值：{v}", NameOf(values))
                End If

                result(i) = CInt(std.Round(v))
            Next

            Return result
        End Function

        ''' <summary>单精度版本：把存储为单精度的索引张量转成 Integer()。</summary>
        Public Function ToIndices(values As Single()) As Integer()
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))

            Dim result(values.Length - 1) As Integer

            For i As Integer = 0 To values.Length - 1
                Dim v As Double = CDbl(values(i))

                If Double.IsNaN(v) OrElse Double.IsInfinity(v) Then
                    Throw New ArgumentException($"索引中出现非有限值：{v}", NameOf(values))
                End If

                result(i) = CInt(std.Round(v))
            Next

            Return result
        End Function

    End Module

End Namespace
