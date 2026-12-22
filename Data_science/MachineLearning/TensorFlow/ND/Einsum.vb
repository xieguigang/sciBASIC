' ---------------------------------------------------------------------------
'  ND/Einsum.vb
'
'  AlphaFold3 所需的通用 einsum（Double / FP64 版本）：
'    * 两操作数能化为 [Batch?, M, K] x [Batch?, K, N] 形式时走矩阵乘快速路径，
'      覆盖：
'        - TriangleMultiplication：ikc,jkc->ijc / kjc,kic->ijc
'        - Diffusion attention：...qhc,...khc->...hqk / ...hqk,...khc->...qhc
'        - MSAAttention 加权和：hqk,bkhc->bqhc
'        - OuterProductMean：abc,ade,cef->bdf（经成对收缩拆分）
'    * 其余模式走通用逐元素累加循环（支持省略号广播、任意秩与多操作数）
'    * 多操作数按"最小中间张量"启发式两两收缩
' ---------------------------------------------------------------------------

Imports std = System.Math

Namespace ND

    ''' <summary>通用 einsum（Double / FP64）。</summary>
    Public Module Einsum

        ''' <summary>
        ''' 执行 einsum：<c>einsum("ikc,jkc->ijc", a, b)</c>。
        ''' </summary>
        Public Function einsum(equation As String, ParamArray operands As Tensor()) As Tensor
            If operands Is Nothing OrElse operands.Length = 0 Then
                Throw New ArgumentException("einsum 至少需要一个操作数", NameOf(operands))
            End If

            Dim shapes As Integer()() = New Integer(operands.Length - 1)() {}
            Dim datas As Double()() = New Double(operands.Length - 1)() {}

            For i As Integer = 0 To operands.Length - 1
                If operands(i) Is Nothing Then
                    Throw New ArgumentNullException(NameOf(operands), $"第 {i} 个操作数为空")
                End If

                shapes(i) = operands(i).Shape
                datas(i) = operands(i).Data
            Next

            Dim plan As EinsumPlan = EinsumPlan.Parse(equation, shapes)
            Dim result As Double() = Execute(plan, datas)

            Return Tensor.Wrap(result, plan.TensorShape)
        End Function

        Private Function Execute(plan As EinsumPlan, operandsData As Double()()) As Double()
            If operandsData.Length = 1 Then
                Return ExecuteGeneric(plan, operandsData)
            End If

            If operandsData.Length = 2 Then
                Return ExecuteTwo(plan, operandsData(0), operandsData(1))
            End If

            ' 多操作数：按最小中间张量成对收缩
            Dim labels As New List(Of Integer())(plan.OperandLabels)
            Dim shapes As New List(Of Integer())(plan.OperandShapes)
            Dim datas As New List(Of Double())(operandsData)
            Dim outSet As New HashSet(Of Integer)(plan.OutputLabels)

            While labels.Count > 2
                Dim bestI As Integer = 0
                Dim bestJ As Integer = 1
                Dim bestLabels As Integer() = Nothing
                Dim bestSize As Long = Long.MaxValue

                For i As Integer = 0 To labels.Count - 2
                    For j As Integer = i + 1 To labels.Count - 1
                        Dim needed As New HashSet(Of Integer)(outSet)

                        For k As Integer = 0 To labels.Count - 1
                            If k <> i AndAlso k <> j Then
                                For Each label As Integer In labels(k)
                                    Call needed.Add(label)
                                Next
                            End If
                        Next

                        Dim outPair As New List(Of Integer)()

                        For Each label As Integer In labels(i)
                            If needed.Contains(label) AndAlso Not outPair.Contains(label) Then
                                Call outPair.Add(label)
                            End If
                        Next

                        For Each label As Integer In labels(j)
                            If needed.Contains(label) AndAlso Not outPair.Contains(label) Then
                                Call outPair.Add(label)
                            End If
                        Next

                        Dim pairLabels As Integer() = outPair.ToArray()
                        Dim pairSize As Long = 1

                        For Each label As Integer In pairLabels
                            pairSize *= plan.LabelDims(label)
                        Next

                        If pairSize < bestSize Then
                            bestSize = pairSize
                            bestI = i
                            bestJ = j
                            bestLabels = pairLabels
                        End If
                    Next
                Next

                Dim subPlan As EinsumPlan = EinsumPlan.Create(
                    New Integer()() {labels(bestI), labels(bestJ)},
                    New Integer()() {shapes(bestI), shapes(bestJ)},
                    bestLabels)

                Dim subData As Double() = ExecuteTwo(subPlan, datas(bestI), datas(bestJ))

                labels(bestI) = bestLabels
                shapes(bestI) = subPlan.OutputShape
                datas(bestI) = subData
                labels.RemoveAt(bestJ)
                shapes.RemoveAt(bestJ)
                datas.RemoveAt(bestJ)
            End While

            Dim finalPlan As EinsumPlan = EinsumPlan.Create(labels.ToArray(), shapes.ToArray(), plan.OutputLabels)
            Return ExecuteTwo(finalPlan, datas(0), datas(1))
        End Function

        Private Function ExecuteTwo(plan As EinsumPlan, dataA As Double(), dataB As Double()) As Double()
            If CanUseMatMul(plan) Then
                Return ExecuteMatMul(plan, dataA, dataB)
            End If

            Return ExecuteGeneric(plan, New Double()() {dataA, dataB})
        End Function

        Private Function CanUseMatMul(plan As EinsumPlan) As Boolean
            If plan.OperandLabels.Length <> 2 Then Return False

            Dim outLabels As Integer() = plan.OutputLabels

            If outLabels.Length = 0 Then Return False

            Dim labelsA As Integer() = plan.OperandLabels(0)
            Dim labelsB As Integer() = plan.OperandLabels(1)

            If labelsA.Length = 0 OrElse labelsB.Length = 0 Then Return False

            Dim inA As New HashSet(Of Integer)(labelsA)
            Dim inB As New HashSet(Of Integer)(labelsB)
            Dim inO As New HashSet(Of Integer)(outLabels)

            For Each label As Integer In inA
                If Not inB.Contains(label) AndAlso Not inO.Contains(label) Then Return False
            Next

            For Each label As Integer In inB
                If Not inA.Contains(label) AndAlso Not inO.Contains(label) Then Return False
            Next

            For Each label As Integer In inO
                If Not inA.Contains(label) AndAlso Not inB.Contains(label) Then Return False
            Next

            ' 广播缺席（size-1 与其他维度混合）时交给通用路径处理（stride=0）
            Dim shapeA As Integer() = plan.OperandShapes(0)
            Dim shapeB As Integer() = plan.OperandShapes(1)

            For d As Integer = 0 To labelsA.Length - 1
                If plan.LabelDims(labelsA(d)) <> shapeA(d) Then Return False
            Next

            For d As Integer = 0 To labelsB.Length - 1
                If plan.LabelDims(labelsB(d)) <> shapeB(d) Then Return False
            Next

            Return True
        End Function

        Private Function ExecuteMatMul(plan As EinsumPlan, dataA As Double(), dataB As Double()) As Double()
            Dim labelsA As Integer() = plan.OperandLabels(0)
            Dim labelsB As Integer() = plan.OperandLabels(1)
            Dim outLabels As Integer() = plan.OutputLabels
            Dim inA As New HashSet(Of Integer)(labelsA)
            Dim inB As New HashSet(Of Integer)(labelsB)
            Dim inO As New HashSet(Of Integer)(outLabels)
            Dim batchLabels As New List(Of Integer)()
            Dim mLabels As New List(Of Integer)()
            Dim nLabels As New List(Of Integer)()

            For Each label As Integer In outLabels
                If inA.Contains(label) AndAlso inB.Contains(label) Then
                    Call batchLabels.Add(label)
                ElseIf inA.Contains(label) Then
                    Call mLabels.Add(label)
                Else
                    Call nLabels.Add(label)
                End If
            Next

            Dim kLabels As New List(Of Integer)()

            For Each label As Integer In labelsA
                If Not inO.Contains(label) Then
                    Call kLabels.Add(label)
                End If
            Next

            Dim orderA As New List(Of Integer)()
            Call orderA.AddRange(batchLabels)
            Call orderA.AddRange(mLabels)
            Call orderA.AddRange(kLabels)

            Dim orderB As New List(Of Integer)()
            Call orderB.AddRange(batchLabels)
            Call orderB.AddRange(kLabels)
            Call orderB.AddRange(nLabels)

            If orderA.Count <> labelsA.Length OrElse orderB.Count <> labelsB.Length Then
                Throw New InvalidOperationException("einsum 矩阵乘快速路径的标签划分异常")
            End If

            Dim shapeA As Integer() = CType(plan.OperandShapes(0).Clone(), Integer())
            Dim shapeB As Integer() = CType(plan.OperandShapes(1).Clone(), Integer())
            Dim permA As Integer() = BuildPerm(orderA, labelsA)
            Dim permB As Integer() = BuildPerm(orderB, labelsB)

            If Not IsIdentityPerm(permA) Then
                Dim transposedA As Tensor = Ops.transpose(Tensor.Wrap(dataA, shapeA), permA)
                dataA = transposedA.Data
                shapeA = transposedA.Shape
            End If

            If Not IsIdentityPerm(permB) Then
                Dim transposedB As Tensor = Ops.transpose(Tensor.Wrap(dataB, shapeB), permB)
                dataB = transposedB.Data
                shapeB = transposedB.Shape
            End If

            Dim batchDim As Integer = ProductLabels(plan, batchLabels)
            Dim mDim As Integer = ProductLabels(plan, mLabels)
            Dim kDim As Integer = ProductLabels(plan, kLabels)
            Dim nDim As Integer = ProductLabels(plan, nLabels)

            If shapeA.Length <> orderA.Count OrElse dataA.Length <> batchDim * mDim * kDim Then
                Throw New InvalidOperationException(
                    $"einsum 左操作数形状与矩阵乘划分不一致：{NDShape.ShapeText(shapeA)}，期望 [{batchDim},{mDim},{kDim}]")
            End If

            If shapeB.Length <> orderB.Count OrElse dataB.Length <> batchDim * kDim * nDim Then
                Throw New InvalidOperationException(
                    $"einsum 右操作数形状与矩阵乘划分不一致：{NDShape.ShapeText(shapeB)}，期望 [{batchDim},{kDim},{nDim}]")
            End If

            Dim outSize As Integer = batchDim * mDim * nDim
            Dim dst(outSize - 1) As Double

            If batchDim = 1 Then
                Dim aMatrix As Tensor = Tensor.Wrap(dataA, mDim, kDim)
                Dim bMatrix As Tensor = Tensor.Wrap(dataB, kDim, nDim)
                Dim cMatrix As Tensor = Tensor.computeKernel.MatMul(aMatrix, bMatrix)
                Call Array.Copy(cMatrix.Data, dst, outSize)
            Else
                Dim aBlockSize As Integer = mDim * kDim
                Dim bBlockSize As Integer = kDim * nDim
                Dim cBlockSize As Integer = mDim * nDim

                For batch As Integer = 0 To batchDim - 1
                    Dim aBlock(aBlockSize - 1) As Double
                    Dim bBlock(bBlockSize - 1) As Double
                    Call Array.Copy(dataA, batch * aBlockSize, aBlock, 0, aBlockSize)
                    Call Array.Copy(dataB, batch * bBlockSize, bBlock, 0, bBlockSize)

                    Dim aMatrix As Tensor = Tensor.Wrap(aBlock, mDim, kDim)
                    Dim bMatrix As Tensor = Tensor.Wrap(bBlock, kDim, nDim)
                    Dim cMatrix As Tensor = Tensor.computeKernel.MatMul(aMatrix, bMatrix)

                    Call Array.Copy(cMatrix.Data, 0, dst, batch * cBlockSize, cBlockSize)
                Next
            End If

            Dim cPrimeLabels As New List(Of Integer)()
            Call cPrimeLabels.AddRange(batchLabels)
            Call cPrimeLabels.AddRange(mLabels)
            Call cPrimeLabels.AddRange(nLabels)

            If cPrimeLabels.Count = outLabels.Length AndAlso cPrimeLabels.SequenceEqual(outLabels) Then
                Return dst
            End If

            Dim cPrimeShape(cPrimeLabels.Count - 1) As Integer

            For i As Integer = 0 To cPrimeLabels.Count - 1
                cPrimeShape(i) = plan.LabelDims(cPrimeLabels(i))
            Next

            Dim permOut As Integer() = BuildPerm(outLabels, cPrimeLabels.ToArray())

            If IsIdentityPerm(permOut) Then
                Return dst
            End If

            Dim result As Tensor = Ops.transpose(Tensor.Wrap(dst, cPrimeShape), permOut)
            Return result.Data
        End Function

        ''' <summary>把源标签顺序映射到目标标签顺序：target(t) 对应源中的下标。</summary>
        Private Function BuildPerm(target As IList(Of Integer), source As Integer()) As Integer()
            Dim perm(target.Count - 1) As Integer

            For t As Integer = 0 To target.Count - 1
                Dim found As Integer = -1

                For s As Integer = 0 To source.Length - 1
                    If source(s) = target(t) Then
                        found = s
                        Exit For
                    End If
                Next

                If found < 0 Then
                    Throw New InvalidOperationException(
                        $"einsum 标签 '{EinsumPlan.LabelName(target(t))}' 在操作数中缺失")
                End If

                perm(t) = found
            Next

            Return perm
        End Function

        Private Function IsIdentityPerm(perm As Integer()) As Boolean
            For i As Integer = 0 To perm.Length - 1
                If perm(i) <> i Then Return False
            Next

            Return True
        End Function

        Private Function ProductLabels(plan As EinsumPlan, labels As IList(Of Integer)) As Integer
            Dim total As Long = 1

            For Each label As Integer In labels
                total *= plan.LabelDims(label)
            Next

            If total > Integer.MaxValue Then
                Throw New NotSupportedException($"einsum 批量维度乘积 {total} 超过容量上限")
            End If

            Return CInt(total)
        End Function

        Private Function ExecuteGeneric(plan As EinsumPlan, operandsData As Double()()) As Double()
            Dim outLabels As Integer() = plan.OutputLabels
            Dim outRank As Integer = outLabels.Length
            Dim outShape As Integer() = plan.OutputShape
            Dim outSet As New HashSet(Of Integer)(outLabels)
            Dim contractionSet As New SortedSet(Of Integer)()

            For Each labels As Integer() In plan.OperandLabels
                For Each label As Integer In labels
                    If Not outSet.Contains(label) Then Call contractionSet.Add(label)
                Next
            Next

            Dim contrLabels As Integer() = contractionSet.ToArray()
            Dim contrDims As Integer() = New Integer() {}

            If contrLabels.Length > 0 Then
                ReDim contrDims(contrLabels.Length - 1)

                For i As Integer = 0 To contrLabels.Length - 1
                    contrDims(i) = plan.LabelDims(contrLabels(i))
                Next
            End If

            Dim outSize As Integer = If(outRank = 0, 1, NDShape.Size(outShape))
            Dim contrSize As Long = 1

            For Each d As Integer In contrDims
                contrSize *= d
            Next

            Dim posMap As New Dictionary(Of Integer, Integer)()

            For i As Integer = 0 To outRank - 1
                posMap(outLabels(i)) = i
            Next

            For i As Integer = 0 To contrLabels.Length - 1
                posMap(contrLabels(i)) = outRank + i
            Next

            Dim totalRank As Integer = outRank + contrLabels.Length
            Dim combinedCoords As Integer() = New Integer() {}

            If totalRank > 0 Then
                ReDim combinedCoords(totalRank - 1)
            End If

            Dim opCount As Integer = operandsData.Length
            Dim opDimsCount(opCount - 1) As Integer
            Dim opPositions As Integer()() = New Integer(opCount - 1)() {}
            Dim opCoefs As Integer()() = New Integer(opCount - 1)() {}

            For k As Integer = 0 To opCount - 1
                Dim labels As Integer() = plan.OperandLabels(k)
                Dim shape As Integer() = plan.OperandShapes(k)
                Dim strides As Integer() = NDShape.Strides(shape)
                Dim positions(labels.Length - 1) As Integer
                Dim coefs(labels.Length - 1) As Integer

                For d As Integer = 0 To labels.Length - 1
                    Dim label As Integer = labels(d)
                    positions(d) = posMap(label)

                    Dim globalDim As Integer = plan.LabelDims(label)

                    If shape(d) = globalDim Then
                        coefs(d) = strides(d)
                    ElseIf shape(d) = 1 Then
                        coefs(d) = 0
                    Else
                        Throw New ArgumentException(
                            $"einsum 标签 '{EinsumPlan.LabelName(label)}' 的维度 {shape(d)} 与全局维度 {globalDim} 不兼容")
                    End If
                Next

                opDimsCount(k) = labels.Length
                opPositions(k) = positions
                opCoefs(k) = coefs
            Next

            Dim dst(outSize - 1) As Double

            For outIdx As Integer = 0 To outSize - 1
                If outRank > 0 Then
                    Dim rest As Integer = outIdx

                    For d As Integer = outRank - 1 To 0 Step -1
                        combinedCoords(d) = rest Mod outShape(d)
                        rest \= outShape(d)
                    Next
                End If

                For c As Integer = outRank To totalRank - 1
                    combinedCoords(c) = 0
                Next

                Dim acc As Double = 0.0

                For cIdx As Long = 0 To contrSize - 1
                    Dim product As Double = 1.0

                    For k As Integer = 0 To opCount - 1
                        Dim offset As Integer = 0
                        Dim positions As Integer() = opPositions(k)
                        Dim coefs As Integer() = opCoefs(k)

                        For d As Integer = 0 To positions.Length - 1
                            offset += combinedCoords(positions(d)) * coefs(d)
                        Next

                        product *= operandsData(k)(offset)
                    Next

                    acc += product

                    If cIdx <> contrSize - 1 AndAlso contrLabels.Length > 0 Then
                        For i As Integer = contrLabels.Length - 1 To 0 Step -1
                            Dim pos As Integer = outRank + i
                            combinedCoords(pos) += 1

                            If combinedCoords(pos) < contrDims(i) Then Exit For

                            combinedCoords(pos) = 0
                        Next
                    End If
                Next

                dst(outIdx) = acc
            Next

            Return dst
        End Function

    End Module

End Namespace
