' ---------------------------------------------------------------------------
'  ND/EinsumPlan.vb
'
'  通用 einsum 的解析与执行计划（被 Slim/Single 两个执行器共用）。
'  支持：
'    * 多操作数逗号分隔方程与 -> 输出（省略输出时按 NumPy 隐式规则生成）
'    * ... 省略号广播（右对齐，size-1 维度可广播）
'    * 大小写字母标签
'  限制：同一操作数内不允许重复标签（对角/迹），需要时可再扩展。
' ---------------------------------------------------------------------------

Imports std = System.Math

Namespace ND

    ''' <summary>einsum 下标解析中间结果。</summary>
    Friend NotInheritable Class EinsumSubscript
        Public Property HasEllipsis As Boolean
        Public Property ExplicitLabels As Integer()
    End Class

    ''' <summary>
    ''' einsum 执行计划：每个操作数的标签、各标签的统一维度、输出标签与输出形状。
    ''' </summary>
    Friend NotInheritable Class EinsumPlan

        Friend Const EllipsisBase As Integer = 10000

        Public Property Equation As String
        Public Property OperandLabels As Integer()()
        Public Property OperandShapes As Integer()()
        Public Property OutputLabels As Integer()
        Public Property LabelDims As Dictionary(Of Integer, Integer)
        Public Property OutputShape As Integer()

        Public ReadOnly Property OperandCount As Integer
            Get
                Return OperandLabels.Length
            End Get
        End Property

        ''' <summary>输出张量应使用的形状（纯标量输出用 {1} 表示）。</summary>
        Public ReadOnly Property TensorShape As Integer()
            Get
                If OutputShape Is Nothing OrElse OutputShape.Length = 0 Then
                    Return New Integer() {1}
                End If

                Return OutputShape
            End Get
        End Property

        ''' <summary>调试用标签名。</summary>
        Public Shared Function LabelName(id As Integer) As String
            If id >= EllipsisBase Then
                Return "..." & (id - EllipsisBase)
            End If

            Return ChrW(id)
        End Function

        ''' <summary>
        ''' 由标签数组与形状构造计划（二元收缩递归时也会调用）。
        ''' 同一标签在不同操作数上维度不一致时按 NumPy 广播规则（1 可被放大）统一。
        ''' </summary>
        Public Shared Function Create(operandLabels As Integer()(), operandShapes As Integer()(), outputLabels As Integer()) As EinsumPlan
            If operandLabels Is Nothing OrElse operandShapes Is Nothing Then
                Throw New ArgumentNullException(NameOf(operandLabels))
            End If

            If operandLabels.Length = 0 OrElse operandLabels.Length <> operandShapes.Length Then
                Throw New ArgumentException("einsum 的操作数标签与形状数量不一致")
            End If

            Dim dims As New Dictionary(Of Integer, Integer)()

            For i As Integer = 0 To operandLabels.Length - 1
                Dim labels As Integer() = operandLabels(i)
                Dim shape As Integer() = operandShapes(i)

                If labels.Length <> shape.Length Then
                    Throw New ArgumentException(
                        $"einsum 操作数 {i} 的标签数 {labels.Length} 与形状 {NDShape.ShapeText(shape)} 不一致")
                End If

                For d As Integer = 0 To labels.Length - 1
                    Dim label As Integer = labels(d)
                    Dim extent As Integer = shape(d)

                    If extent < 0 Then
                        Throw New ArgumentException($"einsum 操作数 {i} 的第 {d} 维为负：{extent}")
                    End If

                    Dim existing As Integer

                    If dims.TryGetValue(label, existing) Then
                        If existing = extent Then
                            ' 一致
                        ElseIf existing = 1 Then
                            dims(label) = extent
                        ElseIf extent = 1 Then
                            ' 保持 existing（广播）
                        Else
                            Throw New ArgumentException(
                                $"einsum 标签 '{LabelName(label)}' 的维度不一致：{existing} vs {extent}")
                        End If
                    Else
                        dims(label) = extent
                    End If
                Next
            Next

            Dim seenOutput As New HashSet(Of Integer)()

            For Each label As Integer In outputLabels
                If Not dims.ContainsKey(label) Then
                    Throw New ArgumentException($"einsum 输出标签 '{LabelName(label)}' 未出现在任何输入中")
                End If

                If Not seenOutput.Add(label) Then
                    Throw New ArgumentException($"einsum 输出标签 '{LabelName(label)}' 重复")
                End If
            Next

            Dim outShape(outputLabels.Length - 1) As Integer

            For i As Integer = 0 To outputLabels.Length - 1
                outShape(i) = dims(outputLabels(i))
            Next

            Return New EinsumPlan With {
                .OperandLabels = operandLabels,
                .OperandShapes = operandShapes,
                .OutputLabels = If(outputLabels Is Nothing, New Integer() {}, outputLabels),
                .LabelDims = dims,
                .OutputShape = outShape
            }
        End Function

        ''' <summary>解析方程文本 + 操作数形状，返回执行计划。</summary>
        Public Shared Function Parse(equation As String, operandShapes As Integer()()) As EinsumPlan
            If String.IsNullOrWhiteSpace(equation) Then
                Throw New ArgumentException("einsum 方程不能为空", NameOf(equation))
            End If

            If operandShapes Is Nothing OrElse operandShapes.Length = 0 Then
                Throw new ArgumentException("einsum 至少需要一个操作数", NameOf(operandShapes))
            End If

            Dim cleaned As String = equation.Replace(" ", "").Replace(ControlChars.Tab, "")
            Dim arrow As Integer = cleaned.IndexOf("->", StringComparison.Ordinal)
            Dim leftPart As String
            Dim rightPart As String = Nothing

            If arrow >= 0 Then
                leftPart = cleaned.Substring(0, arrow)
                rightPart = cleaned.Substring(arrow + 2)
            Else
                leftPart = cleaned
            End If

            Dim pieces As String() = leftPart.Split(","c)

            If pieces.Length <> operandShapes.Length Then
                Throw New ArgumentException(
                    $"einsum 方程序的项数 {pieces.Length} 与操作数个数 {operandShapes.Length} 不一致（'{equation}'）")
            End If

            Dim parsed(pieces.Length - 1) As EinsumSubscript
            Dim maxEllipsis As Integer = 0

            For i As Integer = 0 To pieces.Length - 1
                Dim rank As Integer = If(operandShapes(i) Is Nothing, 0, operandShapes(i).Length)
                parsed(i) = ParseSubscript(pieces(i), rank)

                Dim ellipsisDims As Integer = If(parsed(i).HasEllipsis, rank - parsed(i).ExplicitLabels.Length, 0)

                If ellipsisDims > maxEllipsis Then maxEllipsis = ellipsisDims
            Next

            Dim operandLabels As Integer()() = New Integer(pieces.Length - 1)() {}

            For i As Integer = 0 To pieces.Length - 1
                Dim list As New List(Of Integer)()
                Dim info As EinsumSubscript = parsed(i)

                If info.HasEllipsis Then
                    Dim ellipsisDims As Integer = operandShapes(i).Length - info.ExplicitLabels.Length
                    Dim startLabel As Integer = maxEllipsis - ellipsisDims

                    For k As Integer = startLabel To maxEllipsis - 1
                        list.Add(EllipsisBase + k)
                    Next
                End If

                list.AddRange(info.ExplicitLabels)
                operandLabels(i) = list.ToArray()
            Next

            Dim outputLabels As Integer()

            If rightPart IsNot Nothing Then
                outputLabels = ParseOutput(rightPart, maxEllipsis)
            Else
                outputLabels = ImplicitOutput(operandLabels, maxEllipsis)
            End If

            Dim plan As EinsumPlan = Create(operandLabels, operandShapes, outputLabels)
            plan.Equation = equation
            Return plan
        End Function

        Private Shared Function ParseSubscript(text As String, operandRank As Integer) As EinsumSubscript
            Dim labels As New List(Of Integer)()
            Dim hasEllipsis As Boolean = False
            Dim i As Integer = 0

            While i < text.Length
                Dim ch As Char = text(i)

                If ch = "."c Then
                    If i + 2 >= text.Length OrElse text(i + 1) <> "."c OrElse text(i + 2) <> "."c Then
                        Throw New ArgumentException($"einsum 下标 '{text}' 中存在非法点号，省略号必须写成 '...'")
                    End If

                    If hasEllipsis Then
                        Throw New ArgumentException($"einsum 下标 '{text}' 中只能出现一个省略号")
                    End If

                    hasEllipsis = True
                    i += 3
                ElseIf (ch >= "a"c AndAlso ch <= "z"c) OrElse (ch >= "A"c AndAlso ch <= "Z"c) Then
                    Dim code As Integer = AscW(ch)

                    If labels.Contains(code) Then
                        Throw New ArgumentException(
                            $"einsum 下标 '{text}' 中标签 '{ch}' 重复（暂不支持同一操作数内的对角/迹）")
                    End If

                    labels.Add(code)
                    i += 1
                Else
                    Throw New ArgumentException($"einsum 下标 '{text}' 中包含非法字符 '{ch}'")
                End If
            End While

            Dim ellipsisDims As Integer = operandRank - labels.Count

            If ellipsisDims < 0 Then
                Throw New ArgumentException(
                    $"einsum 下标 '{text}' 有 {labels.Count} 个标签，但操作数只有 {operandRank} 维")
            End If

            If Not hasEllipsis AndAlso ellipsisDims <> 0 Then
                Throw New ArgumentException(
                    $"einsum 下标 '{text}' 不含省略号，但操作数有 {operandRank} 维（显式标签 {labels.Count} 个）")
            End If

            Return New EinsumSubscript With {
                .HasEllipsis = hasEllipsis,
                .ExplicitLabels = labels.ToArray()
            }
        End Function

        Private Shared Function ParseOutput(text As String, maxEllipsis As Integer) As Integer()
            Dim result As New List(Of Integer)()
            Dim seen As New HashSet(Of Integer)()
            Dim hasEllipsis As Boolean = False
            Dim i As Integer = 0

            While i < text.Length
                Dim ch As Char = text(i)

                If ch = "."c Then
                    If i + 2 >= text.Length OrElse text(i + 1) <> "."c OrElse text(i + 2) <> "."c Then
                        Throw New ArgumentException($"einsum 输出下标 '{text}' 中存在非法点号")
                    End If

                    If hasEllipsis Then Throw New ArgumentException($"einsum 输出下标 '{text}' 中只能出现一个省略号")
                    If maxEllipsis = 0 Then Throw New ArgumentException("einsum 输出包含 '...'，但输入中没有省略号维度")

                    hasEllipsis = True

                    For k As Integer = 0 To maxEllipsis - 1
                        Dim ellipsisLabel As Integer = EllipsisBase + k
                        If Not seen.Add(ellipsisLabel) Then
                            Throw New ArgumentException("einsum 输出标签重复")
                        End If

                        result.Add(ellipsisLabel)
                    Next

                    i += 3
                ElseIf (ch >= "a"c AndAlso ch <= "z"c) OrElse (ch >= "A"c AndAlso ch <= "Z"c) Then
                    Dim code As Integer = AscW(ch)

                    If Not seen.Add(code) Then
                        Throw New ArgumentException($"einsum 输出下标 '{text}' 中标签 '{ch}' 重复")
                    End If

                    result.Add(code)
                    i += 1
                Else
                    Throw New ArgumentException($"einsum 输出下标 '{text}' 中包含非法字符 '{ch}'")
                End If
            End While

            Return result.ToArray()
        End Function

        Private Shared Function ImplicitOutput(operandLabels As Integer()(), maxEllipsis As Integer) As Integer()
            Dim counts As New Dictionary(Of Integer, Integer)()

            For Each labels As Integer() In operandLabels
                For Each label As Integer In labels
                    Dim c As Integer = 0
                    counts.TryGetValue(label, c)
                    counts(label) = c + 1
                Next
            Next

            Dim result As New List(Of Integer)()

            If maxEllipsis > 0 Then
                For k As Integer = 0 To maxEllipsis - 1
                    result.Add(EllipsisBase + k)
                Next
            End If

            Dim once As New List(Of Integer)()

            For Each item As KeyValuePair(Of Integer, Integer) In counts
                If item.Key < EllipsisBase AndAlso item.Value = 1 Then
                    once.Add(item.Key)
                End If
            Next

            once.Sort()
            result.AddRange(once)
            Return result.ToArray()
        End Function

    End Class

End Namespace
