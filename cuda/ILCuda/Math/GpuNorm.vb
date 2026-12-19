' ---------------------------------------------------------------------------
'  Math/GpuNorm.vb
'
'  融合归一化 / 门控前向：
'    * LayerNorm（末轴归一化，可仿射，支持 fastVariance 开关；FP32 与 BF16）
'    * SwiGLU（输入 [rows, 2*half] -> 输出 [rows, half] = swish(a) * b；FP32 与 BF16）
'  内核：Kernels\ai_accel.cu 的 ilcudaLayerNorm* / ilcudaSwiGlu*。
' ---------------------------------------------------------------------------

Imports Microsoft.VisualBasic.Computing.ILCuda.Precision
Imports Microsoft.VisualBasic.Computing.ILCuda.Runtime

Namespace Math

    ''' <summary>融合 LayerNorm / SwiGLU（GPU + CPU 参考）。</summary>
    Public Module GpuNorm

        ''' <summary>融合 LayerNorm 前向（FP32）。</summary>
        Public Function LayerNorm(engine As CudaEngine, x As Single(),
                                  rows As Integer, cols As Integer,
                                  Optional scale As Single() = Nothing,
                                  Optional offset As Single() = Nothing,
                                  Optional eps As Double = 1.0E-5,
                                  Optional fastVariance As Boolean = False) As Single()
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If rows <= 0 OrElse cols <= 0 Then Throw New ArgumentOutOfRangeException("rows / cols 必须为正数")
            If x.Length <> rows * cols Then Throw New ArgumentException($"x 长度 {x.Length} 与 [{rows} x {cols}] 不一致")
            If scale IsNot Nothing AndAlso scale.Length <> cols Then Throw New ArgumentException("scale 长度必须等于 cols")
            If offset IsNot Nothing AndAlso offset.Length <> cols Then Throw New ArgumentException("offset 长度必须等于 cols")

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.LayerNormF32) Then
                Return LayerNormCpu(x, rows, cols, scale, offset, eps, fastVariance)
            End If

            Using dx As New DeviceBuffer(Of Single)(x.Length),
                  dy As New DeviceBuffer(Of Single)(x.Length)

                dx.Write(x)

                Dim dscale As DeviceBuffer(Of Single) = Nothing
                Dim doffset As DeviceBuffer(Of Single) = Nothing

                Try
                    If scale IsNot Nothing Then
                        dscale = New DeviceBuffer(Of Single)(cols)
                        dscale.Write(scale)
                    End If

                    If offset IsNot Nothing Then
                        doffset = New DeviceBuffer(Of Single)(cols)
                        doffset.Write(offset)
                    End If

                    engine.GetKernel(KernelNames.LayerNormF32).Launch(
                        CType(Nothing, CudaStream), rows, 1, 256, 1, 0,
                        dx, dscale, doffset, dy, cols, CSng(eps), If(fastVariance, 1, 0))

                    Return dy.Read()
                Finally
                    If dscale IsNot Nothing Then dscale.Dispose()
                    If doffset IsNot Nothing Then doffset.Dispose()
                End Try
            End Using
        End Function

        ''' <summary>融合 LayerNorm 前向（BF16 输入输出，仿射参数同为 BF16）。</summary>
        Public Function LayerNormBf16(engine As CudaEngine, x As BFloat16(),
                                      rows As Integer, cols As Integer,
                                      Optional scale As BFloat16() = Nothing,
                                      Optional offset As BFloat16() = Nothing,
                                      Optional eps As Double = 1.0E-5,
                                      Optional fastVariance As Boolean = False) As BFloat16()
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If rows <= 0 OrElse cols <= 0 Then Throw New ArgumentOutOfRangeException("rows / cols 必须为正数")
            If x.Length <> rows * cols Then Throw New ArgumentException($"x 长度 {x.Length} 与 [{rows} x {cols}] 不一致")
            If scale IsNot Nothing AndAlso scale.Length <> cols Then Throw New ArgumentException("scale 长度必须等于 cols")
            If offset IsNot Nothing AndAlso offset.Length <> cols Then Throw New ArgumentException("offset 长度必须等于 cols")

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.LayerNormBf16) Then
                Dim xf As Single() = GpuPrecision.CastBf16ToF32Cpu(x)
                Dim sf As Single() = If(scale Is Nothing, Nothing, GpuPrecision.CastBf16ToF32Cpu(scale))
                Dim offF As Single() = If(offset Is Nothing, Nothing, GpuPrecision.CastBf16ToF32Cpu(offset))
                Dim yf As Single() = LayerNormCpu(xf, rows, cols, sf, offF, eps, fastVariance)
                Return GpuPrecision.CastF32ToBf16Cpu(yf)
            End If

            Using dx As New DeviceBuffer(Of BFloat16)(x.Length),
                  dy As New DeviceBuffer(Of BFloat16)(x.Length)

                dx.Write(x)

                Dim dscale As DeviceBuffer(Of BFloat16) = Nothing
                Dim doffset As DeviceBuffer(Of BFloat16) = Nothing

                Try
                    If scale IsNot Nothing Then
                        dscale = New DeviceBuffer(Of BFloat16)(cols)
                        dscale.Write(scale)
                    End If

                    If offset IsNot Nothing Then
                        doffset = New DeviceBuffer(Of BFloat16)(cols)
                        doffset.Write(offset)
                    End If

                    engine.GetKernel(KernelNames.LayerNormBf16).Launch(
                        CType(Nothing, CudaStream), rows, 1, 256, 1, 0,
                        dx, dscale, doffset, dy, cols, CSng(eps), If(fastVariance, 1, 0))

                    Return dy.Read()
                Finally
                    If dscale IsNot Nothing Then dscale.Dispose()
                    If doffset IsNot Nothing Then doffset.Dispose()
                End Try
            End Using
        End Function

        ''' <summary>融合 SwiGLU（FP32）：输入 [rows, 2*halfWidth]，输出 [rows, halfWidth]。</summary>
        Public Function SwiGlu(engine As CudaEngine, x As Single(), rows As Integer, halfWidth As Integer) As Single()
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If rows <= 0 OrElse halfWidth <= 0 Then Throw New ArgumentOutOfRangeException("rows / halfWidth 必须为正数")
            If x.Length <> rows * 2 * halfWidth Then
                Throw New ArgumentException($"x 长度 {x.Length} 与 [{rows} x {2 * halfWidth}] 不一致")
            End If

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.SwiGluF32) Then
                Return SwiGluCpu(x, rows, halfWidth)
            End If

            Dim total As Long = CLng(rows) * halfWidth
            If total > Integer.MaxValue Then Throw New NotSupportedException("SwiGLU 输出元素数超过 Int32 上限")

            Using dx As New DeviceBuffer(Of Single)(x.Length),
                  dy As New DeviceBuffer(Of Single)(CInt(total))

                dx.Write(x)

                engine.GetKernel(KernelNames.SwiGluF32).Launch1D(
                    CInt(total), 256, 0, dx, dy, rows, halfWidth)

                Return dy.Read()
            End Using
        End Function

        ''' <summary>融合 SwiGLU（BF16 输入输出）。</summary>
        Public Function SwiGluBf16(engine As CudaEngine, x As BFloat16(), rows As Integer, halfWidth As Integer) As BFloat16()
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If rows <= 0 OrElse halfWidth <= 0 Then Throw New ArgumentOutOfRangeException("rows / halfWidth 必须为正数")
            If x.Length <> rows * 2 * halfWidth Then
                Throw New ArgumentException($"x 长度 {x.Length} 与 [{rows} x {2 * halfWidth}] 不一致")
            End If

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.SwiGluBf16) Then
                Dim xf As Single() = GpuPrecision.CastBf16ToF32Cpu(x)
                Dim yf As Single() = SwiGluCpu(xf, rows, halfWidth)
                Return GpuPrecision.CastF32ToBf16Cpu(yf)
            End If

            Dim total As Long = CLng(rows) * halfWidth
            If total > Integer.MaxValue Then Throw New NotSupportedException("SwiGLU 输出元素数超过 Int32 上限")

            Using dx As New DeviceBuffer(Of BFloat16)(x.Length),
                  dy As New DeviceBuffer(Of BFloat16)(CInt(total))

                dx.Write(x)

                engine.GetKernel(KernelNames.SwiGluBf16).Launch1D(
                    CInt(total), 256, 0, dx, dy, rows, halfWidth)

                Return dy.Read()
            End Using
        End Function

        ' ---- CPU 参考实现 ----

        ''' <summary>LayerNorm 的 CPU 参考实现（双精度统计后写回单精度）。</summary>
        Public Function LayerNormCpu(x As Single(), rows As Integer, cols As Integer,
                                     Optional scale As Single() = Nothing,
                                     Optional offset As Single() = Nothing,
                                     Optional eps As Double = 1.0E-5,
                                     Optional fastVariance As Boolean = False) As Single()
            Dim y(rows * cols - 1) As Single

            For r As Integer = 0 To rows - 1
                Dim base As Integer = r * cols
                Dim mean As Double = 0.0

                For j As Integer = 0 To cols - 1
                    mean += CDbl(x(base + j))
                Next

                mean /= cols

                Dim variance As Double = 0.0

                If fastVariance Then
                    Dim meanSquare As Double = 0.0

                    For j As Integer = 0 To cols - 1
                        Dim v As Double = CDbl(x(base + j))
                        meanSquare += v * v
                    Next

                    variance = meanSquare / cols - mean * mean
                    If variance < 0.0 Then variance = 0.0
                Else
                    For j As Integer = 0 To cols - 1
                        Dim d As Double = CDbl(x(base + j)) - mean
                        variance += d * d
                    Next

                    variance /= cols
                End If

                Dim invStd As Double = 1.0 / System.Math.Sqrt(variance + eps)

                For j As Integer = 0 To cols - 1
                    Dim v As Double = (CDbl(x(base + j)) - mean) * invStd

                    If scale IsNot Nothing Then v *= CDbl(scale(j))
                    If offset IsNot Nothing Then v += CDbl(offset(j))

                    y(base + j) = CSng(v)
                Next
            Next

            Return y
        End Function

        ''' <summary>SwiGLU 的 CPU 参考实现。</summary>
        Public Function SwiGluCpu(x As Single(), rows As Integer, halfWidth As Integer) As Single()
            Dim y(rows * halfWidth - 1) As Single

            For r As Integer = 0 To rows - 1
                Dim inputBase As Integer = r * 2 * halfWidth
                Dim outBase As Integer = r * halfWidth

                For j As Integer = 0 To halfWidth - 1
                    Dim av As Double = CDbl(x(inputBase + j))
                    Dim bv As Double = CDbl(x(inputBase + halfWidth + j))
                    Dim sw As Double = av / (1.0 + System.Math.Exp(-av))
                    y(outBase + j) = CSng(sw * bv)
                Next
            Next

            Return y
        End Function

        Private Function HasKernel(engine As CudaEngine, name As String) As Boolean
            Dim kernel As CudaKernel = Nothing
            Return engine.TryGetKernel(name, kernel)
        End Function

    End Module

End Namespace
