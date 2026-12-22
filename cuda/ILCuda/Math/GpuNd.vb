' ---------------------------------------------------------------------------
'  Math/GpuNd.vb
'
'  高维张量索引内核封装：
'    transpose(perm)、pad(常量)、take(沿轴，indices 任意形状)、
'    take_along_axis、gather_flat、scatter_set2d、scatter_add_flat
'  支持 FP32 / FP64 / 16 位原始数据（BFloat16 的 transpose 等纯搬运算子）。
'  内核：Kernels\ai_accel.cu 的 ilcuda*Nd* / ilcudaTake* / ilcuda*Scatter*。
' ---------------------------------------------------------------------------

Imports Microsoft.VisualBasic.Computing.ILCuda.Precision
Imports Microsoft.VisualBasic.Computing.ILCuda.Runtime

Namespace Math

    ''' <summary>高维 gather / scatter / pad / transpose（GPU + CPU 参考）。</summary>
    Public Module GpuNd

#Region "形状工具"

        Public Function ShapeSize(shape As Integer()) As Integer
            Dim total As Long = 1

            For Each n As Integer In shape
                If n < 0 Then Throw New ArgumentException($"形状中存在负维度：{n}", NameOf(shape))
                total *= n
            Next

            If total > Integer.MaxValue Then Throw New NotSupportedException("形状元素数超过 Int32 上限")
            Return CInt(total)
        End Function

        Public Function StridesOf(shape As Integer()) As Integer()
            Dim strides(shape.Length - 1) As Integer
            Dim stepVal As Integer = 1

            For d As Integer = shape.Length - 1 To 0 Step -1
                strides(d) = stepVal
                stepVal *= shape(d)
            Next

            Return strides
        End Function

        Private Function NormalizeAxis(axis As Integer, rank As Integer) As Integer
            Dim a As Integer = If(axis < 0, axis + rank, axis)
            If a < 0 OrElse a >= rank Then Throw New ArgumentOutOfRangeException(NameOf(axis))
            Return a
        End Function

#End Region

#Region "Transpose"

        ''' <summary>高维转置（FP32）。</summary>
        Public Function Transpose(engine As CudaEngine, src As Single(), shape As Integer(), perm As Integer()) As Single()
            ValidateTranspose(src.Length, shape, perm)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.TransposeNdF32) Then
                Return TransposeCpu(src, shape, perm)
            End If

            Dim outShape As Integer() = PermutedShape(shape, perm)
            Dim meta As Integer() = BuildTransposeMeta(shape, perm, outShape)

            Using ds As New DeviceBuffer(Of Single)(src.Length),
                  dout As New DeviceBuffer(Of Single)(ShapeSize(outShape)),
                  dm As New DeviceBuffer(Of Integer)(meta.Length)

                ds.Write(src)
                dm.Write(meta)

                engine.GetKernel(KernelNames.TransposeNdF32).Launch1D(
                    ShapeSize(outShape), 256, 0, ds, dout, dm, ShapeSize(outShape))

                Return dout.Read()
            End Using
        End Function

        ''' <summary>高维转置（FP64）。</summary>
        Public Function Transpose(engine As CudaEngine, src As Double(), shape As Integer(), perm As Integer()) As Double()
            ValidateTranspose(src.Length, shape, perm)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.TransposeNdF64) Then
                Return TransposeCpu(src, shape, perm)
            End If

            Dim outShape As Integer() = PermutedShape(shape, perm)
            Dim meta As Integer() = BuildTransposeMeta(shape, perm, outShape)

            Using ds As New DeviceBuffer(Of Double)(src.Length),
                  dout As New DeviceBuffer(Of Double)(ShapeSize(outShape)),
                  dm As New DeviceBuffer(Of Integer)(meta.Length)

                ds.Write(src)
                dm.Write(meta)

                engine.GetKernel(KernelNames.TransposeNdF64).Launch1D(
                    ShapeSize(outShape), 256, 0, ds, dout, dm, ShapeSize(outShape))

                Return dout.Read()
            End Using
        End Function

        ''' <summary>高维转置（BF16，按 16 位原始位模式搬运）。</summary>
        Public Function Transpose(engine As CudaEngine, src As BFloat16(), shape As Integer(), perm As Integer()) As BFloat16()
            ValidateTranspose(src.Length, shape, perm)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.TransposeNdU16) Then
                Return TransposeCpu(src, shape, perm)
            End If

            Dim outShape As Integer() = PermutedShape(shape, perm)
            Dim meta As Integer() = BuildTransposeMeta(shape, perm, outShape)

            Using ds As New DeviceBuffer(Of BFloat16)(src.Length),
                  dout As New DeviceBuffer(Of BFloat16)(ShapeSize(outShape)),
                  dm As New DeviceBuffer(Of Integer)(meta.Length)

                ds.Write(src)
                dm.Write(meta)

                engine.GetKernel(KernelNames.TransposeNdU16).Launch1D(
                    ShapeSize(outShape), 256, 0, ds, dout, dm, ShapeSize(outShape))

                Return dout.Read()
            End Using
        End Function

        ' ---- CPU 参考 ----

        Public Function TransposeCpu(Of T)(src As T(), shape As Integer(), perm As Integer()) As T()
            Dim outShape As Integer() = PermutedShape(shape, perm)
            Dim total As Integer = ShapeSize(outShape)
            Dim dst(total - 1) As T
            Dim srcStrides As Integer() = StridesOf(shape)
            Dim stepStrides(perm.Length - 1) As Integer

            For d As Integer = 0 To perm.Length - 1
                stepStrides(d) = srcStrides(perm(d))
            Next

            Dim coords(perm.Length - 1) As Integer
            Dim off As Integer = 0

            For i As Integer = 0 To total - 1
                dst(i) = src(off)

                For d As Integer = perm.Length - 1 To 0 Step -1
                    coords(d) += 1
                    off += stepStrides(d)

                    If coords(d) < outShape(d) Then Exit For

                    coords(d) = 0
                    off -= outShape(d) * stepStrides(d)
                Next
            Next

            Return dst
        End Function

        Private Function PermutedShape(shape As Integer(), perm As Integer()) As Integer()
            Dim outShape(perm.Length - 1) As Integer

            For d As Integer = 0 To perm.Length - 1
                outShape(d) = shape(NormalizeAxis(perm(d), shape.Length))
            Next

            Return outShape
        End Function

        Private Sub ValidateTranspose(count As Integer, shape As Integer(), perm As Integer())
            If shape Is Nothing OrElse perm Is Nothing Then Throw New ArgumentNullException("shape / perm")
            If shape.Length = 0 OrElse shape.Length > 8 Then Throw New ArgumentException("rank 必须为 1..8")
            If perm.Length <> shape.Length Then Throw New ArgumentException("perm 长度必须等于 rank")
            If count <> ShapeSize(shape) Then Throw New ArgumentException("src 长度与 shape 不一致")

            Dim seen(shape.Length - 1) As Boolean

            For d As Integer = 0 To perm.Length - 1
                Dim a As Integer = NormalizeAxis(perm(d), shape.Length)
                If seen(a) Then Throw New ArgumentException("perm 中存在重复轴")
                seen(a) = True
            Next
        End Sub

        Private Function BuildTransposeMeta(shape As Integer(), perm As Integer(), outShape As Integer()) As Integer()
            Dim rank As Integer = shape.Length
            Dim srcStrides As Integer() = StridesOf(shape)
            Dim meta(1 + 2 * rank - 1) As Integer
            meta(0) = rank

            For d As Integer = 0 To rank - 1
                meta(1 + d) = outShape(d)
                meta(1 + rank + d) = srcStrides(NormalizeAxis(perm(d), rank))
            Next

            Return meta
        End Function

#End Region

#Region "Pad"

        ''' <summary>高维常量填充（FP32）。</summary>
        Public Function Pad(engine As CudaEngine, src As Single(), shape As Integer(),
                            before As Integer(), after As Integer(), Optional value As Single = 0.0F) As Single()
            ValidatePad(src.Length, shape, before, after)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.PadNdF32) Then
                Return PadCpu(src, shape, before, after, value)
            End If

            Dim rank As Integer = shape.Length
            Dim outShape(rank - 1) As Integer
            Dim totalOut As Integer = 1

            For d As Integer = 0 To rank - 1
                outShape(d) = shape(d) + before(d) + after(d)
                totalOut *= outShape(d)
            Next

            Dim meta As Integer() = BuildPadMeta(shape, before, outShape)

            Using ds As New DeviceBuffer(Of Single)(src.Length),
                  dout As New DeviceBuffer(Of Single)(totalOut),
                  dm As New DeviceBuffer(Of Integer)(meta.Length)

                ds.Write(src)
                dm.Write(meta)

                engine.GetKernel(KernelNames.PadNdF32).Launch1D(
                    totalOut, 256, 0, ds, dout, dm, totalOut, value)

                Return dout.Read()
            End Using
        End Function

        ''' <summary>高维常量填充（FP64）。</summary>
        Public Function Pad(engine As CudaEngine, src As Double(), shape As Integer(),
                            before As Integer(), after As Integer(), Optional value As Double = 0.0) As Double()
            ValidatePad(src.Length, shape, before, after)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.PadNdF64) Then
                Return PadCpu(src, shape, before, after, value)
            End If

            Dim rank As Integer = shape.Length
            Dim outShape(rank - 1) As Integer
            Dim totalOut As Integer = 1

            For d As Integer = 0 To rank - 1
                outShape(d) = shape(d) + before(d) + after(d)
                totalOut *= outShape(d)
            Next

            Dim meta As Integer() = BuildPadMeta(shape, before, outShape)

            Using ds As New DeviceBuffer(Of Double)(src.Length),
                  dout As New DeviceBuffer(Of Double)(totalOut),
                  dm As New DeviceBuffer(Of Integer)(meta.Length)

                ds.Write(src)
                dm.Write(meta)

                engine.GetKernel(KernelNames.PadNdF64).Launch1D(
                    totalOut, 256, 0, ds, dout, dm, totalOut, value)

                Return dout.Read()
            End Using
        End Function

        Public Function PadCpu(Of T)(src As T(), shape As Integer(), before As Integer(), after As Integer(), fill As T) As T()
            Dim rank As Integer = shape.Length
            Dim outShape(rank - 1) As Integer
            Dim totalOut As Integer = 1

            For d As Integer = 0 To rank - 1
                outShape(d) = shape(d) + before(d) + after(d)
                totalOut *= outShape(d)
            Next

            Dim dst(totalOut - 1) As T
            Dim srcStrides As Integer() = StridesOf(shape)
            Dim coords(rank - 1) As Integer

            For i As Integer = 0 To totalOut - 1
                Dim inside As Boolean = True
                Dim srcOff As Integer = 0

                For d As Integer = 0 To rank - 1
                    Dim c As Integer = coords(d) - before(d)

                    If c < 0 OrElse c >= shape(d) Then
                        inside = False
                        Exit For
                    End If

                    srcOff += c * srcStrides(d)
                Next

                If inside Then dst(i) = src(srcOff) Else dst(i) = fill

                If i <> totalOut - 1 Then
                    For d As Integer = rank - 1 To 0 Step -1
                        coords(d) += 1
                        If coords(d) < outShape(d) Then Exit For
                        coords(d) = 0
                    Next
                End If
            Next

            Return dst
        End Function

        Private Sub ValidatePad(count As Integer, shape As Integer(), before As Integer(), after As Integer())
            If shape Is Nothing OrElse before Is Nothing OrElse after Is Nothing Then
                Throw New ArgumentNullException("shape / before / after")
            End If
            If shape.Length = 0 OrElse shape.Length > 8 Then Throw New ArgumentException("rank 必须为 1..8")
            If before.Length <> shape.Length OrElse after.Length <> shape.Length Then
                Throw New ArgumentException("before / after 长度必须等于 rank")
            End If
            If count <> ShapeSize(shape) Then Throw New ArgumentException("src 长度与 shape 不一致")

            For Each v As Integer In before
                If v < 0 Then Throw New ArgumentOutOfRangeException(NameOf(before))
            Next

            For Each v As Integer In after
                If v < 0 Then Throw New ArgumentOutOfRangeException(NameOf(after))
            Next
        End Sub

        Private Function BuildPadMeta(shape As Integer(), before As Integer(), outShape As Integer()) As Integer()
            Dim rank As Integer = shape.Length
            Dim srcStrides As Integer() = StridesOf(shape)
            Dim meta(1 + 4 * rank - 1) As Integer
            meta(0) = rank

            For d As Integer = 0 To rank - 1
                meta(1 + d) = outShape(d)
                meta(1 + rank + d) = shape(d)
                meta(1 + 2 * rank + d) = before(d)
                meta(1 + 3 * rank + d) = srcStrides(d)
            Next

            Return meta
        End Function

#End Region

#Region "Take / TakeAlongAxis / Gather"

        ''' <summary>沿指定轴 take（FP32，indices 形状任意）。</summary>
        Public Function Take(engine As CudaEngine, src As Single(), shape As Integer(),
                             indices As Integer(), indicesShape As Integer(), axis As Integer) As Single()
            Dim axisOut As Integer = 0
            Dim outShape As Integer() = ValidateTake(src.Length, shape, indices, indicesShape, axis, axisOut)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.TakeAxisF32) Then
                Return TakeCpu(src, shape, indices, indicesShape, axis)
            End If

            Dim outerCount As Integer = ProductFrom(shape, 0, axisOut)
            Dim innerCount As Integer = ProductFrom(shape, axisOut + 1, shape.Length)
            Dim totalOut As Integer = ShapeSize(outShape)

            Using ds As New DeviceBuffer(Of Single)(src.Length),
                  di As New DeviceBuffer(Of Integer)(indices.Length),
                  dout As New DeviceBuffer(Of Single)(totalOut)

                ds.Write(src)
                di.Write(indices)

                engine.GetKernel(KernelNames.TakeAxisF32).Launch1D(
                    totalOut, 256, 0, ds, di, dout, outerCount, shape(axisOut), indices.Length, innerCount)

                Return dout.Read()
            End Using
        End Function

        ''' <summary>沿指定轴 take（BF16，16 位搬运）。</summary>
        Public Function Take(engine As CudaEngine, src As BFloat16(), shape As Integer(),
                             indices As Integer(), indicesShape As Integer(), axis As Integer) As BFloat16()
            Dim axisOut As Integer = 0
            Dim outShape As Integer() = ValidateTake(src.Length, shape, indices, indicesShape, axis, axisOut)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.TakeAxisU16) Then
                Return TakeCpu(src, shape, indices, indicesShape, axis)
            End If

            Dim outerCount As Integer = ProductFrom(shape, 0, axisOut)
            Dim innerCount As Integer = ProductFrom(shape, axisOut + 1, shape.Length)
            Dim totalOut As Integer = ShapeSize(outShape)

            Using ds As New DeviceBuffer(Of BFloat16)(src.Length),
                  di As New DeviceBuffer(Of Integer)(indices.Length),
                  dout As New DeviceBuffer(Of BFloat16)(totalOut)

                ds.Write(src)
                di.Write(indices)

                engine.GetKernel(KernelNames.TakeAxisU16).Launch1D(
                    totalOut, 256, 0, ds, di, dout, outerCount, shape(axisOut), indices.Length, innerCount)

                Return dout.Read()
            End Using
        End Function

        ''' <summary>沿指定轴 take（FP32，一维 indices）。</summary>
        Public Function Take(engine As CudaEngine, src As Single(), shape As Integer(),
                             indices As Integer(), axis As Integer) As Single()
            Return Take(engine, src, shape, indices, New Integer() {indices.Length}, axis)
        End Function

        ''' <summary>沿指定轴 take（BF16，一维 indices）。</summary>
        Public Function Take(engine As CudaEngine, src As BFloat16(), shape As Integer(),
                             indices As Integer(), axis As Integer) As BFloat16()
            Return Take(engine, src, shape, indices, New Integer() {indices.Length}, axis)
        End Function

        Public Function TakeCpu(Of T)(src As T(), shape As Integer(),
                                      indices As Integer(), indicesShape As Integer(), axis As Integer) As T()
            Dim axisOut As Integer = 0
            Dim outShape As Integer() = ValidateTake(src.Length, shape, indices, indicesShape, axis, axisOut)
            Dim outerCount As Integer = ProductFrom(shape, 0, axisOut)
            Dim innerCount As Integer = ProductFrom(shape, axisOut + 1, shape.Length)
            Dim outTotal As Integer = ShapeSize(outShape)
            Dim dst(outTotal - 1) As T
            Dim axisLen As Integer = shape(axisOut)
            Dim dstOffset As Integer = 0

            For outer As Integer = 0 To outerCount - 1
                For k As Integer = 0 To indices.Length - 1
                    Dim iv As Integer = indices(k)
                    If iv < 0 Then iv += axisLen

                    If iv >= 0 AndAlso iv < axisLen Then
                        Dim srcBase As Integer = (outer * axisLen + iv) * innerCount

                        For j As Integer = 0 To innerCount - 1
                            dst(dstOffset + j) = src(srcBase + j)
                        Next
                    Else
                        For j As Integer = 0 To innerCount - 1
                            dst(dstOffset + j) = Nothing
                        Next
                    End If

                    dstOffset += innerCount
                Next
            Next

            Return dst
        End Function

        Private Function ValidateTake(count As Integer, shape As Integer(), indices As Integer(),
                                      indicesShape As Integer(), axis As Integer, ByRef axisOut As Integer) As Integer()
            If shape Is Nothing OrElse indices Is Nothing OrElse indicesShape Is Nothing Then
                Throw New ArgumentNullException("shape / indices / indicesShape")
            End If
            If shape.Length = 0 Then Throw New ArgumentException("shape 不能为空")
            axisOut = NormalizeAxis(axis, shape.Length)
            If count <> ShapeSize(shape) Then Throw New ArgumentException("src 长度与 shape 不一致")
            If indices.Length <> ShapeSize(indicesShape) Then Throw New ArgumentException("indices 长度与 indicesShape 不一致")

            Dim outShape As New List(Of Integer)()

            For d As Integer = 0 To axisOut - 1
                outShape.Add(shape(d))
            Next

            outShape.AddRange(indicesShape)

            For d As Integer = axisOut + 1 To shape.Length - 1
                outShape.Add(shape(d))
            Next

            Return outShape.ToArray()
        End Function

        Private Function ProductFrom(shape As Integer(), startIdx As Integer, endExclusive As Integer) As Integer
            Dim total As Long = 1

            For d As Integer = startIdx To endExclusive - 1
                total *= shape(d)
            Next

            If total > Integer.MaxValue Then Throw New NotSupportedException("乘积超过 Int32 上限")
            Return CInt(total)
        End Function

        ''' <summary>take_along_axis（FP32）：indices 与 src 同形。</summary>
        Public Function TakeAlongAxis(engine As CudaEngine, src As Single(), indices As Integer(),
                                      shape As Integer(), axis As Integer) As Single()
            Dim axisOut As Integer = ValidateTakeAlongAxis(src.Length, indices, shape, axis)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.TakeAlongAxisF32) Then
                Return TakeAlongAxisCpu(src, indices, shape, axisOut)
            End If

            Dim meta As Integer() = BuildTakeAlongMeta(shape)
            Dim total As Integer = ShapeSize(shape)

            Using ds As New DeviceBuffer(Of Single)(src.Length),
                  di As New DeviceBuffer(Of Integer)(indices.Length),
                  dout As New DeviceBuffer(Of Single)(total),
                  dm As New DeviceBuffer(Of Integer)(meta.Length)

                ds.Write(src)
                di.Write(indices)
                dm.Write(meta)

                engine.GetKernel(KernelNames.TakeAlongAxisF32).Launch1D(
                    total, 256, 0, ds, di, dout, dm, axisOut, total)

                Return dout.Read()
            End Using
        End Function

        Public Function TakeAlongAxisCpu(Of T)(src As T(), indices As Integer(), shape As Integer(), axis As Integer) As T()
            Dim axisOut As Integer = ValidateTakeAlongAxis(src.Length, indices, shape, axis)
            Dim total As Integer = ShapeSize(shape)
            Dim dst(total - 1) As T
            Dim strides As Integer() = StridesOf(shape)
            Dim rank As Integer = shape.Length
            Dim coords(rank - 1) As Integer

            For i As Integer = 0 To total - 1
                Dim iv As Integer = indices(i)
                If iv < 0 Then iv += shape(axisOut)

                If iv >= 0 AndAlso iv < shape(axisOut) Then
                    Dim srcOff As Integer = 0

                    For d As Integer = 0 To rank - 1
                        Dim c As Integer = If(d = axisOut, iv, coords(d))
                        srcOff += c * strides(d)
                    Next

                    dst(i) = src(srcOff)
                Else
                    dst(i) = Nothing
                End If

                If i <> total - 1 Then
                    For d As Integer = rank - 1 To 0 Step -1
                        coords(d) += 1
                        If coords(d) < shape(d) Then Exit For
                        coords(d) = 0
                    Next
                End If
            Next

            Return dst
        End Function

        Private Function ValidateTakeAlongAxis(count As Integer, indices As Integer(),
                                               shape As Integer(), axis As Integer) As Integer
            If shape Is Nothing OrElse indices Is Nothing Then Throw New ArgumentNullException("shape / indices")
            If shape.Length = 0 OrElse shape.Length > 8 Then Throw New ArgumentException("rank 必须为 1..8")
            Dim axisOut As Integer = NormalizeAxis(axis, shape.Length)
            Dim total As Integer = ShapeSize(shape)
            If count <> total Then Throw New ArgumentException("src 长度与 shape 不一致")
            If indices.Length <> total Then Throw New ArgumentException("take_along_axis 要求 indices 与 src 同形")
            Return axisOut
        End Function

        Private Function BuildTakeAlongMeta(shape As Integer()) As Integer()
            Dim rank As Integer = shape.Length
            Dim strides As Integer() = StridesOf(shape)
            Dim meta(1 + 2 * rank - 1) As Integer
            meta(0) = rank

            For d As Integer = 0 To rank - 1
                meta(1 + d) = shape(d)
                meta(1 + rank + d) = strides(d)
            Next

            Return meta
        End Function

        ''' <summary>扁平 gather（FP32）：out[i] = src[indices[i]]。</summary>
        Public Function GatherFlat(engine As CudaEngine, src As Single(), indices As Integer()) As Single()
            If src Is Nothing OrElse indices Is Nothing Then Throw New ArgumentNullException("src / indices")

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.GatherFlatF32) Then
                Return GatherFlatCpu(src, indices)
            End If

            Using ds As New DeviceBuffer(Of Single)(src.Length),
                  di As New DeviceBuffer(Of Integer)(indices.Length),
                  dout As New DeviceBuffer(Of Single)(indices.Length)

                ds.Write(src)
                di.Write(indices)

                engine.GetKernel(KernelNames.GatherFlatF32).Launch1D(
                    indices.Length, 256, 0, ds, di, dout, indices.Length, src.Length)

                Return dout.Read()
            End Using
        End Function

        Public Function GatherFlatCpu(Of T)(src As T(), indices As Integer()) As T()
            Dim dst(indices.Length - 1) As T

            For i As Integer = 0 To indices.Length - 1
                Dim iv As Integer = indices(i)
                If iv < 0 Then iv += src.Length

                If iv >= 0 AndAlso iv < src.Length Then
                    dst(i) = src(iv)
                Else
                    dst(i) = Nothing
                End If
            Next

            Return dst
        End Function

#End Region

#Region "Scatter"

        ''' <summary>二维散射设置（FP32）：dst(rows[i], cols[i]) = value。</summary>
        Public Function ScatterSet2D(engine As CudaEngine, src As Single(),
                                     rows As Integer(), cols As Integer(),
                                     rowCount As Integer, colCount As Integer,
                                     value As Single) As Single()
            If src Is Nothing OrElse rows Is Nothing OrElse cols Is Nothing Then
                Throw New ArgumentNullException("src / rows / cols")
            End If
            If rowCount <= 0 OrElse colCount <= 0 Then Throw New ArgumentOutOfRangeException("rowCount / colCount")
            If src.Length <> rowCount * colCount Then Throw New ArgumentException("src 长度与矩阵尺寸不一致")
            If rows.Length <> cols.Length Then Throw New ArgumentException("rows 与 cols 长度必须一致")

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.ScatterSet2DF32) Then
                Return ScatterSet2DCpu(src, rows, cols, rowCount, colCount, value)
            End If

            Using dd As New DeviceBuffer(Of Single)(src.Length),
                  dr As New DeviceBuffer(Of Integer)(rows.Length),
                  dc As New DeviceBuffer(Of Integer)(cols.Length)

                dd.Write(src)
                dr.Write(rows)
                dc.Write(cols)

                engine.GetKernel(KernelNames.ScatterSet2DF32).Launch1D(
                    rows.Length, 256, 0, dd, dr, dc, rows.Length, rowCount, colCount, value)

                Return dd.Read()
            End Using
        End Function

        Public Function ScatterSet2DCpu(src As Single(), rows As Integer(), cols As Integer(),
                                        rowCount As Integer, colCount As Integer, value As Single) As Single()
            Dim dst As Single() = CType(src.Clone(), Single())

            For k As Integer = 0 To rows.Length - 1
                Dim r As Integer = rows(k)
                Dim c As Integer = cols(k)

                If r >= 0 AndAlso r < rowCount AndAlso c >= 0 AndAlso c < colCount Then
                    dst(r * colCount + c) = value
                End If
            Next

            Return dst
        End Function

        ''' <summary>扁平散射累加（FP32）：dst[indices[i]] += updates[i]。</summary>
        Public Function ScatterAddFlat(engine As CudaEngine, src As Single(),
                                       indices As Integer(), updates As Single()) As Single()
            If src Is Nothing OrElse indices Is Nothing OrElse updates Is Nothing Then
                Throw New ArgumentNullException("src / indices / updates")
            End If
            If indices.Length <> updates.Length Then Throw New ArgumentException("indices 与 updates 长度必须一致")

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.ScatterAddFlatF32) Then
                Return ScatterAddFlatCpu(src, indices, updates)
            End If

            Using dd As New DeviceBuffer(Of Single)(src.Length),
                  di As New DeviceBuffer(Of Integer)(indices.Length),
                  du As New DeviceBuffer(Of Single)(updates.Length)

                dd.Write(src)
                di.Write(indices)
                du.Write(updates)

                engine.GetKernel(KernelNames.ScatterAddFlatF32).Launch1D(
                    indices.Length, 256, 0, dd, di, du, indices.Length, src.Length)

                Return dd.Read()
            End Using
        End Function

        Public Function ScatterAddFlatCpu(src As Single(), indices As Integer(), updates As Single()) As Single()
            Dim dst As Single() = CType(src.Clone(), Single())

            For i As Integer = 0 To indices.Length - 1
                Dim iv As Integer = indices(i)
                If iv < 0 Then iv += src.Length

                If iv >= 0 AndAlso iv < src.Length Then
                    dst(iv) += updates(i)
                End If
            Next

            Return dst
        End Function

#End Region

        Private Function HasKernel(engine As CudaEngine, name As String) As Boolean
            Dim kernel As CudaKernel = Nothing
            Return engine.TryGetKernel(name, kernel)
        End Function

    End Module

End Namespace
