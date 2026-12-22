' ------------------------------------------------------------------------
' 双精度线性代数的主机封装（ILCuda）
'
' 覆盖复现 CellularAI 残差模型所需的两个原语：
'   * GEMM（带 transA / transB 标志）：随机化 SVD 的 A·Ω、AᵀQ、投影与重构
'   * economy QR：随机化范围查找里的正交化步骤
'
' l x l 的小规模对称特征分解刻意留在主机：单 block 的 Jacobi 扫掠在 GPU 上
' 反而比 CPU 慢一个量级，而 l <= 168 时 CPU 是微秒级。
'
' 所有入口都带 CPU 参考实现（回退 + 审计基准）。
' ------------------------------------------------------------------------

Imports std = System.Math
Imports Microsoft.VisualBasic.Computing.ILCuda.Runtime

Namespace Math

    ''' <summary>双精度矩阵乘、矩阵-向量乘与 economy QR</summary>
    Public Module GpuLinalg

        ''' <summary>GEMM 的分块尺寸（必须与 linalg.cu 的 ILCUDA_GEMM_TILE 一致）</summary>
        Public Const GemmTile As Integer = 16

        ''' <summary>QR 内核的 block 尺寸（必须与 linalg.cu 的 ILCUDA_QR_BLOCK 一致）</summary>
        Public Const QrBlockSize As Integer = 512

        ''' <summary>低于该规模直接走 CPU</summary>
        Public Const MinGpuElements As Integer = 4096

        ' ==================================================================
        ' GEMM
        ' ==================================================================

        ''' <summary>
        ''' C(m x n) = op(A) * op(B)。
        ''' <paramref name="transA"/> 为真时 A 以 k x m 存放，为假时以 m x k 存放；
        ''' <paramref name="transB"/> 同理（k x n / n x k）。
        ''' </summary>
        Public Sub Gemm(engine As CudaEngine,
                        a As DeviceBuffer(Of Double),
                        b As DeviceBuffer(Of Double),
                        c As DeviceBuffer(Of Double),
                        m As Integer,
                        n As Integer,
                        k As Integer,
                        transA As Boolean,
                        transB As Boolean,
                        Optional stream As CudaStream = Nothing)
            If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))

            RequireSize("A", a, If(transA, k * m, m * k))
            RequireSize("B", b, If(transB, n * k, k * n))
            RequireSize("C", c, m * n)

            Dim config = LaunchPlanner.For2D(m, n, GemmTile, GemmTile, 0)

            engine.GetKernel(KernelNames.GemmF64).Launch(
                stream, config, a, b, c, m, n, k, If(transA, 1, 0), If(transB, 1, 0))
        End Sub

        ''' <summary>主机数组入口：C(m x n) = op(A) * op(B)。</summary>
        Public Function Gemm(engine As CudaEngine,
                             a As Double(),
                             b As Double(),
                             m As Integer,
                             n As Integer,
                             k As Integer,
                             Optional transA As Boolean = False,
                             Optional transB As Boolean = False) As Double()
            If a Is Nothing Then Throw New ArgumentNullException(NameOf(a))
            If b Is Nothing Then Throw New ArgumentNullException(NameOf(b))
            If m <= 0 OrElse n <= 0 OrElse k <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(m))

            If Not CanUseGpu(engine, CLng(m) * n * k, KernelNames.GemmF64) Then
                Return GemmCpu(a, b, m, n, k, transA, transB)
            End If

            Using deviceA As New DeviceBuffer(Of Double)(a.Length),
                  deviceB As New DeviceBuffer(Of Double)(b.Length),
                  deviceC As New DeviceBuffer(Of Double)(m * n)

                deviceA.Write(a)
                deviceB.Write(b)

                Gemm(engine, deviceA, deviceB, deviceC, m, n, k, transA, transB)

                Return deviceC.Read()
            End Using
        End Function

        ' ==================================================================
        ' GEMV
        ' ==================================================================

        ''' <summary>y(m) = A(m x k) * x(k)。</summary>
        Public Function Gemv(engine As CudaEngine, a As Double(), x As Double(),
                             m As Integer, k As Integer) As Double()
            If a Is Nothing Then Throw New ArgumentNullException(NameOf(a))
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If m <= 0 OrElse k <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(m))
            If a.Length <> m * k Then Throw New ArgumentException($"A 长度 {a.Length} 与 [{m} x {k}] 不一致")
            If x.Length <> k Then Throw new ArgumentException($"x 长度 {x.Length} 与 {k} 不一致")

            If Not CanUseGpu(engine, CLng(m) * k, KernelNames.GemvF64) Then
                Return GemvCpu(a, x, m, k)
            End If

            Using deviceA As New DeviceBuffer(Of Double)(a.Length),
                  deviceX As New DeviceBuffer(Of Double)(k),
                  deviceY As New DeviceBuffer(Of Double)(m)

                deviceA.Write(a)
                deviceX.Write(x)

                engine.GetKernel(KernelNames.GemvF64).Launch(
                    m, 1, GpuBlas.GemvBlockSize, 1, GpuBlas.GemvBlockSize * 8,
                    deviceA, deviceX, deviceY, m, k)

                Return deviceY.Read()
            End Using
        End Function

        ' ==================================================================
        ' economy QR
        ' ==================================================================

        ''' <summary>
        ''' economy QR：A(m x n) = Q(m x n) * R(n x n)，要求 m >= n。
        ''' </summary>
        Public Function QrEconomy(engine As CudaEngine, a As Double(), m As Integer, n As Integer) As (Q As Double(), R As Double())
            If a Is Nothing Then Throw New ArgumentNullException(NameOf(a))
            If m <= 0 OrElse n <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(m))
            If m < n Then Throw New ArgumentException($"economy QR 要求 m >= n，实际 [{m} x {n}]")
            If a.Length <> m * n Then Throw New ArgumentException($"A 长度 {a.Length} 与 [{m} x {n}] 不一致")

            If Not CanUseGpu(engine, CLng(m) * n, KernelNames.QrHouseholderF64) Then
                Return QrEconomyCpu(a, m, n)
            End If

            Using deviceA As New DeviceBuffer(Of Double)(m * n),
                  v0 As New DeviceBuffer(Of Double)(n),
                  betas As New DeviceBuffer(Of Double)(n),
                  deviceQ As New DeviceBuffer(Of Double)(m * n),
                  deviceR As New DeviceBuffer(Of Double)(n * n)

                deviceA.Write(a)

                engine.GetKernel(KernelNames.QrHouseholderF64).Launch(
                    1, 1, QrBlockSize, 1, 0,
                    deviceA, m, n, v0, betas, deviceQ, deviceR)

                Return (deviceQ.Read(), deviceR.Read())
            End Using
        End Function

        ' ==================================================================
        ' CPU 参考实现
        ' ==================================================================

        ''' <summary>GEMM 的 CPU 参考实现（逐元素三循环）。</summary>
        Public Function GemmCpu(a As Double(), b As Double(),
                                m As Integer, n As Integer, k As Integer,
                                Optional transA As Boolean = False,
                                Optional transB As Boolean = False) As Double()
            Dim c(m * n - 1) As Double

            For i As Integer = 0 To m - 1
                For p As Integer = 0 To k - 1
                    Dim av As Double = If(transA, a(p * m + i), a(i * k + p))

                    For j As Integer = 0 To n - 1
                        Dim bv As Double = If(transB, b(j * k + p), b(p * n + j))

                        c(i * n + j) += av * bv
                    Next
                Next
            Next

            Return c
        End Function

        ''' <summary>GEMV 的 CPU 参考实现。</summary>
        Public Function GemvCpu(a As Double(), x As Double(), m As Integer, k As Integer) As Double()
            Dim y(m - 1) As Double

            For i As Integer = 0 To m - 1
                Dim acc As Double = 0.0

                For p As Integer = 0 To k - 1
                    acc += a(i * k + p) * x(p)
                Next

                y(i) = acc
            Next

            Return y
        End Function

        ''' <summary>
        ''' economy QR 的 CPU 参考实现：改进的 Gram-Schmidt。
        ''' 与内核的 Householder 是两条完全不同的路径，因此可用于对拍
        ''' （Q 的符号约定可能相差一列符号，比较时看重构误差与 |R|）。
        ''' </summary>
        Public Function QrEconomyCpu(a As Double(), m As Integer, n As Integer) As (Q As Double(), R As Double())
            Dim q(m * n - 1) As Double
            Dim r(n * n - 1) As Double
            Dim v(m - 1) As Double

            For col As Integer = 0 To n - 1
                For i As Integer = 0 To m - 1
                    v(i) = a(i * n + col)
                Next

                For prev As Integer = 0 To col - 1
                    Dim dot As Double = 0.0

                    For i As Integer = 0 To m - 1
                        dot += q(i * n + prev) * v(i)
                    Next

                    r(prev * n + col) = dot

                    For i As Integer = 0 To m - 1
                        v(i) -= dot * q(i * n + prev)
                    Next
                Next

                Dim norm As Double = 0.0

                For i As Integer = 0 To m - 1
                    norm += v(i) * v(i)
                Next

                norm = std.Sqrt(norm)
                r(col * n + col) = norm

                If norm > 0.0 Then
                    For i As Integer = 0 To m - 1
                        q(i * n + col) = v(i) / norm
                    Next
                Else
                    For i As Integer = 0 To m - 1
                        q(i * n + col) = 0.0
                    Next
                End If
            Next

            Return (q, r)
        End Function

        ' ==================================================================
        ' 内部工具
        ' ==================================================================

        ' ==================================================================
        ' 批量小矩阵：对称特征分解（Jacobi eigh）与 3x3 SVD
        ' ==================================================================

        ''' <summary>
        ''' 批量对称特征分解（FP32）：输入 batch 个 [n,n] 对称矩阵（n &lt;= 8）；
        ''' 输出特征值升序 [batch, n] 与特征向量 [batch, n, n]（列 col 对应特征值 col）。
        ''' </summary>
        Public Function EighSymmetric(engine As CudaEngine, a As Single(), n As Integer, batch As Integer) As (Eigenvalues As Single(), Eigenvectors As Single())
            ValidateEigh(a.Length, n, batch)

            If engine Is Nothing OrElse Not CanUseGpuByName(engine, KernelNames.EighSymF32) Then
                Return EighSymmetricSingleCpu(a, n, batch)
            End If

            Using da As New DeviceBuffer(Of Single)(a.Length),
                  dw As New DeviceBuffer(Of Single)(batch * n),
                  dv As New DeviceBuffer(Of Single)(batch * n * n)

                da.Write(a)

                Dim grid As Integer = (batch + 31) \ 32

                engine.GetKernel(KernelNames.EighSymF32).Launch(
                    CType(Nothing, CudaStream), grid, 1, 32, 1, 0, da, dw, dv, n, batch)

                Return (dw.Read(), dv.Read())
            End Using
        End Function

        ''' <summary>批量对称特征分解（FP64）。</summary>
        Public Function EighSymmetric(engine As CudaEngine, a As Double(), n As Integer, batch As Integer) As (Eigenvalues As Double(), Eigenvectors As Double())
            ValidateEigh(a.Length, n, batch)

            If engine Is Nothing OrElse Not CanUseGpuByName(engine, KernelNames.EighSymF64) Then
                Return EighSymmetricCpu(a, n, batch)
            End If

            Using da As New DeviceBuffer(Of Double)(a.Length),
                  dw As New DeviceBuffer(Of Double)(batch * n),
                  dv As New DeviceBuffer(Of Double)(batch * n * n)

                da.Write(a)

                Dim grid As Integer = (batch + 31) \ 32

                engine.GetKernel(KernelNames.EighSymF64).Launch(
                    CType(Nothing, CudaStream), grid, 1, 32, 1, 0, da, dw, dv, n, batch)

                Return (dw.Read(), dv.Read())
            End Using
        End Function

        ''' <summary>eigh 的 CPU 参考实现（双精度）。</summary>
        Public Function EighSymmetricCpu(a As Double(), n As Integer, batch As Integer) As (Eigenvalues As Double(), Eigenvectors As Double())
            ValidateEigh(a.Length, n, batch)

            Dim w(batch * n - 1) As Double
            Dim v(batch * n * n - 1) As Double

            For idx As Integer = 0 To batch - 1
                Dim matA(n - 1, n - 1) As Double
                Dim matV(n - 1, n - 1) As Double
                Dim srcBase As Integer = idx * n * n

                For i As Integer = 0 To n - 1
                    For j As Integer = 0 To n - 1
                        matA(i, j) = a(srcBase + i * n + j)
                        matV(i, j) = If(i = j, 1.0, 0.0)
                    Next
                Next

                For i As Integer = 0 To n - 1
                    For j As Integer = i + 1 To n - 1
                        Dim avg As Double = 0.5 * (matA(i, j) + matA(j, i))
                        matA(i, j) = avg
                        matA(j, i) = avg
                    Next
                Next

                For sweep As Integer = 0 To 63
                    Dim off As Double = 0.0

                    For p As Integer = 0 To n - 2
                        For q As Integer = p + 1 To n - 1
                            off += matA(p, q) * matA(p, q)
                        Next
                    Next

                    If off <= 1.0E-30 Then Exit For

                    For p As Integer = 0 To n - 2
                        For q As Integer = p + 1 To n - 1
                            Dim apq As Double = matA(p, q)
                            If std.Abs(apq) <= 1.0E-18 Then Continue For

                            Dim app As Double = matA(p, p)
                            Dim aqq As Double = matA(q, q)
                            Dim tau As Double = (aqq - app) / (2.0 * apq)
                            Dim t As Double = If(tau >= 0.0, 1.0, -1.0) / (std.Abs(tau) + std.Sqrt(1.0 + tau * tau))
                            Dim c As Double = 1.0 / std.Sqrt(1.0 + t * t)
                            Dim s As Double = t * c

                            matA(p, p) = app - t * apq
                            matA(q, q) = aqq + t * apq
                            matA(p, q) = 0.0
                            matA(q, p) = 0.0

                            For i As Integer = 0 To n - 1
                                If i = p OrElse i = q Then Continue For

                                Dim aip As Double = matA(i, p)
                                Dim aiq As Double = matA(i, q)
                                matA(i, p) = c * aip - s * aiq
                                matA(p, i) = matA(i, p)
                                matA(i, q) = s * aip + c * aiq
                                matA(q, i) = matA(i, q)
                            Next

                            For i As Integer = 0 To n - 1
                                Dim vip As Double = matV(i, p)
                                Dim viq As Double = matV(i, q)
                                matV(i, p) = c * vip - s * viq
                                matV(i, q) = s * vip + c * viq
                            Next
                        Next
                    Next
                Next

                Dim order(n - 1) As Integer

                For i As Integer = 0 To n - 1
                    order(i) = i
                Next

                For i As Integer = 0 To n - 2
                    Dim minPos As Integer = i

                    For j As Integer = i + 1 To n - 1
                        If matA(order(j), order(j)) < matA(order(minPos), order(minPos)) Then minPos = j
                    Next

                    Dim tmp As Integer = order(i)
                    order(i) = order(minPos)
                    order(minPos) = tmp
                Next

                For col As Integer = 0 To n - 1
                    w(idx * n + col) = matA(order(col), order(col))
                Next

                For row As Integer = 0 To n - 1
                    For col As Integer = 0 To n - 1
                        v((idx * n + row) * n + col) = matV(row, order(col))
                    Next
                Next
            Next

            Return (w, v)
        End Function

        Private Function EighSymmetricSingleCpu(a As Single(), n As Integer, batch As Integer) As (Eigenvalues As Single(), Eigenvectors As Single())
            Dim ad(batch * n * n - 1) As Double

            For i As Integer = 0 To ad.Length - 1
                ad(i) = CDbl(a(i))
            Next

            Dim r = EighSymmetricCpu(ad, n, batch)
            Dim w(batch * n - 1) As Single
            Dim v(batch * n * n - 1) As Single

            For i As Integer = 0 To w.Length - 1
                w(i) = CSng(r.Eigenvalues(i))
            Next

            For i As Integer = 0 To v.Length - 1
                v(i) = CSng(r.Eigenvectors(i))
            Next

            Return (w, v)
        End Function

        Private Sub ValidateEigh(count As Integer, n As Integer, batch As Integer)
            If n <= 0 OrElse n > 8 Then Throw New ArgumentOutOfRangeException(NameOf(n), "eigh 目前支持 n = 1..8")
            If batch <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(batch))
            If count <> batch * n * n Then Throw New ArgumentException($"A 长度 {count} 与 batch*{n}*{n} 不一致")
        End Sub

        ''' <summary>
        ''' 批量 3x3 SVD（FP32）：输出 U、奇异值 S（降序）、Vt，均为单精度；
        ''' U/Vt 的行主序布局满足 A ≈ U · diag(S) · Vt。
        ''' </summary>
        Public Function Svd3x3(engine As CudaEngine, a As Single(), batch As Integer) As (U As Single(), S As Single(), Vt As Single())
            ValidateSvd(a.Length, batch)

            If engine Is Nothing OrElse Not CanUseGpuByName(engine, KernelNames.Svd3x3F32) Then
                Return Svd3x3SingleCpu(a, batch)
            End If

            Using da As New DeviceBuffer(Of Single)(a.Length),
                  du As New DeviceBuffer(Of Single)(batch * 9),
                  ds As New DeviceBuffer(Of Single)(batch * 3),
                  dvt As New DeviceBuffer(Of Single)(batch * 9)

                da.Write(a)

                Dim grid As Integer = (batch + 31) \ 32

                engine.GetKernel(KernelNames.Svd3x3F32).Launch(
                    CType(Nothing, CudaStream), grid, 1, 32, 1, 0, da, du, ds, dvt, batch)

                Return (du.Read(), ds.Read(), dvt.Read())
            End Using
        End Function

        ''' <summary>批量 3x3 SVD（FP64）。</summary>
        Public Function Svd3x3(engine As CudaEngine, a As Double(), batch As Integer) As (U As Double(), S As Double(), Vt As Double())
            ValidateSvd(a.Length, batch)

            If engine Is Nothing OrElse Not CanUseGpuByName(engine, KernelNames.Svd3x3F64) Then
                Return Svd3x3Cpu(a, batch)
            End If

            Using da As New DeviceBuffer(Of Double)(a.Length),
                  du As New DeviceBuffer(Of Double)(batch * 9),
                  ds As New DeviceBuffer(Of Double)(batch * 3),
                  dvt As New DeviceBuffer(Of Double)(batch * 9)

                da.Write(a)

                Dim grid As Integer = (batch + 31) \ 32

                engine.GetKernel(KernelNames.Svd3x3F64).Launch(
                    CType(Nothing, CudaStream), grid, 1, 32, 1, 0, da, du, ds, dvt, batch)

                Return (du.Read(), ds.Read(), dvt.Read())
            End Using
        End Function

        ''' <summary>3x3 SVD 的 CPU 参考实现（双精度单边 Jacobi）。</summary>
        Public Function Svd3x3Cpu(a As Double(), batch As Integer) As (U As Double(), S As Double(), Vt As Double())
            ValidateSvd(a.Length, batch)

            Dim uOut(batch * 9 - 1) As Double
            Dim sOut(batch * 3 - 1) As Double
            Dim vtOut(batch * 9 - 1) As Double

            For idx As Integer = 0 To batch - 1
                Dim matA(2, 2) As Double
                Dim matV(2, 2) As Double
                Dim srcBase As Integer = idx * 9

                For i As Integer = 0 To 2
                    For j As Integer = 0 To 2
                        matA(i, j) = a(srcBase + i * 3 + j)
                        matV(i, j) = If(i = j, 1.0, 0.0)
                    Next
                Next

                For sweep As Integer = 0 To 63
                    Dim changed As Boolean = False

                    For p As Integer = 0 To 1
                        For q As Integer = p + 1 To 2
                            Dim alpha As Double = 0.0, beta As Double = 0.0, gamma As Double = 0.0

                            For i As Integer = 0 To 2
                                alpha += matA(i, p) * matA(i, p)
                                beta += matA(i, q) * matA(i, q)
                                gamma += matA(i, p) * matA(i, q)
                            Next

                            Dim scale As Double = std.Sqrt(alpha * beta)
                            If scale <= 1.0E-30 Then Continue For
                            If std.Abs(gamma) <= 1.0E-30 * scale Then Continue For

                            changed = True
                            Dim zeta As Double = (beta - alpha) / (2.0 * gamma)
                            Dim t As Double = If(zeta >= 0.0, 1.0, -1.0) / (std.Abs(zeta) + std.Sqrt(1.0 + zeta * zeta))
                            Dim c As Double = 1.0 / std.Sqrt(1.0 + t * t)
                            Dim s As Double = t * c

                            For i As Integer = 0 To 2
                                Dim ap As Double = matA(i, p)
                                Dim aq As Double = matA(i, q)
                                matA(i, p) = c * ap - s * aq
                                matA(i, q) = s * ap + c * aq

                                Dim vp As Double = matV(i, p)
                                Dim vq As Double = matV(i, q)
                                matV(i, p) = c * vp - s * vq
                                matV(i, q) = s * vp + c * vq
                            Next
                        Next
                    Next

                    If Not changed Then Exit For
                Next

                Dim sigma(2) As Double
                Dim perm As Integer() = {0, 1, 2}

                For p As Integer = 0 To 2
                    Dim n2 As Double = 0.0

                    For i As Integer = 0 To 2
                        n2 += matA(i, p) * matA(i, p)
                    Next

                    sigma(p) = std.Sqrt(n2)
                Next

                For i As Integer = 0 To 1
                    Dim maxPos As Integer = i

                    For j As Integer = i + 1 To 2
                        If sigma(perm(j)) > sigma(perm(maxPos)) Then maxPos = j
                    Next

                    Dim tmp As Integer = perm(i)
                    perm(i) = perm(maxPos)
                    perm(maxPos) = tmp
                Next

                For k As Integer = 0 To 2
                    Dim p As Integer = perm(k)
                    Dim sig As Double = sigma(p)
                    sOut(idx * 3 + k) = sig

                    For i As Integer = 0 To 2
                        Dim uv As Double = If(sig > 1.0E-30, matA(i, p) / sig, 0.0)
                        uOut(idx * 9 + i * 3 + k) = uv
                    Next

                    For j As Integer = 0 To 2
                        vtOut(idx * 9 + k * 3 + j) = matV(j, p)
                    Next
                Next
            Next

            Return (uOut, sOut, vtOut)
        End Function

        Private Function Svd3x3SingleCpu(a As Single(), batch As Integer) As (U As Single(), S As Single(), Vt As Single())
            Dim ad(batch * 9 - 1) As Double

            For i As Integer = 0 To ad.Length - 1
                ad(i) = CDbl(a(i))
            Next

            Dim r = Svd3x3Cpu(ad, batch)
            Dim u(batch * 9 - 1) As Single
            Dim s(batch * 3 - 1) As Single
            Dim vt(batch * 9 - 1) As Single

            For i As Integer = 0 To u.Length - 1
                u(i) = CSng(r.U(i))
            Next

            For i As Integer = 0 To s.Length - 1
                s(i) = CSng(r.S(i))
            Next

            For i As Integer = 0 To vt.Length - 1
                vt(i) = CSng(r.Vt(i))
            Next

            Return (u, s, vt)
        End Function

        Private Sub ValidateSvd(count As Integer, batch As Integer)
            If batch <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(batch))
            If count <> batch * 9 Then Throw New ArgumentException($"A 长度 {count} 与 batch*9 不一致")
        End Sub

        Private Function CanUseGpuByName(engine As CudaEngine, kernelName As String) As Boolean
            If engine Is Nothing Then Return False

            Dim kernel As CudaKernel = Nothing
            Return engine.TryGetKernel(kernelName, kernel)
        End Function

        ''' <summary>规模过小、引擎缺失或内核缺失时走 CPU。</summary>
        Public Function CanUseGpu(engine As CudaEngine, elements As Long, kernelName As String) As Boolean
            If engine Is Nothing Then Return False
            If elements < MinGpuElements Then Return False

            Dim kernel As CudaKernel = Nothing

            Return engine.TryGetKernel(kernelName, kernel)
        End Function

        Private Sub RequireSize(name As String, buffer As DeviceBuffer(Of Double), expected As Integer)
            If buffer Is Nothing Then Throw New ArgumentNullException(name)
            If buffer.Count <> expected Then
                Throw New ArgumentException($"{name} 长度 {buffer.Count} 与预期 {expected} 不一致")
            End If
        End Sub
    End Module
End Namespace
