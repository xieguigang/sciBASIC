#Region "Microsoft.VisualBasic::25a48b9abf5f23cba25aa0716c6d76de, cuda\ILCuda\Math\GpuBlas.vb"

    ' Author:
    ' 
    '       asuka (amethyst.asuka@gcmodeller.org)
    '       xie (genetics@smrucc.org)
    '       xieguigang (xie.guigang@live.com)
    ' 
    ' Copyright (c) 2018 GPL3 Licensed
    ' 
    ' 
    ' GNU GENERAL PUBLIC LICENSE (GPL3)
    ' 
    ' 
    ' This program is free software: you can redistribute it and/or modify
    ' it under the terms of the GNU General Public License as published by
    ' the Free Software Foundation, either version 3 of the License, or
    ' (at your option) any later version.
    ' 
    ' This program is distributed in the hope that it will be useful,
    ' but WITHOUT ANY WARRANTY; without even the implied warranty of
    ' MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    ' GNU General Public License for more details.
    ' 
    ' You should have received a copy of the GNU General Public License
    ' along with this program. If not, see <http://www.gnu.org/licenses/>.



    ' /********************************************************************************/

    ' Summaries:


    ' Code Statistics:

    '   Total Lines: 121
    '    Code Lines: 75 (61.98%)
    ' Comment Lines: 21 (17.36%)
    '    - Xml Docs: 33.33%
    ' 
    '   Blank Lines: 25 (20.66%)
    '     File Size: 6.09 KB


    '     Module GpuBlas
    ' 
    '         Function: Gemm, Gemv
    ' 
    '         Sub: Gemm, Gemv, RequireLength
    ' 
    ' 
    ' /********************************************************************************/

#End Region

' ------------------------------------------------------------------------
' 基础线性代数（行主序 row-major）
'
'   Gemm: C(m x n) = A(m x k) * B(k x n)
'   Gemv: y(m)     = A(m x k) * x(k)
'
' 内核用 16x16 分块 + 共享内存，越界位置补 0，因此任意尺寸都能直接算。
' ------------------------------------------------------------------------

Imports Microsoft.VisualBasic.Computing.ILCuda.Precision
Imports Microsoft.VisualBasic.Computing.ILCuda.Runtime

Namespace Math

    ''' <summary>单精度矩阵/向量的基础线性代数算子</summary>
    Public Module GpuBlas

        ''' <summary>gemmKernel 的分块大小（必须与 blas.cu 中的 GEMM_TILE 一致）</summary>
        Public Const GemmTile As Integer = 16
        ''' <summary>gemvKernel 每个 block 的线程数</summary>
        Public Const GemvBlockSize As Integer = 256

        ' ------------------------------------------------------------------
        ' GEMM
        ' ------------------------------------------------------------------

        ''' <summary>C(m x n) = A(m x k) * B(k x n)，全部数据已在显存中</summary>
        Public Sub Gemm(engine As CudaEngine,
                        a As DeviceBuffer(Of Single), b As DeviceBuffer(Of Single), c As DeviceBuffer(Of Single),
                        m As Integer, n As Integer, k As Integer,
                        Optional stream As CudaStream = Nothing)
            If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))

            If m <= 0 OrElse n <= 0 OrElse k <= 0 Then
                Throw New ArgumentOutOfRangeException("m / n / k 必须为正数")
            End If
            RequireLength(NameOf(a), a, m * k, $"A 应为 {m} x {k}")
            RequireLength(NameOf(b), b, k * n, $"B 应为 {k} x {n}")
            RequireLength(NameOf(c), c, m * n, $"C 应为 {m} x {n}")

            Dim config = LaunchPlanner.For2D(m, n, GemmTile, GemmTile, 0)

            engine.GetKernel(KernelNames.Gemm).Launch(stream, config, a, b, c, m, n, k)
        End Sub

        ''' <summary>主机便捷入口：C(m x n) = A(m x k) * B(k x n)</summary>
        Public Function Gemm(engine As CudaEngine, a As Single(), b As Single(),
                             m As Integer, n As Integer, k As Integer) As Single()
            If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))
            If a Is Nothing OrElse b Is Nothing Then Throw New ArgumentNullException("输入矩阵不能为空")
            If m <= 0 OrElse n <= 0 OrElse k <= 0 Then
                Throw New ArgumentOutOfRangeException("m / n / k 必须为正数")
            End If
            If a.Length <> m * k Then Throw New ArgumentException($"A 的长度 {a.Length} 与 {m} x {k} 不一致")
            If b.Length <> k * n Then Throw New ArgumentException($"B 的长度 {b.Length} 与 {k} x {n} 不一致")

            Using deviceA As New DeviceBuffer(Of Single)(a.Length),
                  deviceB As New DeviceBuffer(Of Single)(b.Length),
                  deviceC As New DeviceBuffer(Of Single)(m * n)

                deviceA.Write(a)
                deviceB.Write(b)

                Gemm(engine, deviceA, deviceB, deviceC, m, n, k)

                Return deviceC.Read()
            End Using
        End Function

        ' ------------------------------------------------------------------
        ' GEMV
        ' ------------------------------------------------------------------

        ''' <summary>y(m) = A(m x k) * x(k)，全部数据已在显存中</summary>
        Public Sub Gemv(engine As CudaEngine,
                        a As DeviceBuffer(Of Single), x As DeviceBuffer(Of Single), y As DeviceBuffer(Of Single),
                        m As Integer, k As Integer,
                        Optional stream As CudaStream = Nothing)
            If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))

            If m <= 0 OrElse k <= 0 Then Throw New ArgumentOutOfRangeException("m / k 必须为正数")
            RequireLength(NameOf(a), a, m * k, $"A 应为 {m} x {k}")
            RequireLength(NameOf(x), x, k, $"x 长度应为 {k}")
            RequireLength(NameOf(y), y, m, $"y 长度应为 {m}")

            engine.GetKernel(KernelNames.Gemv).Launch(
                stream, m, 1, GemvBlockSize, 1, GemvBlockSize * 4,
                a, x, y, m, k)
        End Sub

        ''' <summary>主机便捷入口：y(m) = A(m x k) * x(k)</summary>
        Public Function Gemv(engine As CudaEngine, a As Single(), x As Single(),
                             m As Integer, k As Integer) As Single()
            If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))
            If a Is Nothing OrElse x Is Nothing Then Throw New ArgumentNullException("输入不能为空")
            If m <= 0 OrElse k <= 0 Then Throw New ArgumentOutOfRangeException("m / k 必须为正数")
            If a.Length <> m * k Then Throw New ArgumentException($"A 的长度 {a.Length} 与 {m} x {k} 不一致")
            If x.Length <> k Then Throw New ArgumentException($"x 的长度 {x.Length} 与 {k} 不一致")

            Using deviceA As New DeviceBuffer(Of Single)(a.Length),
                  deviceX As New DeviceBuffer(Of Single)(k),
                  deviceY As New DeviceBuffer(Of Single)(m)

                deviceA.Write(a)
                deviceX.Write(x)

                Gemv(engine, deviceA, deviceX, deviceY, m, k)

                Return deviceY.Read()
            End Using
        End Function

        ' ------------------------------------------------------------------
        ' 双精度重载：统一转发到 GpuLinalg，保持"单一数学入口"不分裂
        ' ------------------------------------------------------------------

        ''' <summary>主机便捷入口：C(m x n) = A(m x k) * B(k x n)（双精度）</summary>
        Public Function Gemm(engine As CudaEngine, a As Double(), b As Double(),
                             m As Integer, n As Integer, k As Integer) As Double()
            Return GpuLinalg.Gemm(engine, a, b, m, n, k)
        End Function

        ''' <summary>主机便捷入口：y(m) = A(m x k) * x(k)（双精度）</summary>
        Public Function Gemv(engine As CudaEngine, a As Double(), x As Double(),
                             m As Integer, k As Integer) As Double()
            Return GpuLinalg.Gemv(engine, a, x, m, k)
        End Function

        ' ------------------------------------------------------------------
        ' 批量 GEMM：C[b] = A[b] * B[b]
        ' ------------------------------------------------------------------

        ''' <summary>
        ''' 批量单精度矩阵乘（设备端）：对每个 b，C_b(m x n) = A_b(m x k) * B_b(k x n)。
        ''' </summary>
        Public Sub BatchedGemm(engine As CudaEngine,
                               a As DeviceBuffer(Of Single), b As DeviceBuffer(Of Single), c As DeviceBuffer(Of Single),
                               batch As Integer, m As Integer, n As Integer, k As Integer,
                               Optional strideA As Integer = 0, Optional strideB As Integer = 0, Optional strideC As Integer = 0,
                               Optional stream As CudaStream = Nothing)
            If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))
            If a Is Nothing OrElse b Is Nothing OrElse c Is Nothing Then Throw New ArgumentNullException("输入/输出设备缓冲不能为空")
            If batch <= 0 OrElse m <= 0 OrElse n <= 0 OrElse k <= 0 Then
                Throw New ArgumentOutOfRangeException("batch / m / n / k 必须为正数")
            End If

            If strideA <= 0 Then strideA = m * k
            If strideB <= 0 Then strideB = k * n
            If strideC <= 0 Then strideC = m * n

            RequireMinLength(NameOf(a), a, (batch - 1) * strideA + m * k)
            RequireMinLength(NameOf(b), b, (batch - 1) * strideB + k * n)
            RequireMinLength(NameOf(c), c, (batch - 1) * strideC + m * n)

            Dim tilesM As Integer = LaunchPlanner.CeilDiv(m, GemmTile)
            Dim gridY As Integer = tilesM * batch

            If gridY > 65535 Then
                Throw New NotSupportedException($"BatchedGemm 的 gridY={gridY} 超过 CUDA 65535 上限，请分批调用")
            End If

            Dim gridX As Integer = LaunchPlanner.CeilDiv(n, GemmTile)

            engine.GetKernel(KernelNames.BatchedGemmF32).Launch(
                stream, gridX, gridY, GemmTile, GemmTile, 0,
                a, b, c, batch, m, n, k, strideA, strideB, strideC)
        End Sub

        ''' <summary>批量单精度矩阵乘（主机数组便捷入口，连续存放）。</summary>
        Public Function BatchedGemm(engine As CudaEngine, a As Single(), b As Single(),
                                    batch As Integer, m As Integer, n As Integer, k As Integer) As Single()
            If a Is Nothing OrElse b Is Nothing Then Throw New ArgumentNullException("输入矩阵不能为空")
            If batch <= 0 OrElse m <= 0 OrElse n <= 0 OrElse k <= 0 Then
                Throw New ArgumentOutOfRangeException("batch / m / n / k 必须为正数")
            End If
            If a.Length <> batch * m * k Then Throw New ArgumentException($"A 长度 {a.Length} 与 batch*{m}*{k} 不一致")
            If b.Length <> batch * k * n Then Throw New ArgumentException($"B 长度 {b.Length} 与 batch*{k}*{n} 不一致")

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.BatchedGemmF32) Then
                Return BatchedGemmCpu(a, b, batch, m, n, k)
            End If

            Using da As New DeviceBuffer(Of Single)(a.Length),
                  db As New DeviceBuffer(Of Single)(b.Length),
                  dc As New DeviceBuffer(Of Single)(batch * m * n)

                da.Write(a)
                db.Write(b)

                BatchedGemm(engine, da, db, dc, batch, m, n, k)

                Return dc.Read()
            End Using
        End Function

        ''' <summary>批量双精度矩阵乘（设备端）。</summary>
        Public Sub BatchedGemm(engine As CudaEngine,
                               a As DeviceBuffer(Of Double), b As DeviceBuffer(Of Double), c As DeviceBuffer(Of Double),
                               batch As Integer, m As Integer, n As Integer, k As Integer,
                               Optional strideA As Integer = 0, Optional strideB As Integer = 0, Optional strideC As Integer = 0,
                               Optional stream As CudaStream = Nothing)
            If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))
            If a Is Nothing OrElse b Is Nothing OrElse c Is Nothing Then Throw New ArgumentNullException("输入/输出设备缓冲不能为空")
            If batch <= 0 OrElse m <= 0 OrElse n <= 0 OrElse k <= 0 Then
                Throw New ArgumentOutOfRangeException("batch / m / n / k 必须为正数")
            End If

            If strideA <= 0 Then strideA = m * k
            If strideB <= 0 Then strideB = k * n
            If strideC <= 0 Then strideC = m * n

            RequireMinLength(NameOf(a), a, (batch - 1) * strideA + m * k)
            RequireMinLength(NameOf(b), b, (batch - 1) * strideB + k * n)
            RequireMinLength(NameOf(c), c, (batch - 1) * strideC + m * n)

            Dim tilesM As Integer = LaunchPlanner.CeilDiv(m, GemmTile)
            Dim gridY As Integer = tilesM * batch

            If gridY > 65535 Then
                Throw New NotSupportedException($"BatchedGemm 的 gridY={gridY} 超过 CUDA 65535 上限，请分批调用")
            End If

            Dim gridX As Integer = LaunchPlanner.CeilDiv(n, GemmTile)

            engine.GetKernel(KernelNames.BatchedGemmF64).Launch(
                stream, gridX, gridY, GemmTile, GemmTile, 0,
                a, b, c, batch, m, n, k, strideA, strideB, strideC)
        End Sub

        ''' <summary>批量双精度矩阵乘（主机数组便捷入口）。</summary>
        Public Function BatchedGemm(engine As CudaEngine, a As Double(), b As Double(),
                                    batch As Integer, m As Integer, n As Integer, k As Integer) As Double()
            If a Is Nothing OrElse b Is Nothing Then Throw New ArgumentNullException("输入矩阵不能为空")
            If batch <= 0 OrElse m <= 0 OrElse n <= 0 OrElse k <= 0 Then
                Throw New ArgumentOutOfRangeException("batch / m / n / k 必须为正数")
            End If
            If a.Length <> batch * m * k Then Throw New ArgumentException($"A 长度 {a.Length} 与 batch*{m}*{k} 不一致")
            If b.Length <> batch * k * n Then Throw New ArgumentException($"B 长度 {b.Length} 与 batch*{k}*{n} 不一致")

            If engine Is Nothing OrElse Not HasKernel(engine, KernelNames.BatchedGemmF64) Then
                Return BatchedGemmCpu(a, b, batch, m, n, k)
            End If

            Using da As New DeviceBuffer(Of Double)(a.Length),
                  db As New DeviceBuffer(Of Double)(b.Length),
                  dc As New DeviceBuffer(Of Double)(batch * m * n)

                da.Write(a)
                db.Write(b)

                BatchedGemm(engine, da, db, dc, batch, m, n, k)

                Return dc.Read()
            End Using
        End Function

        ''' <summary>批量单精度 GEMM 的 CPU 参考实现（双精度累加，一次窄化）。</summary>
        Public Function BatchedGemmCpu(a As Single(), b As Single(),
                                       batch As Integer, m As Integer, n As Integer, k As Integer) As Single()
            Dim c(batch * m * n - 1) As Single

            For bi As Integer = 0 To batch - 1
                Dim aBase As Integer = bi * m * k
                Dim bBase As Integer = bi * k * n
                Dim cBase As Integer = bi * m * n

                For i As Integer = 0 To m - 1
                    For j As Integer = 0 To n - 1
                        Dim acc As Double = 0.0

                        For p As Integer = 0 To k - 1
                            acc += CDbl(a(aBase + i * k + p)) * CDbl(b(bBase + p * n + j))
                        Next

                        c(cBase + i * n + j) = CSng(acc)
                    Next
                Next
            Next

            Return c
        End Function

        ''' <summary>批量双精度 GEMM 的 CPU 参考实现。</summary>
        Public Function BatchedGemmCpu(a As Double(), b As Double(),
                                       batch As Integer, m As Integer, n As Integer, k As Integer) As Double()
            Dim c(batch * m * n - 1) As Double

            For bi As Integer = 0 To batch - 1
                Dim aBase As Integer = bi * m * k
                Dim bBase As Integer = bi * k * n
                Dim cBase As Integer = bi * m * n

                For i As Integer = 0 To m - 1
                    For p As Integer = 0 To k - 1
                        Dim av As Double = a(aBase + i * k + p)

                        For j As Integer = 0 To n - 1
                            c(cBase + i * n + j) += av * b(bBase + p * n + j)
                        Next
                    Next
                Next
            Next

            Return c
        End Function

        ' ------------------------------------------------------------------
        ' Tensor Core 批量 GEMM（BF16 / FP16 输入，F32 输出）
        ' ------------------------------------------------------------------

        ''' <summary>Tensor Core BF16 批量 GEMM：输入 bf16，输出 F32（sm_80+；否则回退）。</summary>
        Public Function BatchedGemmBf16(engine As CudaEngine, a As BFloat16(), b As BFloat16(),
                                        batch As Integer, m As Integer, n As Integer, k As Integer) As Single()
            ValidateMmaInputs(a.Length, b.Length, batch, m, n, k, "BF16")

            If engine Is Nothing OrElse engine.Device.CapabilityMajor < 8 OrElse
               Not HasKernel(engine, KernelNames.BatchedGemmBf16) Then
                Return BatchedGemmBf16Cpu(a, b, batch, m, n, k)
            End If

            Dim gridY As Integer = LaunchPlanner.CeilDiv(m, 16) * batch

            If gridY > 65535 Then
                Return BatchedGemmBf16Cpu(a, b, batch, m, n, k)
            End If

            Using da As New DeviceBuffer(Of BFloat16)(a.Length),
                  db As New DeviceBuffer(Of BFloat16)(b.Length),
                  dc As New DeviceBuffer(Of Single)(batch * m * n)

                da.Write(a)
                db.Write(b)

                engine.GetKernel(KernelNames.BatchedGemmBf16).Launch(
                    CType(Nothing, CudaStream), LaunchPlanner.CeilDiv(n, 8), gridY, 32, 1, 0,
                    da, db, dc, batch, m, n, k, m * k, k * n, m * n)

                Return dc.Read()
            End Using
        End Function

        ''' <summary>Tensor Core FP16 批量 GEMM：输入 fp16，输出 F32。</summary>
        Public Function BatchedGemmFp16(engine As CudaEngine, a As Float16(), b As Float16(),
                                        batch As Integer, m As Integer, n As Integer, k As Integer) As Single()
            ValidateMmaInputs(a.Length, b.Length, batch, m, n, k, "FP16")

            If engine Is Nothing OrElse engine.Device.CapabilityMajor < 8 OrElse
               Not HasKernel(engine, KernelNames.BatchedGemmFp16) Then
                Return BatchedGemmFp16Cpu(a, b, batch, m, n, k)
            End If

            Dim gridY As Integer = LaunchPlanner.CeilDiv(m, 16) * batch

            If gridY > 65535 Then
                Return BatchedGemmFp16Cpu(a, b, batch, m, n, k)
            End If

            Using da As New DeviceBuffer(Of Float16)(a.Length),
                  db As New DeviceBuffer(Of Float16)(b.Length),
                  dc As New DeviceBuffer(Of Single)(batch * m * n)

                da.Write(a)
                db.Write(b)

                engine.GetKernel(KernelNames.BatchedGemmFp16).Launch(
                    CType(Nothing, CudaStream), LaunchPlanner.CeilDiv(n, 8), gridY, 32, 1, 0,
                    da, db, dc, batch, m, n, k, m * k, k * n, m * n)

                Return dc.Read()
            End Using
        End Function

        ''' <summary>BF16 Tensor Core GEMM 的 CPU 参考实现（按 bf16 量化后的数值计算）。</summary>
        Public Function BatchedGemmBf16Cpu(a As BFloat16(), b As BFloat16(),
                                           batch As Integer, m As Integer, n As Integer, k As Integer) As Single()
            Dim af(batch * m * k - 1) As Single
            Dim bf(batch * k * n - 1) As Single

            For i As Integer = 0 To af.Length - 1
                af(i) = a(i).ToSingle()
            Next

            For i As Integer = 0 To bf.Length - 1
                bf(i) = b(i).ToSingle()
            Next

            Return BatchedGemmCpu(af, bf, batch, m, n, k)
        End Function

        ''' <summary>FP16 Tensor Core GEMM 的 CPU 参考实现。</summary>
        Public Function BatchedGemmFp16Cpu(a As Float16(), b As Float16(),
                                           batch As Integer, m As Integer, n As Integer, k As Integer) As Single()
            Dim af(batch * m * k - 1) As Single
            Dim bf(batch * k * n - 1) As Single

            For i As Integer = 0 To af.Length - 1
                af(i) = a(i).ToSingle()
            Next

            For i As Integer = 0 To bf.Length - 1
                bf(i) = b(i).ToSingle()
            Next

            Return BatchedGemmCpu(af, bf, batch, m, n, k)
        End Function

        Private Sub ValidateMmaInputs(lenA As Integer, lenB As Integer,
                                      batch As Integer, m As Integer, n As Integer, k As Integer,
                                      tag As String)
            If batch <= 0 OrElse m <= 0 OrElse n <= 0 OrElse k <= 0 Then
                Throw New ArgumentOutOfRangeException("batch / m / n / k 必须为正数")
            End If
            If lenA <> batch * m * k Then Throw New ArgumentException($"{tag} A 长度 {lenA} 与 batch*{m}*{k} 不一致")
            If lenB <> batch * k * n Then Throw New ArgumentException($"{tag} B 长度 {lenB} 与 batch*{k}*{n} 不一致")
        End Sub

        Private Function HasKernel(engine As CudaEngine, name As String) As Boolean
            Dim kernel As CudaKernel = Nothing
            Return engine.TryGetKernel(name, kernel)
        End Function

        Private Sub RequireMinLength(name As String, buffer As DeviceBuffer(Of Single), minCount As Integer)
            If buffer Is Nothing Then Throw New ArgumentNullException(name)
            If buffer.Count < minCount Then
                Throw New ArgumentException($"{name} 长度 {buffer.Count} 小于所需 {minCount}")
            End If
        End Sub

        Private Sub RequireMinLength(name As String, buffer As DeviceBuffer(Of Double), minCount As Integer)
            If buffer Is Nothing Then Throw New ArgumentNullException(name)
            If buffer.Count < minCount Then
                Throw New ArgumentException($"{name} 长度 {buffer.Count} 小于所需 {minCount}")
            End If
        End Sub

        Private Sub RequireLength(name As String, buffer As DeviceBuffer(Of Single),
                                  expected As Integer, hint As String)
            If buffer Is Nothing Then Throw New ArgumentNullException(name)

            If buffer.Count <> expected Then
                Throw New ArgumentException($"{name} 长度 {buffer.Count} 与预期 {expected} 不一致（{hint}）")
            End If
        End Sub
    End Module
End Namespace
