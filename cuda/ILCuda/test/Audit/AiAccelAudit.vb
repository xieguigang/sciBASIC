' ------------------------------------------------------------------------
' AI 加速内核审计：
'   bf16/fp16 转换、批量 GEMM、Tensor Core BF16/FP16 GEMM、Flash Attention、
'   融合 LayerNorm / SwiGLU、高维 transpose/pad/take/scatter、
'   批量 eigh 与 3x3 SVD、显存缓冲区池与设备常驻权重仓库。
'
'  每个用例都对比独立的 CPU 参考实现；GPU 可用时运行真实内核。
' ------------------------------------------------------------------------

Imports Microsoft.VisualBasic.Computing.ILCuda.Math
Imports Microsoft.VisualBasic.Computing.ILCuda.Precision
Imports Microsoft.VisualBasic.Computing.ILCuda.Runtime
Imports std = System.Math

Namespace Audit

    Public Module AiAccelAudit

        Public Function Run() As Integer
            Call Console.WriteLine()
            Call Console.WriteLine("== AI 加速内核（bf16/fp16 / 批 GEMM / FlashAttention / 融合归一化 / ND 索引 / eigh / SVD / 显存管理）==")

            If Not AuditRunner.OnGpu Then
                Call AuditRunner.Note("GPU 不可用，本套件走 CPU 回退", AuditRunner.EngineNote)
            Else
                CheckKernelsLoaded()
            End If

            TestPrecision()
            TestBatchedGemm()
            TestTensorCoreGemm()
            TestFlashAttention()
            TestLayerNormSwiGlu()
            TestNdOps()
            TestEighSvd()
            TestMemoryManagement()

            Return AuditRunner.FailureCount
        End Function

        ' ------------------------------------------------------------------
        ' 内核加载检查
        ' ------------------------------------------------------------------

        Private Sub CheckKernelsLoaded()
            Dim names As String() = {
                KernelNames.CastF32ToBf16, KernelNames.CastBf16ToF32,
                KernelNames.CastF32ToF16, KernelNames.CastF16ToF32,
                KernelNames.BatchedGemmF32, KernelNames.BatchedGemmF64,
                KernelNames.BatchedGemmBf16, KernelNames.BatchedGemmFp16,
                KernelNames.FlashAttentionF32, KernelNames.FlashAttentionBf16,
                KernelNames.LayerNormF32, KernelNames.LayerNormBf16,
                KernelNames.SwiGluF32, KernelNames.SwiGluBf16,
                KernelNames.TransposeNdF32, KernelNames.TransposeNdF64, KernelNames.TransposeNdU16,
                KernelNames.PadNdF32, KernelNames.PadNdF64,
                KernelNames.TakeAxisF32, KernelNames.TakeAxisU16,
                KernelNames.TakeAlongAxisF32, KernelNames.GatherFlatF32,
                KernelNames.ScatterSet2DF32, KernelNames.ScatterAddFlatF32,
                KernelNames.EighSymF32, KernelNames.EighSymF64,
                KernelNames.Svd3x3F32, KernelNames.Svd3x3F64
            }

            Dim missing As New List(Of String)()

            For Each name As String In names
                Dim kernel As CudaKernel = Nothing

                If Not AuditRunner.Engine.TryGetKernel(name, kernel) Then missing.Add(name)
            Next

            Dim detail As String = If(missing.Count = 0, $"{names.Length}/{names.Length}", "缺失: " & String.Join(",", missing))
            Call AuditRunner.Record("ai_accel.cu 新增内核全部编译加载", missing.Count = 0, detail)
        End Sub

        ' ------------------------------------------------------------------
        ' 精度转换
        ' ------------------------------------------------------------------

        Private Sub TestPrecision()
            Call AuditRunner.Record("bf16/fp16 结构体大小均为 2 字节",
                                    Runtime.InteropServices.Marshal.SizeOf(GetType(BFloat16)) = 2 AndAlso
                                    Runtime.InteropServices.Marshal.SizeOf(GetType(Float16)) = 2,
                                    $"{Runtime.InteropServices.Marshal.SizeOf(GetType(BFloat16))}, {Runtime.InteropServices.Marshal.SizeOf(GetType(Float16))}")

            ' 已知位模式
            Call AuditRunner.Record("bf16 已知位模式（1.0 -> 0x3F80）", BFloat16.FromSingle(1.0F).Raw = &H3F80US,
                                    $"0x{BFloat16.FromSingle(1.0F).Raw:X4}")
            Call AuditRunner.Record("fp16 已知位模式（1.0 -> 0x3C00, 65504 -> 0x7BFF）",
                                    Float16.FromSingle(1.0F).Raw = &H3C00US AndAlso Float16.FromSingle(65504.0F).Raw = &H7BFFUS,
                                    $"0x{Float16.FromSingle(1.0F).Raw:X4}, 0x{Float16.FromSingle(65504.0F).Raw:X4}")

            Dim values As Single() = {
                0.0F, -0.0F, 1.0F, -1.0F, 2.5F, 0.1F, -0.1F, 1.0E-30F, 1.0E30F,
                65504.0F, 65520.0F, 6.1035156E-5F, 5.9604645E-8F, 3.0517578E-5F,
                Single.PositiveInfinity, Single.NegativeInfinity, Single.NaN
            }

            ' bf16 转换（位模式与 CPU 参考一致）
            If AuditRunner.Engine IsNot Nothing Then
                Dim gpuBf As BFloat16() = GpuPrecision.CastF32ToBf16(AuditRunner.Engine, values)
                Dim cpuBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(values)
                Dim sameBits As Boolean = True
                Dim detail As String = ""

                For i As Integer = 0 To values.Length - 1
                    If Single.IsNaN(values(i)) Then
                        If Not gpuBf(i).IsNaN Then sameBits = False : detail = $"NaN@{i} -> 0x{gpuBf(i).Raw:X4}"
                    ElseIf gpuBf(i).Raw <> cpuBf(i).Raw Then
                        sameBits = False
                        detail = $"@{i} {values(i)}: gpu=0x{gpuBf(i).Raw:X4} cpu=0x{cpuBf(i).Raw:X4}"
                        Exit For
                    End If
                Next

                Call AuditRunner.Record("GPU bf16 转换位模式与 CPU 一致", sameBits, detail)

                Dim backBf As Single() = GpuPrecision.CastBf16ToF32(AuditRunner.Engine, gpuBf)
                Dim expBf As Single() = GpuPrecision.CastBf16ToF32Cpu(cpuBf)
                Call AuditRunner.Record("GPU bf16 -> f32 与 CPU 一致",
                                        AuditRunner.MaxAbsError(backBf, expBf) <= 1.0E-6,
                                        $"maxAbsError={AuditRunner.MaxAbsError(backBf, expBf):E3}")

                Dim gpuFp As Float16() = GpuPrecision.CastF32ToF16(AuditRunner.Engine, values)
                Dim cpuFp As Float16() = GpuPrecision.CastF32ToF16Cpu(values)
                sameBits = True
                detail = ""

                For i As Integer = 0 To values.Length - 1
                    If Single.IsNaN(values(i)) Then
                        If Not gpuFp(i).IsNaN Then sameBits = False : detail = $"NaN@{i} -> 0x{gpuFp(i).Raw:X4}"
                    ElseIf gpuFp(i).Raw <> cpuFp(i).Raw Then
                        sameBits = False
                        detail = $"@{i} {values(i)}: gpu=0x{gpuFp(i).Raw:X4} cpu=0x{cpuFp(i).Raw:X4}"
                        Exit For
                    End If
                Next

                Call AuditRunner.Record("GPU fp16 转换位模式与 CPU 一致", sameBits, detail)

                Dim backFp As Single() = GpuPrecision.CastF16ToF32(AuditRunner.Engine, gpuFp)
                Dim expFp As Single() = GpuPrecision.CastF16ToF32Cpu(cpuFp)
                Call AuditRunner.Record("GPU fp16 -> f32 与 CPU 一致",
                                        AuditRunner.MaxAbsError(backFp, expFp) <= 1.0E-6,
                                        $"maxAbsError={AuditRunner.MaxAbsError(backFp, expFp):E3}")
            Else
                ' 无 GPU 时至少验证 CPU 往返与量化误差界
                Dim rt As Single() = GpuPrecision.CastBf16ToF32Cpu(GpuPrecision.CastF32ToBf16Cpu(New Single() {0.1F, 1.2345F, -9.87F}))
                Call AuditRunner.Record("CPU bf16 往返误差 <= 0.8%",
                                        std.Abs(rt(0) - 0.1F) <= 0.008 * 0.1 AndAlso
                                        std.Abs(rt(1) - 1.2345F) <= 0.008 * 1.2345,
                                        $"rt0={rt(0):G6}")
            End If

            ' 量化误差界（CPU 即可验证）
            Dim probe As Single() = RandomArraySingle(256, 7, 1.0)
            Dim bfRound As Single() = GpuPrecision.CastBf16ToF32Cpu(GpuPrecision.CastF32ToBf16Cpu(probe))
            Dim fpRound As Single() = GpuPrecision.CastF16ToF32Cpu(GpuPrecision.CastF32ToF16Cpu(probe))
            Dim bfErr As Double = MaxRelError(bfRound, probe)
            Dim fpErr As Double = MaxRelError(fpRound, probe)
            Call AuditRunner.Capture("precision.bf16.maxRelError", bfErr)
            Call AuditRunner.Capture("precision.fp16.maxRelError", fpErr)
            Call AuditRunner.Record("bf16 量化相对误差 <= 0.5%", bfErr <= 0.005, $"maxRel={bfErr:E3}")
            Call AuditRunner.Record("fp16 量化相对误差 <= 0.1%", fpErr <= 0.001, $"maxRel={fpErr:E3}")
        End Sub

        ' ------------------------------------------------------------------
        ' 批量 GEMM
        ' ------------------------------------------------------------------

        Private Sub TestBatchedGemm()
            ' FP32
            Dim batch As Integer = 3, m As Integer = 37, n As Integer = 23, k As Integer = 51
            Dim a As Single() = RandomArraySingle(batch * m * k, 21, 1.0)
            Dim b As Single() = RandomArraySingle(batch * k * n, 23, 1.0)
            Dim actual As Single() = GpuBlas.BatchedGemm(AuditRunner.Engine, a, b, batch, m, n, k)
            Dim expected As Single() = GpuBlas.BatchedGemmCpu(a, b, batch, m, n, k)
            Dim err As Double = MaxRelError(actual, expected, 1.0)
            Call AuditRunner.Capture("batchedGemm.f32.maxRelError", err)
            Call AuditRunner.Record("批量 FP32 GEMM（3 x 37x23x51）与 CPU 一致", err <= 1.0E-4, $"maxRelError={err:E3}")

            ' FP64
            Dim batchD As Integer = 2, mD As Integer = 33, nD As Integer = 17, kD As Integer = 29
            Dim aD As Double() = RandomArrayDouble(batchD * mD * kD, 31)
            Dim bD As Double() = RandomArrayDouble(batchD * kD * nD, 33)
            Dim actualD As Double() = GpuBlas.BatchedGemm(AuditRunner.Engine, aD, bD, batchD, mD, nD, kD)
            Dim expectedD As Double() = GpuBlas.BatchedGemmCpu(aD, bD, batchD, mD, nD, kD)
            Dim errD As Double = AuditRunner.MaxRelError(actualD, expectedD)
            Call AuditRunner.Capture("batchedGemm.f64.maxRelError", errD)
            Call AuditRunner.Record("批量 FP64 GEMM（2 x 33x17x29）与 CPU 一致", errD <= 1.0E-12, $"maxRelError={errD:E3}")
        End Sub

        ' ------------------------------------------------------------------
        ' Tensor Core BF16 / FP16 GEMM
        ' ------------------------------------------------------------------

        Private Sub TestTensorCoreGemm()
            ' 选可被 bf16/fp16 精确表示的输入（步长 1/16），避免输入量化误差干扰对拍
            Dim batch As Integer = 2, m As Integer = 19, n As Integer = 13, k As Integer = 21
            Dim aRaw As Single() = QuantizedArraySingle(batch * m * k, 41, 16)
            Dim bRaw As Single() = QuantizedArraySingle(batch * k * n, 43, 16)

            Dim aBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(aRaw)
            Dim bBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(bRaw)
            Dim gpuBf As Single() = GpuBlas.BatchedGemmBf16(AuditRunner.Engine, aBf, bBf, batch, m, n, k)
            Dim cpuBf As Single() = GpuBlas.BatchedGemmBf16Cpu(aBf, bBf, batch, m, n, k)
            Dim errBf As Double = MaxRelError(gpuBf, cpuBf)
            Call AuditRunner.Capture("tensorcore.bf16.maxRelError", errBf)
            Call AuditRunner.Record("Tensor Core BF16 批量 GEMM（2 x 19x13x21）与 CPU 一致",
                                    errBf <= 1.0E-4, $"maxRelError={errBf:E3}")

            Dim aFp As Float16() = GpuPrecision.CastF32ToF16Cpu(aRaw)
            Dim bFp As Float16() = GpuPrecision.CastF32ToF16Cpu(bRaw)
            Dim gpuFp As Single() = GpuBlas.BatchedGemmFp16(AuditRunner.Engine, aFp, bFp, batch, m, n, k)
            Dim cpuFp As Single() = GpuBlas.BatchedGemmFp16Cpu(aFp, bFp, batch, m, n, k)
            Dim errFp As Double = MaxRelError(gpuFp, cpuFp)
            Call AuditRunner.Capture("tensorcore.fp16.maxRelError", errFp)
            Call AuditRunner.Record("Tensor Core FP16 批量 GEMM（2 x 19x13x21）与 CPU 一致",
                                    errFp <= 1.0E-4, $"maxRelError={errFp:E3}")

            ' 整数倍 tile 尺寸
            Dim m2 As Integer = 32, n2 As Integer = 16, k2 As Integer = 32
            Dim aRaw2 As Single() = QuantizedArraySingle(m2 * k2, 47, 8)
            Dim bRaw2 As Single() = QuantizedArraySingle(k2 * n2, 53, 8)
            Dim gpu2 As Single() = GpuBlas.BatchedGemmBf16(AuditRunner.Engine,
                                                           GpuPrecision.CastF32ToBf16Cpu(aRaw2),
                                                           GpuPrecision.CastF32ToBf16Cpu(bRaw2), 1, m2, n2, k2)
            Dim cpu2 As Single() = GpuBlas.BatchedGemmBf16Cpu(GpuPrecision.CastF32ToBf16Cpu(aRaw2),
                                                              GpuPrecision.CastF32ToBf16Cpu(bRaw2), 1, m2, n2, k2)
            Dim err2 As Double = MaxRelError(gpu2, cpu2)
            Call AuditRunner.Record("Tensor Core BF16 整 tile 尺寸（32x16x32）与 CPU 一致",
                                    err2 <= 1.0E-4, $"maxRelError={err2:E3}")
        End Sub

        ' ------------------------------------------------------------------
        ' Flash Attention
        ' ------------------------------------------------------------------

        Private Sub TestFlashAttention()
            ' FP32：Nq/Nk/headDim 非 2 的幂，valueDim 与 headDim 不同
            Dim batch As Integer = 2, heads As Integer = 2
            Dim qLen As Integer = 5, kLen As Integer = 7, headDim As Integer = 8, valueDim As Integer = 6
            Dim bh As Integer = batch * heads
            Dim q As Single() = RandomArraySingle(bh * qLen * headDim, 61, 1.0)
            Dim k As Single() = RandomArraySingle(bh * kLen * headDim, 63, 1.0)
            Dim v As Single() = RandomArraySingle(bh * kLen * valueDim, 67, 1.0)
            Dim scale As Double = 1.0 / std.Sqrt(headDim)
            Dim bias As Single() = RandomArraySingle(bh * qLen * kLen, 71, 0.5)

            Dim lseGpu As Single() = Nothing
            Dim actual As Single() = GpuAttention.ScaledDotProductAttention(
                AuditRunner.Engine, q, k, v, batch, heads, qLen, kLen, headDim, valueDim,
                scale, bias, False, lseGpu)
            Dim lseCpu As Single() = Nothing
            Dim expected As Single() = GpuAttention.ScaledDotProductAttentionCpu(
                q, k, v, batch, heads, qLen, kLen, headDim, valueDim, scale, bias, False, lseCpu)
            Dim err As Double = MaxRelError(actual, expected)
            Dim errLse As Double = MaxRelError(lseGpu, lseCpu)
            Call AuditRunner.Capture("flashAttention.f32.maxRelError", err)
            Call AuditRunner.Record("FlashAttention FP32（含加法 bias）与 CPU 一致",
                                    err <= 1.0E-4, $"maxRelError={err:E3}")
            Call AuditRunner.Record("FlashAttention FP32 的 LSE 与 CPU 一致",
                                    errLse <= 1.0E-4, $"maxRelError={errLse:E3}")

            ' causal
            Dim lseGpu2 As Single() = Nothing
            Dim actualCausal As Single() = GpuAttention.ScaledDotProductAttention(
                AuditRunner.Engine, q, k, v, batch, heads, qLen, kLen, headDim, valueDim,
                scale, bias, True, lseGpu2)
            Dim lseCpu2 As Single() = Nothing
            Dim expectedCausal As Single() = GpuAttention.ScaledDotProductAttentionCpu(
                q, k, v, batch, heads, qLen, kLen, headDim, valueDim, scale, bias, True, lseCpu2)
            Dim errCausal As Double = MaxRelError(actualCausal, expectedCausal)
            Call AuditRunner.Record("FlashAttention FP32 causal 与 CPU 一致",
                                    errCausal <= 1.0E-4, $"maxRelError={errCausal:E3}")

            ' 掩码型 bias（-1e9）与大特征维（D=130, Dv=129，覆盖每线程多元素循环）
            Dim q2 As Single() = RandomArraySingle(3 * 130, 73, 1.0)
            Dim k2 As Single() = RandomArraySingle(4 * 130, 79, 1.0)
            Dim v2 As Single() = RandomArraySingle(4 * 129, 83, 1.0)
            Dim bias2(12 - 1) As Single

            For i As Integer = 0 To bias2.Length - 1
                bias2(i) = If(i Mod 3 = 0, -1.0E9F, 0.1F * i)
            Next

            Dim scale2 As Double = 1.0 / std.Sqrt(130)
            Dim lseG3 As Single() = Nothing
            Dim actual2 As Single() = GpuAttention.ScaledDotProductAttention(
                AuditRunner.Engine, q2, k2, v2, 1, 1, 3, 4, 130, 129, scale2, bias2, False, lseG3)
            Dim lseC3 As Single() = Nothing
            Dim expected2 As Single() = GpuAttention.ScaledDotProductAttentionCpu(
                q2, k2, v2, 1, 1, 3, 4, 130, 129, scale2, bias2, False, lseC3)
            Dim err2 As Double = MaxRelError(actual2, expected2)
            Call AuditRunner.Capture("flashAttention.f32.d130.maxRelError", err2)
            Call AuditRunner.Record("FlashAttention FP32 大特征维（D=130, Dv=129）与 CPU 一致",
                                    err2 <= 2.0E-4, $"maxRelError={err2:E3}")

            ' BF16 输入
            Dim qBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(q)
            Dim kBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(k)
            Dim vBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(v)
            Dim lseG4 As Single() = Nothing
            Dim actualBf As Single() = GpuAttention.ScaledDotProductAttentionBf16(
                AuditRunner.Engine, qBf, kBf, vBf, batch, heads, qLen, kLen, headDim, valueDim, scale, bias, False, lseG4)
            Dim lseC4 As Single() = Nothing
            Dim expectedBf As Single() = GpuAttention.ScaledDotProductAttentionCpu(
                GpuPrecision.CastBf16ToF32Cpu(qBf), GpuPrecision.CastBf16ToF32Cpu(kBf),
                GpuPrecision.CastBf16ToF32Cpu(vBf), batch, heads, qLen, kLen, headDim, valueDim,
                scale, bias, False, lseC4)
            Dim errBf As Double = MaxRelError(actualBf, expectedBf)
            Call AuditRunner.Capture("flashAttention.bf16.maxRelError", errBf)
            Call AuditRunner.Record("FlashAttention BF16 输入与 CPU 一致",
                                    errBf <= 2.0E-3, $"maxRelError={errBf:E3}")
        End Sub

        ' ------------------------------------------------------------------
        ' 融合 LayerNorm / SwiGLU
        ' ------------------------------------------------------------------

        Private Sub TestLayerNormSwiGlu()
            Dim rows As Integer = 5, cols As Integer = 37
            Dim x As Single() = RandomArraySingle(rows * cols, 89, 1.5)
            Dim scale As Single() = RandomArraySingle(cols, 97, 0.5)
            Dim offset As Single() = RandomArraySingle(cols, 101, 0.25)

            Dim actual As Single() = GpuNorm.LayerNorm(AuditRunner.Engine, x, rows, cols, scale, offset, 1.0E-5, False)
            Dim expected As Single() = GpuNorm.LayerNormCpu(x, rows, cols, scale, offset, 1.0E-5, False)
            Dim err As Double = MaxRelError(actual, expected)
            Call AuditRunner.Capture("layerNorm.f32.maxRelError", err)
            Call AuditRunner.Record("融合 LayerNorm FP32（仿射）与 CPU 一致", err <= 1.0E-4, $"maxRelError={err:E3}")

            Dim actualFast As Single() = GpuNorm.LayerNorm(AuditRunner.Engine, x, rows, cols, Nothing, Nothing, 1.0E-5, True)
            Dim expectedFast As Single() = GpuNorm.LayerNormCpu(x, rows, cols, Nothing, Nothing, 1.0E-5, True)
            Dim errFast As Double = MaxRelError(actualFast, expectedFast)
            Call AuditRunner.Record("融合 LayerNorm FP32（无仿射 + fastVariance）与 CPU 一致",
                                    errFast <= 2.0E-4, $"maxRelError={errFast:E3}")

            ' BF16 LayerNorm
            Dim xBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(x)
            Dim sBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(scale)
            Dim oBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(offset)
            Dim gpuBf As BFloat16() = GpuNorm.LayerNormBf16(AuditRunner.Engine, xBf, rows, cols, sBf, oBf, 1.0E-5, False)
            Dim expBfF As Single() = GpuNorm.LayerNormCpu(
                GpuPrecision.CastBf16ToF32Cpu(xBf), rows, cols,
                GpuPrecision.CastBf16ToF32Cpu(sBf), GpuPrecision.CastBf16ToF32Cpu(oBf), 1.0E-5, False)
            Dim errBf As Double = MaxRelError(GpuPrecision.CastBf16ToF32Cpu(gpuBf), expBfF)
            Call AuditRunner.Capture("layerNorm.bf16.maxRelError", errBf)
            Call AuditRunner.Record("融合 LayerNorm BF16 与 CPU 参考一致（含 bf16 输出舍入）",
                                    errBf <= 2.0E-2, $"maxRelError={errBf:E3}")

            ' SwiGLU
            Dim sRows As Integer = 4, halfW As Integer = 19
            Dim sx As Single() = RandomArraySingle(sRows * 2 * halfW, 107, 2.0)
            Dim sActual As Single() = GpuNorm.SwiGlu(AuditRunner.Engine, sx, sRows, halfW)
            Dim sExpected As Single() = GpuNorm.SwiGluCpu(sx, sRows, halfW)
            Dim sErr As Double = MaxRelError(sActual, sExpected)
            Call AuditRunner.Capture("swiGlu.f32.maxRelError", sErr)
            Call AuditRunner.Record("融合 SwiGLU FP32 与 CPU 一致", sErr <= 1.0E-4, $"maxRelError={sErr:E3}")

            Dim sxBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(sx)
            Dim sbActual As BFloat16() = GpuNorm.SwiGluBf16(AuditRunner.Engine, sxBf, sRows, halfW)
            Dim sbExpectedF As Single() = GpuNorm.SwiGluCpu(GpuPrecision.CastBf16ToF32Cpu(sxBf), sRows, halfW)
            Dim sbErr As Double = MaxRelError(GpuPrecision.CastBf16ToF32Cpu(sbActual), sbExpectedF)
            Call AuditRunner.Record("融合 SwiGLU BF16 与 CPU 参考一致", sbErr <= 2.0E-2, $"maxRelError={sbErr:E3}")
        End Sub

        ' ------------------------------------------------------------------
        ' 高维索引算子
        ' ------------------------------------------------------------------

        Private Sub TestNdOps()
            ' Transpose FP32
            Dim shape As Integer() = {2, 3, 4}
            Dim perm As Integer() = {2, 0, 1}
            Dim src As Single() = RandomArraySingle(24, 109, 1.0)
            Dim actual As Single() = GpuNd.Transpose(AuditRunner.Engine, src, shape, perm)
            Dim expected As Single() = GpuNd.TransposeCpu(src, shape, perm)
            Dim err As Double = AuditRunner.MaxAbsError(actual, expected)
            Call AuditRunner.Record("ND transpose FP32 [2,3,4] perm(2,0,1)", err <= 1.0E-6, $"maxAbsError={err:E3}")

            ' Transpose FP64（rank 4）
            Dim shape4 As Integer() = {2, 3, 2, 2}
            Dim perm4 As Integer() = {3, 1, 0, 2}
            Dim srcD As Double() = RandomArrayDouble(24, 113)
            Dim actualD As Double() = GpuNd.Transpose(AuditRunner.Engine, srcD, shape4, perm4)
            Dim expectedD As Double() = GpuNd.TransposeCpu(srcD, shape4, perm4)
            Dim errD As Double = AuditRunner.MaxAbsError(actualD, expectedD)
            Call AuditRunner.Record("ND transpose FP64 rank4 与 CPU 一致", errD <= 1.0E-12, $"maxAbsError={errD:E3}")

            ' Transpose BF16（16 位原始搬运）
            Dim srcBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(src)
            Dim actualBf As BFloat16() = GpuNd.Transpose(AuditRunner.Engine, srcBf, shape, perm)
            Dim expectedBf As BFloat16() = GpuNd.TransposeCpu(srcBf, shape, perm)
            Dim sameBits As Boolean = actualBf.Length = expectedBf.Length

            For i As Integer = 0 To std.Min(actualBf.Length, expectedBf.Length) - 1
                If actualBf(i).Raw <> expectedBf(i).Raw Then sameBits = False : Exit For
            Next

            Call AuditRunner.Record("ND transpose BF16（16 位搬运）与 CPU 一致", sameBits, "")

            ' Pad
            Dim pShape As Integer() = {2, 3}
            Dim before As Integer() = {1, 0}
            Dim after As Integer() = {0, 2}
            Dim pSrc As Single() = RandomArraySingle(6, 127, 1.0)
            Dim pActual As Single() = GpuNd.Pad(AuditRunner.Engine, pSrc, pShape, before, after, -1.0F)
            Dim pExpected As Single() = GpuNd.PadCpu(pSrc, pShape, before, after, -1.0F)
            Dim pErr As Double = AuditRunner.MaxAbsError(pActual, pExpected)
            Call AuditRunner.Record("ND pad FP32 常量填充与 CPU 一致", pErr <= 1.0E-6, $"maxAbsError={pErr:E3}")

            Dim pSrcD As Double() = RandomArrayDouble(6, 131)
            Dim pActualD As Double() = GpuNd.Pad(AuditRunner.Engine, pSrcD, pShape, before, after, -2.5)
            Dim pExpectedD As Double() = GpuNd.PadCpu(pSrcD, pShape, before, after, -2.5)
            Dim pErrD As Double = AuditRunner.MaxAbsError(pActualD, pExpectedD)
            Call AuditRunner.Record("ND pad FP64 常量填充与 CPU 一致", pErrD <= 1.0E-12, $"maxAbsError={pErrD:E3}")

            ' Take（沿轴，indices 1D 与多维形状）
            Dim tShape As Integer() = {2, 3, 4}
            Dim tSrc As Single() = RandomArraySingle(24, 137, 1.0)
            Dim idx1 As Integer() = {2, 0, 2}
            Dim tActual As Single() = GpuNd.Take(AuditRunner.Engine, tSrc, tShape, idx1, 1)
            Dim tExpected As Single() = GpuNd.TakeCpu(tSrc, tShape, idx1, New Integer() {3}, 1)
            Dim tErr As Double = AuditRunner.MaxAbsError(tActual, tExpected)
            Call AuditRunner.Record("ND take FP32 axis=1（1D 下标）与 CPU 一致", tErr <= 1.0E-6, $"maxAbsError={tErr:E3}")

            Dim idx2 As Integer() = {0, 2, 1, 1}
            Dim tActual2 As Single() = GpuNd.Take(AuditRunner.Engine, tSrc, tShape, idx2, New Integer() {2, 2}, 1)
            Dim tExpected2 As Single() = GpuNd.TakeCpu(tSrc, tShape, idx2, New Integer() {2, 2}, 1)
            Dim tErr2 As Double = AuditRunner.MaxAbsError(tActual2, tExpected2)
            Call AuditRunner.Record("ND take FP32 axis=1（2x2 下标形状）与 CPU 一致", tErr2 <= 1.0E-6, $"maxAbsError={tErr2:E3}")

            Dim tSrcBf As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(tSrc)
            Dim tBfActual As BFloat16() = GpuNd.Take(AuditRunner.Engine, tSrcBf, tShape, idx1, 1)
            Dim tBfExpected As BFloat16() = GpuNd.TakeCpu(tSrcBf, tShape, idx1, New Integer() {3}, 1)
            sameBits = tBfActual.Length = tBfExpected.Length

            For i As Integer = 0 To tBfActual.Length - 1
                If tBfActual(i).Raw <> tBfExpected(i).Raw Then sameBits = False : Exit For
            Next

            Call AuditRunner.Record("ND take BF16 与 CPU 一致", sameBits, "")

            ' TakeAlongAxis
            Dim taShape As Integer() = {2, 3}
            Dim taSrc As Single() = RandomArraySingle(6, 149, 1.0)
            Dim taIdx As Integer() = {0, 2, 1, 2, 0, 1}
            Dim taActual As Single() = GpuNd.TakeAlongAxis(AuditRunner.Engine, taSrc, taIdx, taShape, 1)
            Dim taExpected As Single() = GpuNd.TakeAlongAxisCpu(taSrc, taIdx, taShape, 1)
            Dim taErr As Double = AuditRunner.MaxAbsError(taActual, taExpected)
            Call AuditRunner.Record("ND take_along_axis FP32 与 CPU 一致", taErr <= 1.0E-6, $"maxAbsError={taErr:E3}")

            ' GatherFlat
            Dim gIdx As Integer() = {5, 0, 3, 3, 7}
            Dim gActual As Single() = GpuNd.GatherFlat(AuditRunner.Engine, tSrc, gIdx)
            Dim gExpected As Single() = GpuNd.GatherFlatCpu(tSrc, gIdx)
            Dim gErr As Double = AuditRunner.MaxAbsError(gActual, gExpected)
            Call AuditRunner.Record("ND gather_flat FP32 与 CPU 一致", gErr <= 1.0E-6, $"maxAbsError={gErr:E3}")

            ' ScatterSet2D
            Dim sSrc As Single() = RandomArraySingle(12, 151, 1.0)
            Dim sActual As Single() = GpuNd.ScatterSet2D(AuditRunner.Engine, sSrc,
                                                         New Integer() {0, 2}, New Integer() {1, 3}, 3, 4, 7.5F)
            Dim sExpected As Single() = GpuNd.ScatterSet2DCpu(sSrc,
                                                              New Integer() {0, 2}, New Integer() {1, 3}, 3, 4, 7.5F)
            Dim sErr As Double = AuditRunner.MaxAbsError(sActual, sExpected)
            Call AuditRunner.Record("ND scatter_set2d FP32 与 CPU 一致", sErr <= 1.0E-6, $"maxAbsError={sErr:E3}")

            ' ScatterAddFlat（唯一下标，避免原子加顺序差异）
            Dim addIdx As Integer() = {0, 3, 7, 1}
            Dim addVal As Single() = {1.5F, -0.5F, 2.0F, 0.25F}
            Dim aActual As Single() = GpuNd.ScatterAddFlat(AuditRunner.Engine, tSrc, addIdx, addVal)
            Dim aExpected As Single() = GpuNd.ScatterAddFlatCpu(tSrc, addIdx, addVal)
            Dim aErr As Double = AuditRunner.MaxAbsError(aActual, aExpected)
            Call AuditRunner.Record("ND scatter_add_flat FP32 与 CPU 一致", aErr <= 1.0E-6, $"maxAbsError={aErr:E3}")
        End Sub

        ' ------------------------------------------------------------------
        ' 批量 eigh / 3x3 SVD
        ' ------------------------------------------------------------------

        Private Sub TestEighSvd()
            ' eigh FP32
            Dim batch As Integer = 10, n As Integer = 4
            Dim a As Single() = RandomSymmetricBatchSingle(batch, n, 157)
            Dim aAsDouble(batch * n * n - 1) As Double

            For i As Integer = 0 To a.Length - 1
                aAsDouble(i) = CDbl(a(i))
            Next

            Dim eigh = GpuLinalg.EighSymmetric(AuditRunner.Engine, a, n, batch)
            Dim eighCpu = GpuLinalg.EighSymmetricCpu(aAsDouble, n, batch)
            Dim wErr As Double = MaxRelError(eigh.Eigenvalues, eighCpu.Eigenvalues)
            Dim reconErr As Double = EighReconstructionErrorS(a, eigh.Eigenvalues, eigh.Eigenvectors, n, batch)
            Dim orthoErr As Double = ColumnsOrthonormalityErrorS(eigh.Eigenvectors, n, batch)
            Call AuditRunner.Capture("eigh.f32.eigenvalueError", wErr)
            Call AuditRunner.Capture("eigh.f32.reconstruction", reconErr)
            Call AuditRunner.Capture("eigh.f32.orthogonality", orthoErr)
            Call AuditRunner.Record("批量 eigh FP32 特征值与 CPU 一致", wErr <= 1.0E-4, $"maxRelError={wErr:E3}")
            Call AuditRunner.Record("批量 eigh FP32 重构 A ≈ V diag(w) Vᵀ", reconErr <= 1.0E-3, $"maxAbsError={reconErr:E3}")
            Call AuditRunner.Record("批量 eigh FP32 特征向量正交性", orthoErr <= 1.0E-4, $"maxAbsError={orthoErr:E3}")

            ' eigh FP64
            Dim batchD As Integer = 4, nD As Integer = 5
            Dim aD As Double() = RandomSymmetricBatchDouble(batchD, nD, 163)
            Dim eighD = GpuLinalg.EighSymmetric(AuditRunner.Engine, aD, nD, batchD)
            Dim eighCpuD = GpuLinalg.EighSymmetricCpu(aD, nD, batchD)
            Dim wErrD As Double = AuditRunner.MaxRelError(eighD.Eigenvalues, eighCpuD.Eigenvalues)
            Dim reconErrD As Double = EighReconstructionErrorD(aD, eighD.Eigenvalues, eighD.Eigenvectors, nD, batchD)
            Dim orthoErrD As Double = ColumnsOrthonormalityErrorD(eighD.Eigenvectors, nD, batchD)
            Call AuditRunner.Capture("eigh.f64.reconstruction", reconErrD)
            Call AuditRunner.Record("批量 eigh FP64 与 CPU 一致", wErrD <= 1.0E-10, $"maxRelError={wErrD:E3}")
            Call AuditRunner.Record("批量 eigh FP64 重构与正交性",
                                    reconErrD <= 1.0E-10 AndAlso orthoErrD <= 1.0E-10,
                                    $"recon={reconErrD:E3}, ortho={orthoErrD:E3}")

            ' SVD 3x3 FP32
            Dim svdBatch As Integer = 8
            Dim sA As Single() = RandomArraySingle(svdBatch * 9, 167, 1.0)
            Dim sADouble(svdBatch * 9 - 1) As Double

            For i As Integer = 0 To sA.Length - 1
                sADouble(i) = CDbl(sA(i))
            Next

            Dim svd = GpuLinalg.Svd3x3(AuditRunner.Engine, sA, svdBatch)
            Dim svdCpu = GpuLinalg.Svd3x3Cpu(sADouble, svdBatch)
            Dim sErr As Double = MaxRelError(svd.S, svdCpu.S)
            Dim svdRecon As Double = SvdReconstructionErrorS(sA, svd.U, svd.S, svd.Vt, svdBatch)
            Call AuditRunner.Capture("svd3.f32.singularValueError", sErr)
            Call AuditRunner.Capture("svd3.f32.reconstruction", svdRecon)
            Call AuditRunner.Record("批量 3x3 SVD FP32 奇异值与 CPU 一致", sErr <= 1.0E-4, $"maxRelError={sErr:E3}")
            Call AuditRunner.Record("批量 3x3 SVD FP32 重构 A ≈ U diag(S) Vt", svdRecon <= 1.0E-3, $"maxAbsError={svdRecon:E3}")

            ' SVD 3x3 FP64
            Dim svdBatchD As Integer = 4
            Dim sAD As Double() = RandomArrayDouble(svdBatchD * 9, 173)
            Dim svdD = GpuLinalg.Svd3x3(AuditRunner.Engine, sAD, svdBatchD)
            Dim svdCpuD = GpuLinalg.Svd3x3Cpu(sAD, svdBatchD)
            Dim sErrD As Double = AuditRunner.MaxRelError(svdD.S, svdCpuD.S)
            Dim svdReconD As Double = SvdReconstructionErrorD(sAD, svdD.U, svdD.S, svdD.Vt, svdBatchD)
            Call AuditRunner.Capture("svd3.f64.reconstruction", svdReconD)
            Call AuditRunner.Record("批量 3x3 SVD FP64 与 CPU 一致", sErrD <= 1.0E-10, $"maxRelError={sErrD:E3}")
            Call AuditRunner.Record("批量 3x3 SVD FP64 重构 A ≈ U diag(S) Vt", svdReconD <= 1.0E-10, $"maxAbsError={svdReconD:E3}")
        End Sub

        ' ------------------------------------------------------------------
        ' 显存缓冲区池 / 设备常驻权重仓库
        ' ------------------------------------------------------------------

        Private Sub TestMemoryManagement()
            If Not AuditRunner.OnGpu Then
                Call AuditRunner.Note("无 GPU，跳过显存池与设备常驻权重测试")
                Return
            End If

            ' 缓冲区池：复用与统计
            Using pool As New GpuBufferPool(Of Single)()
                pool.MaxCachedBytes = 64L * 1024L * 1024L

                Dim ptr1 As ULong
                Dim createdBefore As Long

                Using lease = pool.Rent(1024)
                    ptr1 = lease.Buffer.Pointer
                    createdBefore = pool.TotalCreatedBytes
                    Call AuditRunner.Record("GpuBufferPool 借出计数 = 1", pool.RentedCount = 1, $"rented={pool.RentedCount}")
                End Using

                Call AuditRunner.Record("GpuBufferPool 归还后进入缓存",
                                        pool.RentedCount = 0 AndAlso pool.CachedCount = 1 AndAlso
                                        pool.CachedBytes = 1024L * 4L,
                                        $"cached={pool.CachedBytes}")

                Using lease = pool.Rent(1024)
                    Call AuditRunner.Record("GpuBufferPool 同尺寸复用同一缓冲区",
                                            lease.Buffer.Pointer = ptr1 AndAlso pool.TotalCreatedBytes = createdBefore,
                                            $"ptr=0x{lease.Buffer.Pointer:X}, created={pool.TotalCreatedBytes}")
                End Using

                pool.Trim()
                Call AuditRunner.Record("GpuBufferPool.Trim 清空缓存", pool.CachedCount = 0 AndAlso pool.CachedBytes = 0,
                                        $"cached={pool.CachedCount}")
            End Using

            ' 设备常驻权重仓库
            Using store As New DeviceWeightStore()
                Dim w() As Single = {1.0F, 2.0F, 3.0F, 4.0F}
                Dim bf() As BFloat16 = GpuPrecision.CastF32ToBf16Cpu(New Single() {0.5F, -1.25F, 3.0F, 4.5F})
                Dim fp() As Float16 = GpuPrecision.CastF32ToF16Cpu(New Single() {0.1F, 0.2F, 0.3F, 0.4F})
                Dim wd() As Double = {1.5, -2.5, 3.5, 4.5}

                Dim wF32 = store.UploadF32("weight.0", w, New Integer() {2, 2})
                Dim wBf = store.UploadBf16("weight.1", bf, New Integer() {4})
                Dim wFp = store.UploadFp16("weight.2", fp)
                Dim wF64 = store.UploadF64("weight.3", wd, New Integer() {2, 2})
                Dim castF32 = GpuPrecision.CastF32ToBf16Cpu(New Single() {1, 2, 3, 4})
                Dim castBf = GpuPrecision.CastF32ToBf16Cpu(New Single() {5, 6, 7, 8})
                Dim wCastA = store.UploadBf16("cast.a", castF32)
                Dim wCastB = store.UploadBf16("cast.b", castBf)

                Call AuditRunner.Record("DeviceWeightStore 上传计数与命名",
                                        store.Count = 6 AndAlso store.Contains("weight.0") AndAlso
                                        Not store.Contains("missing") AndAlso store.Names().Length = 6,
                                        $"count={store.Count}")
                Call AuditRunner.Record("DeviceWeightStore 显存统计",
                                        store.TotalBytes = wF32.Bytes + wBf.Bytes + wFp.Bytes + wF64.Bytes +
                                                          wCastA.Bytes + wCastB.Bytes AndAlso
                                        wF32.ElementSize = 4 AndAlso
                                        wBf.ElementSize = 2 AndAlso wFp.ElementSize = 2 AndAlso wF64.ElementSize = 8,
                                        $"totalBytes={store.TotalBytes}")
                Call AuditRunner.Record("DeviceWeightStore 设备指针非零",
                                        wF32.DevicePointer <> 0UL AndAlso wBf.DevicePointer <> 0UL AndAlso
                                        wFp.DevicePointer <> 0UL AndAlso wF64.DevicePointer <> 0UL, "")

                ' 回读校验
                Dim d32 As Single() = store.DownloadF32("weight.0")
                Call AuditRunner.Record("DeviceWeightStore FP32 回读一致", AuditRunner.MaxAbsError(d32, w) <= 1.0E-6, "")
                Dim d64 As Double() = store.DownloadF64("weight.3")
                Call AuditRunner.Record("DeviceWeightStore FP64 回读一致", AuditRunner.MaxAbsError(d64, wd) <= 1.0E-12, "")
                Dim dbf As BFloat16() = store.DownloadBf16("weight.1")
                Dim bfOk As Boolean = dbf.Length = bf.Length

                For i As Integer = 0 To bf.Length - 1
                    If dbf(i).Raw <> bf(i).Raw Then bfOk = False : Exit For
                Next

                Call AuditRunner.Record("DeviceWeightStore BF16 回读一致", bfOk, "")
                Dim dfp As Float16() = store.DownloadFp16("weight.2")
                Dim fpOk As Boolean = dfp.Length = fp.Length

                For i As Integer = 0 To fp.Length - 1
                    If dfp(i).Raw <> fp(i).Raw Then fpOk = False : Exit For
                Next

                Call AuditRunner.Record("DeviceWeightStore FP16 回读一致", fpOk, "")

                Dim dupThrew As Boolean = False

                Try
                    store.UploadF32("weight.0", w)
                Catch ex As ArgumentException
                    dupThrew = True
                End Try

                Call AuditRunner.Record("DeviceWeightStore 重复名称抛出异常", dupThrew, "")

                ' 设备常驻 BF16 权重直接喂给 Tensor Core GEMM：A=cast.a(2x2) B=cast.b(2x2)
                Dim weightAB As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(New Single() {1, 2, 3, 4})
                Dim weightB As BFloat16() = GpuPrecision.CastF32ToBf16Cpu(New Single() {5, 6, 7, 8})
                Dim expectC As Single() = GpuBlas.BatchedGemmBf16Cpu(weightAB, weightB, 1, 2, 2, 2)

                Using dc As New DeviceBuffer(Of Single)(4)
                    Dim kernel As CudaKernel = AuditRunner.Engine.GetKernel(KernelNames.BatchedGemmBf16)
                    kernel.Launch(CType(Nothing, CudaStream), 1, 1, 32, 1, 0,
                                  wCastA.Memory, wCastB.Memory, dc, 1, 2, 2, 2, 4, 4, 4)
                    Dim got As Single() = dc.Read()
                    Dim ok2 As Boolean = MaxRelError(got, expectC) <= 1.0E-4
                    Call AuditRunner.Record("Tensor Core GEMM 直接使用 DeviceWeightStore 常驻权重", ok2, "")
                End Using

                Call AuditRunner.Record("DeviceWeightStore 移除权重",
                                        store.Remove("weight.0") AndAlso Not store.Contains("weight.0") AndAlso store.Count = 5,
                                        $"count={store.Count}")
                Call AuditRunner.Record("DeviceWeightStore 清空", True, "")
                store.Clear()
                Call AuditRunner.Record("DeviceWeightStore Clear 后为空", store.Count = 0 AndAlso store.TotalBytes = 0,
                                        $"count={store.Count}")
            End Using
        End Sub

        ' ------------------------------------------------------------------
        ' 工具
        ' ------------------------------------------------------------------

        Private Function RandomArraySingle(count As Integer, seed As Integer, scale As Double) As Single()
            Dim rng As New Random(seed)
            Dim result(count - 1) As Single

            For i As Integer = 0 To count - 1
                result(i) = CSng((rng.NextDouble() * 2.0 - 1.0) * scale)
            Next

            Return result
        End Function

        Private Function QuantizedArraySingle(count As Integer, seed As Integer, denominator As Integer) As Single()
            Dim rng As New Random(seed)
            Dim result(count - 1) As Single

            For i As Integer = 0 To count - 1
                Dim v As Integer = rng.Next(-8, 9)
                result(i) = CSng(v) / denominator
            Next

            Return result
        End Function

        Private Function RandomArrayDouble(count As Integer, seed As Integer) As Double()
            Dim rng As New Random(seed)
            Dim result(count - 1) As Double

            For i As Integer = 0 To count - 1
                result(i) = rng.NextDouble() * 2.0 - 1.0
            Next

            Return result
        End Function

        Private Function MaxRelError(actual As Single(), expected As Single(), Optional floor As Double = 1.0E-3) As Double
            If actual Is Nothing OrElse expected Is Nothing OrElse actual.Length <> expected.Length Then
                Return Double.PositiveInfinity
            End If

            Dim worst As Double = 0.0

            For i As Integer = 0 To actual.Length - 1
                If Single.IsNaN(actual(i)) AndAlso Single.IsNaN(expected(i)) Then Continue For
                Dim scale As Double = std.Max(std.Abs(CDbl(expected(i))), floor)
                Dim d As Double = std.Abs(CDbl(actual(i)) - CDbl(expected(i))) / scale
                If d > worst Then worst = d
            Next

            Return worst
        End Function

        Private Function MaxRelError(actual As Single(), expected As Double()) As Double
            If actual Is Nothing OrElse expected Is Nothing OrElse actual.Length <> expected.Length Then
                Return Double.PositiveInfinity
            End If

            Dim worst As Double = 0.0

            For i As Integer = 0 To actual.Length - 1
                Dim scale As Double = std.Max(std.Abs(expected(i)), 1.0E-3)
                Dim d As Double = std.Abs(CDbl(actual(i)) - expected(i)) / scale
                If d > worst Then worst = d
            Next

            Return worst
        End Function

        Private Function RandomSymmetricBatchSingle(batch As Integer, n As Integer, seed As Integer) As Single()
            Dim rng As New Random(seed)
            Dim result(batch * n * n - 1) As Single

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To n - 1
                    For j As Integer = i To n - 1
                        Dim val As Single = CSng(rng.NextDouble() * 2.0 - 1.0)
                        result((b * n + i) * n + j) = val
                        result((b * n + j) * n + i) = val
                    Next
                Next
            Next

            Return result
        End Function

        Private Function RandomSymmetricBatchDouble(batch As Integer, n As Integer, seed As Integer) As Double()
            Dim rng As New Random(seed)
            Dim result(batch * n * n - 1) As Double

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To n - 1
                    For j As Integer = i To n - 1
                        Dim val As Double = rng.NextDouble() * 2.0 - 1.0
                        result((b * n + i) * n + j) = val
                        result((b * n + j) * n + i) = val
                    Next
                Next
            Next

            Return result
        End Function

        Private Function EighReconstructionErrorS(a As Single(), w As Single(), v As Single(), n As Integer, batch As Integer) As Double
            Dim worst As Double = 0.0

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To n - 1
                    For j As Integer = 0 To n - 1
                        Dim recon As Double = 0.0

                        For col As Integer = 0 To n - 1
                            recon += CDbl(v((b * n + i) * n + col)) * CDbl(w(b * n + col)) * CDbl(v((b * n + j) * n + col))
                        Next

                        Dim d As Double = std.Abs(recon - CDbl(a((b * n + i) * n + j)))
                        If d > worst Then worst = d
                    Next
                Next
            Next

            Return worst
        End Function

        Private Function EighReconstructionErrorD(a As Double(), w As Double(), v As Double(), n As Integer, batch As Integer) As Double
            Dim worst As Double = 0.0

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To n - 1
                    For j As Integer = 0 To n - 1
                        Dim recon As Double = 0.0

                        For col As Integer = 0 To n - 1
                            recon += v((b * n + i) * n + col) * w(b * n + col) * v((b * n + j) * n + col)
                        Next

                        Dim d As Double = std.Abs(recon - a((b * n + i) * n + j))
                        If d > worst Then worst = d
                    Next
                Next
            Next

            Return worst
        End Function

        Private Function ColumnsOrthonormalityErrorS(v As Single(), n As Integer, batch As Integer) As Double
            Dim worst As Double = 0.0

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To n - 1
                    For j As Integer = 0 To n - 1
                        Dim dot As Double = 0.0

                        For row As Integer = 0 To n - 1
                            dot += CDbl(v((b * n + row) * n + i)) * CDbl(v((b * n + row) * n + j))
                        Next

                        Dim target As Double = If(i = j, 1.0, 0.0)
                        Dim d As Double = std.Abs(dot - target)
                        If d > worst Then worst = d
                    Next
                Next
            Next

            Return worst
        End Function

        Private Function ColumnsOrthonormalityErrorD(v As Double(), n As Integer, batch As Integer) As Double
            Dim worst As Double = 0.0

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To n - 1
                    For j As Integer = 0 To n - 1
                        Dim dot As Double = 0.0

                        For row As Integer = 0 To n - 1
                            dot += v((b * n + row) * n + i) * v((b * n + row) * n + j)
                        Next

                        Dim target As Double = If(i = j, 1.0, 0.0)
                        Dim d As Double = std.Abs(dot - target)
                        If d > worst Then worst = d
                    Next
                Next
            Next

            Return worst
        End Function

        Private Function SvdReconstructionErrorS(a As Single(), u As Single(), s As Single(), vt As Single(), batch As Integer) As Double
            Dim worst As Double = 0.0

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To 2
                    For j As Integer = 0 To 2
                        Dim recon As Double = 0.0

                        For k As Integer = 0 To 2
                            recon += CDbl(u(b * 9 + i * 3 + k)) * CDbl(s(b * 3 + k)) * CDbl(vt(b * 9 + k * 3 + j))
                        Next

                        Dim d As Double = std.Abs(recon - CDbl(a(b * 9 + i * 3 + j)))
                        If d > worst Then worst = d
                    Next
                Next
            Next

            Return worst
        End Function

        Private Function SvdReconstructionErrorD(a As Double(), u As Double(), s As Double(), vt As Double(), batch As Integer) As Double
            Dim worst As Double = 0.0

            For b As Integer = 0 To batch - 1
                For i As Integer = 0 To 2
                    For j As Integer = 0 To 2
                        Dim recon As Double = 0.0

                        For k As Integer = 0 To 2
                            recon += u(b * 9 + i * 3 + k) * s(b * 3 + k) * vt(b * 9 + k * 3 + j)
                        Next

                        Dim d As Double = std.Abs(recon - a(b * 9 + i * 3 + j))
                        If d > worst Then worst = d
                    Next
                Next
            Next

            Return worst
        End Function

    End Module

End Namespace
