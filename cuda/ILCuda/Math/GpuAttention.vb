' ---------------------------------------------------------------------------
'  Math/GpuAttention.vb
'
'  内存高效注意力（Flash Attention 前向）：
'    Q [B, H, Nq, D]，K [B, H, Nk, D]，V [B, H, Nk, Dv]
'    可选加法偏置 bias [B, H, Nq, Nk]（含掩码，AF3 中为 pair_logits + 1e9*(mask-1)）
'    可选 causal；输出 O [B, H, Nq, Dv]（单精度），可选 LSE [B, H, Nq]
'
'  不物化 Nq x Nk 注意力概率矩阵（除非传入 bias）；支持 FP32 与 BF16 输入。
'  内核：Kernels\ai_accel.cu 的 ilcudaFlashAttentionF32/Bf16Kernel。
' ---------------------------------------------------------------------------

Imports Microsoft.VisualBasic.Computing.ILCuda.Precision
Imports Microsoft.VisualBasic.Computing.ILCuda.Runtime

Namespace Math

    ''' <summary>Flash Attention 前向（GPU + CPU 参考）。</summary>
    Public Module GpuAttention

        Private Const MaxAttnDim As Integer = 512

        ''' <summary>
        ''' 缩放点积注意力（FP32 输入/输出）。
        ''' </summary>
        ''' <param name="scale">缩放因子；&lt;= 0 时取 1/sqrt(headDim)</param>
        ''' <param name="bias">可选加法偏置 [batch*heads*qLen*kLen]</param>
        Public Function ScaledDotProductAttention(engine As CudaEngine,
                                                  q As Single(), k As Single(), v As Single(),
                                                  batch As Integer, heads As Integer,
                                                  qLen As Integer, kLen As Integer,
                                                  headDim As Integer, valueDim As Integer,
                                                  Optional scale As Double = 0,
                                                  Optional bias As Single() = Nothing,
                                                  Optional causal As Boolean = False,
                                                  Optional ByRef lse As Single() = Nothing) As Single()
            ValidateShapes(q.Length, k.Length, v.Length,
                           If(bias Is Nothing, 0, bias.Length),
                           batch, heads, qLen, kLen, headDim, valueDim, hasBias:=(bias IsNot Nothing))
            If scale <= 0 Then scale = 1.0 / System.Math.Sqrt(headDim)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.FlashAttentionF32) Then
                Return ScaledDotProductAttentionCpu(q, k, v, batch, heads, qLen, kLen, headDim, valueDim,
                                                    scale, bias, causal, lse)
            End If

            Using dq As New DeviceBuffer(Of Single)(q.Length),
                  dk As New DeviceBuffer(Of Single)(k.Length),
                  dv As New DeviceBuffer(Of Single)(v.Length),
                  dout As New DeviceBuffer(Of Single)(batch * heads * qLen * valueDim),
                  dlse As New DeviceBuffer(Of Single)(batch * heads * qLen)

                dq.Write(q)
                dk.Write(k)
                dv.Write(v)

                Dim dbias As DeviceBuffer(Of Single) = Nothing
                If bias IsNot Nothing Then
                    dbias = New DeviceBuffer(Of Single)(bias.Length)
                    dbias.Write(bias)
                End If

                Try
                    ScaledDotProductAttention(engine, dq, dk, dv, dbias, dout, dlse,
                                              batch, heads, qLen, kLen, headDim, valueDim, scale, causal)

                    lse = dlse.Read()

                    Return dout.Read()
                Finally
                    If dbias IsNot Nothing Then dbias.Dispose()
                End Try
            End Using
        End Function

        ''' <summary>设备端 Flash Attention（FP32 输入/输出）。bias/lse 可为 Nothing。</summary>
        Public Sub ScaledDotProductAttention(engine As CudaEngine,
                                             q As DeviceBuffer(Of Single), k As DeviceBuffer(Of Single), v As DeviceBuffer(Of Single),
                                             bias As DeviceBuffer(Of Single),
                                             o As DeviceBuffer(Of Single), lse As DeviceBuffer(Of Single),
                                             batch As Integer, heads As Integer,
                                             qLen As Integer, kLen As Integer,
                                             headDim As Integer, valueDim As Integer,
                                             scale As Double, causal As Boolean,
                                             Optional stream As CudaStream = Nothing)
            If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))
            If q Is Nothing OrElse k Is Nothing OrElse v Is Nothing OrElse o Is Nothing Then
                Throw New ArgumentNullException("注意力输入/输出设备缓冲不能为空")
            End If

            LaunchAttention(engine, KernelNames.FlashAttentionF32, q, k, v, bias, o, lse,
                            batch, heads, qLen, kLen, headDim, valueDim, scale, causal, stream)
        End Sub

        ''' <summary>
        ''' 缩放点积注意力（BF16 输入，F32 输出）。
        ''' </summary>
        Public Function ScaledDotProductAttentionBf16(engine As CudaEngine,
                                                      q As BFloat16(), k As BFloat16(), v As BFloat16(),
                                                      batch As Integer, heads As Integer,
                                                      qLen As Integer, kLen As Integer,
                                                      headDim As Integer, valueDim As Integer,
                                                      Optional scale As Double = 0,
                                                      Optional bias As Single() = Nothing,
                                                      Optional causal As Boolean = False,
                                                      Optional ByRef lse As Single() = Nothing) As Single()
            ValidateShapes(q.Length, k.Length, v.Length,
                           If(bias Is Nothing, 0, bias.Length),
                           batch, heads, qLen, kLen, headDim, valueDim, hasBias:=(bias IsNot Nothing))
            If scale <= 0 Then scale = 1.0 / System.Math.Sqrt(headDim)

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.FlashAttentionBf16) Then
                Dim qf As Single() = GpuPrecision.CastBf16ToF32Cpu(q)
                Dim kf As Single() = GpuPrecision.CastBf16ToF32Cpu(k)
                Dim vf As Single() = GpuPrecision.CastBf16ToF32Cpu(v)
                Return ScaledDotProductAttentionCpu(qf, kf, vf, batch, heads, qLen, kLen, headDim, valueDim,
                                                    scale, bias, causal, lse)
            End If

            Using dq As New DeviceBuffer(Of BFloat16)(q.Length),
                  dk As New DeviceBuffer(Of BFloat16)(k.Length),
                  dv As New DeviceBuffer(Of BFloat16)(v.Length),
                  dout As New DeviceBuffer(Of Single)(batch * heads * qLen * valueDim),
                  dlse As New DeviceBuffer(Of Single)(batch * heads * qLen)

                dq.Write(q)
                dk.Write(k)
                dv.Write(v)

                Dim dbias As DeviceBuffer(Of Single) = Nothing
                If bias IsNot Nothing Then
                    dbias = New DeviceBuffer(Of Single)(bias.Length)
                    dbias.Write(bias)
                End If

                Try
                    LaunchAttention(engine, KernelNames.FlashAttentionBf16, dq, dk, dv, dbias, dout, dlse,
                                    batch, heads, qLen, kLen, headDim, valueDim, scale, causal,
                                    CType(Nothing, CudaStream))

                    lse = dlse.Read()
                    Return dout.Read()
                Finally
                    If dbias IsNot Nothing Then dbias.Dispose()
                End Try
            End Using
        End Function

        Private Sub LaunchAttention(engine As CudaEngine, kernelName As String,
                                    q As DeviceMemory, k As DeviceMemory, v As DeviceMemory,
                                    bias As DeviceMemory, o As DeviceMemory, lse As DeviceMemory,
                                    batch As Integer, heads As Integer,
                                    qLen As Integer, kLen As Integer,
                                    headDim As Integer, valueDim As Integer,
                                    scale As Double, causal As Boolean,
                                    stream As CudaStream)
            If batch <= 0 OrElse heads <= 0 OrElse qLen <= 0 OrElse kLen <= 0 Then
                Throw New ArgumentOutOfRangeException("batch/heads/qLen/kLen 必须为正数")
            End If
            If headDim <= 0 OrElse headDim > MaxAttnDim Then
                Throw New ArgumentOutOfRangeException(NameOf(headDim), $"headDim 必须在 1..{MaxAttnDim} 之间")
            End If
            If valueDim <= 0 OrElse valueDim > MaxAttnDim Then
                Throw New ArgumentOutOfRangeException(NameOf(valueDim), $"valueDim 必须在 1..{MaxAttnDim} 之间")
            End If

            Dim bh As Integer = batch * heads
            If bh > 65535 Then
                Throw New NotSupportedException($"batch*heads={bh} 超过 gridY 上限 65535")
            End If

            Dim kernel As CudaKernel = engine.GetKernel(kernelName)
            Dim biasArg As Object = bias
            Dim lseArg As Object = lse

            kernel.Launch(stream, qLen, bh, 128, 1, 0,
                          q, k, v, biasArg, o, lseArg,
                          qLen, kLen, headDim, valueDim,
                          CSng(scale), If(bias Is Nothing, 0, 1), If(causal, 1, 0))
        End Sub

        ''' <summary>Flash Attention 的 CPU 参考实现（双精度计算，返回 F32）。</summary>
        Public Function ScaledDotProductAttentionCpu(q As Single(), k As Single(), v As Single(),
                                                     batch As Integer, heads As Integer,
                                                     qLen As Integer, kLen As Integer,
                                                     headDim As Integer, valueDim As Integer,
                                                     scale As Double,
                                                     bias As Single(),
                                                     causal As Boolean,
                                                     ByRef lse As Single()) As Single()
            Dim bh As Integer = batch * heads
            Dim out(bh * qLen * valueDim - 1) As Single
            Dim lseOut(bh * qLen - 1) As Single
            Dim logits(kLen - 1) As Double

            For bhi As Integer = 0 To bh - 1
                For qi As Integer = 0 To qLen - 1
                    Dim maxLogit As Double = Double.NegativeInfinity
                    Dim qOffset As Integer = (bhi * qLen + qi) * headDim

                    For ki As Integer = 0 To kLen - 1
                        If causal AndAlso ki > qi Then
                            logits(ki) = Double.NegativeInfinity
                            Continue For
                        End If

                        Dim dot As Double = 0.0
                        Dim kOffset As Integer = (bhi * kLen + ki) * headDim

                        For d As Integer = 0 To headDim - 1
                            dot += CDbl(q(qOffset + d)) * CDbl(k(kOffset + d))
                        Next

                        Dim s As Double = dot * scale

                        If bias IsNot Nothing Then
                            s += CDbl(bias((bhi * qLen + qi) * kLen + ki))
                        End If

                        logits(ki) = s
                        If s > maxLogit Then maxLogit = s
                    Next

                    Dim sumExp As Double = 0.0

                    For ki As Integer = 0 To kLen - 1
                        Dim e As Double = If(Double.IsNegativeInfinity(logits(ki)), 0.0, System.Math.Exp(logits(ki) - maxLogit))
                        logits(ki) = e
                        sumExp += e
                    Next

                    lseOut(bhi * qLen + qi) = If(sumExp > 0.0, maxLogit + System.Math.Log(sumExp), Double.NegativeInfinity)

                    For d As Integer = 0 To valueDim - 1
                        Dim acc As Double = 0.0

                        For ki As Integer = 0 To kLen - 1
                            Dim w As Double = If(sumExp > 0.0, logits(ki) / sumExp, 0.0)
                            acc += w * CDbl(v((bhi * kLen + ki) * valueDim + d))
                        Next

                        out((bhi * qLen + qi) * valueDim + d) = CSng(acc)
                    Next
                Next
            Next

            lse = lseOut
            Return out
        End Function

        Private Sub ValidateShapes(lenQ As Integer, lenK As Integer, lenV As Integer, lenBias As Integer,
                                   batch As Integer, heads As Integer,
                                   qLen As Integer, kLen As Integer,
                                   headDim As Integer, valueDim As Integer,
                                   hasBias As Boolean)
            If batch <= 0 OrElse heads <= 0 OrElse qLen <= 0 OrElse kLen <= 0 Then
                Throw New ArgumentOutOfRangeException("batch/heads/qLen/kLen 必须为正数")
            End If
            If headDim <= 0 OrElse headDim > MaxAttnDim Then
                Throw New ArgumentOutOfRangeException(NameOf(headDim))
            End If
            If valueDim <= 0 OrElse valueDim > MaxAttnDim Then
                Throw New ArgumentOutOfRangeException(NameOf(valueDim))
            End If

            Dim bh As Integer = batch * heads

            If lenQ <> bh * qLen * headDim Then Throw New ArgumentException("Q 长度与 [batch, heads, qLen, headDim] 不一致")
            If lenK <> bh * kLen * headDim Then Throw New ArgumentException("K 长度与 [batch, heads, kLen, headDim] 不一致")
            If lenV <> bh * kLen * valueDim Then Throw New ArgumentException("V 长度与 [batch, heads, kLen, valueDim] 不一致")

            If hasBias AndAlso lenBias <> bh * qLen * kLen Then
                Throw New ArgumentException("bias 长度与 [batch, heads, qLen, kLen] 不一致")
            End If
        End Sub

        Private Function HasKernel(engine As CudaEngine, name As String) As Boolean
            Dim kernel As CudaKernel = Nothing
            Return engine.TryGetKernel(name, kernel)
        End Function

    End Module

End Namespace
