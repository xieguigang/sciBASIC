' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow
'  Data_science\MachineLearning\TensorFlow\Compute\FlatGemm.vb
' /********************************************************************************/

Imports System.Numerics
Imports System.Threading.Tasks
Imports Microsoft.VisualBasic.Math.SIMD

Namespace Compute

    ''' <summary>
    ''' 面向推理的扁平（一维数组）GEMM：支持 lda/ldb/ldc 与行内 SIMD 点积。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 与 <see cref="ITensorCompute.MatMul"/> 的三重循环实现相比，这里把"权重按输出行连续存放"
    ''' 的事实利用起来：<c>y[i, j] = dot(x[i], w[j])</c>，内层是一次连续内存的 FMA 点积，
    ''' 不需要转置或打包权重；配合 <c>Parallel.For</c> 即可获得接近 BLAS 的吞吐。
    ''' </para>
    ''' <para>
    ''' 两种布局：
    ''' <list type="bullet">
    ''' <item><see cref="MatMulTransposed"/>：右矩阵为 <c>[n, k]</c>（PyTorch 的 <c>[out, in]</c> 权重），
    ''' 用于 <c>x @ Wᵀ</c>，即所有 Linear / QKV / FFN 投影；</item>
    ''' <item><see cref="MatMul"/>：右矩阵为 <c>[k, n]</c>，用于注意力里的 <c>P @ V</c>。</item>
    ''' </list>
    ''' </para>
    ''' <para>
    ''' 所有参数都显式给出前导维，因此可以直接对"同一块大矩阵中的按头切片"做零拷贝计算，
    ''' 例如 q 的第 h 个头是 <c>offset = h * dKv, ldx = nHeads * dKv</c>。
    ''' </para>
    ''' </remarks>
    Public Module FlatGemm

        ''' <summary>启用行并行的最小输出元素数（<c>m * n</c>）。</summary>
        Public Const ParallelThreshold As Long = 131072

        ''' <summary>
        ''' <c>y[i, j] = Σ_p x[i, p] * w[j, p]</c>（右矩阵为 <c>[n, k]</c>，即 <c>x @ Wᵀ</c>）。
        ''' </summary>
        ''' <param name="x">左矩阵基址，形状 <c>[m, k]</c>，前导维 <paramref name="ldx"/></param>
        ''' <param name="ldx">左矩阵行跨度（&gt;= k）</param>
        ''' <param name="w">右矩阵基址，形状 <c>[n, k]</c>，前导维 <paramref name="ldw"/></param>
        ''' <param name="ldw">右矩阵行跨度（&gt;= k）</param>
        ''' <param name="y">输出基址，形状 <c>[m, n]</c>，前导维 <paramref name="ldy"/></param>
        ''' <param name="ldy">输出行跨度（&gt;= n）</param>
        ''' <param name="m">输出行数</param>
        ''' <param name="n">输出列数（右矩阵行数）</param>
        ''' <param name="k">内维</param>
        Public Sub MatMulTransposed(x As Double(), ldx As Integer,
                                    w As Double(), ldw As Integer,
                                    y As Double(), ldy As Integer,
                                    m As Integer, n As Integer, k As Integer)
            Call validateTransposed(x, ldx, w, ldw, y, ldy, m, n, k)

            If m <= 0 OrElse n <= 0 OrElse k <= 0 Then Return

            If m >= 2 AndAlso CLng(m) * n >= ParallelThreshold Then
                Call System.Threading.Tasks.Parallel.For(0, m,
                    Sub(i)
                        Dim xo As Integer = i * ldx
                        Dim yo As Integer = i * ldy

                        For j As Integer = 0 To n - 1
                            y(yo + j) = SIMDIntrinsics.DotFma(x, xo, w, j * ldw, k)
                        Next
                    End Sub)
            ElseIf n >= ParallelThreshold Then
                ' 单行（单序列推理）时列方向并行，避免只有一个工作线程
                Call System.Threading.Tasks.Parallel.For(0, n,
                    Sub(j)
                        y(j) = SIMDIntrinsics.DotFma(x, 0, w, j * ldw, k)
                    End Sub)
            Else
                For i As Integer = 0 To m - 1
                    Dim xo As Integer = i * ldx
                    Dim yo As Integer = i * ldy

                    For j As Integer = 0 To n - 1
                        y(yo + j) = SIMDIntrinsics.DotFma(x, xo, w, j * ldw, k)
                    Next
                Next
            End If
        End Sub

        ''' <summary>
        ''' <c>y[i, j] = Σ_p x[i, p] * b[p, j]</c>（右矩阵为 <c>[k, n]</c>，用于 <c>P @ V</c>）。
        ''' </summary>
        Public Sub MatMul(x As Double(), ldx As Integer,
                          b As Double(), ldb As Integer,
                          y As Double(), ldy As Integer,
                          m As Integer, n As Integer, k As Integer)
            Call validateNN(x, ldx, b, ldb, y, ldy, m, n, k)

            If m <= 0 OrElse n <= 0 OrElse k <= 0 Then Return

            Dim width As Integer = Vector(Of Double).Count

            ' 宽输出（FFN）按列分块并行：每个块内权重行只读一次，输出块常驻 L2。
            If n >= 4096 Then
                Const blockSize As Integer = 2048
                Dim blocks As Integer = (n + blockSize - 1) \ blockSize

                Call System.Threading.Tasks.Parallel.For(0, blocks,
                    Sub(bi)
                        Dim j0 As Integer = bi * blockSize
                        Dim j1 As Integer = System.Math.Min(n, j0 + blockSize)
                        Dim w As Integer = j1 - j0

                        For i As Integer = 0 To m - 1
                            Call Array.Clear(y, i * ldy + j0, w)
                        Next

                        For p As Integer = 0 To k - 1
                            Dim bo As Integer = p * ldb + j0

                            For i As Integer = 0 To m - 1
                                Dim a As Double = x(i * ldx + p)

                                If a = 0.0 Then Continue For

                                Dim yo As Integer = i * ldy + j0
                                Dim j As Integer = 0

                                While j <= w - width
                                    Dim acc = New Vector(Of Double)(b, bo + j)
                                    Dim dst = New Vector(Of Double)(y, yo + j)

                                    Call (acc * a + dst).CopyTo(y, yo + j)
                                    j += width
                                End While

                                While j < w
                                    y(yo + j) += a * b(bo + j)
                                    j += 1
                                End While
                            Next
                        Next
                    End Sub)

                Return
            End If

            ' 窄输出（Q/K/V、P·V）按行并行：每行独立累加，向量化列方向。
            If m >= 8 Then
                Call System.Threading.Tasks.Parallel.For(0, m,
                    Sub(i)
                        Dim xo As Integer = i * ldx
                        Dim yo As Integer = i * ldy

                        Call Array.Clear(y, yo, n)

                        For p As Integer = 0 To k - 1
                            Dim a As Double = x(xo + p)

                            If a = 0.0 Then Continue For

                            Dim bo As Integer = p * ldb
                            Dim j As Integer = 0

                            While j <= n - width
                                Dim acc = New Vector(Of Double)(b, bo + j)
                                Dim dst = New Vector(Of Double)(y, yo + j)

                                Call (acc * a + dst).CopyTo(y, yo + j)
                                j += width
                            End While

                            While j < n
                                y(yo + j) += a * b(bo + j)
                                j += 1
                            End While
                        Next
                    End Sub)

                Return
            End If

            For i As Integer = 0 To m - 1
                Call Array.Clear(y, i * ldy, n)
            Next

            For p As Integer = 0 To k - 1
                Dim bo As Integer = p * ldb

                For i As Integer = 0 To m - 1
                    Dim a As Double = x(i * ldx + p)

                    If a = 0.0 Then Continue For

                    Dim yo As Integer = i * ldy
                    Dim j As Integer = 0

                    While j <= n - width
                        Dim acc = New Vector(Of Double)(b, bo + j)
                        Dim dst = New Vector(Of Double)(y, yo + j)

                        Call (acc * a + dst).CopyTo(y, yo + j)
                        j += width
                    End While

                    While j < n
                        y(yo + j) += a * b(bo + j)
                        j += 1
                    End While
                Next
            Next
        End Sub

        ''' <summary>
        ''' 就地加上一维偏置：<c>y[i, j] += bias[j]</c>（用于注意力分数叠加相对位置偏置）。
        ''' </summary>
        Public Sub AddRowVector(y As Double(), ldy As Integer,
                                bias As Double(), offset As Integer,
                                m As Integer, n As Integer)
            If y Is Nothing Then Throw New ArgumentNullException(NameOf(y))
            If bias Is Nothing Then Throw New ArgumentNullException(NameOf(bias))
            If m < 0 OrElse n < 0 Then Throw New ArgumentOutOfRangeException(NameOf(m))
            If ldy < n Then Throw New ArgumentException("ldy 必须不小于 n")

            For i As Integer = 0 To m - 1
                Dim yo As Integer = i * ldy

                For j As Integer = 0 To n - 1
                    y(yo + j) += bias(offset + j)
                Next
            Next
        End Sub

        Private Sub validateTransposed(x As Double(), ldx As Integer,
                                       w As Double(), ldw As Integer,
                                       y As Double(), ldy As Integer,
                                       m As Integer, n As Integer, k As Integer)
            Call validateCommon(x, ldx, y, ldy, m, n, k)

            If w Is Nothing Then Throw New ArgumentNullException(NameOf(w))
            If ldw < k Then Throw New ArgumentException("ldw 必须不小于内维 k")
            If n > 0 AndAlso k > 0 AndAlso CLng(n - 1) * ldw + k > w.Length Then
                Throw New ArgumentException("右矩阵的切片区间超出数组长度")
            End If
        End Sub

        Private Sub validateNN(x As Double(), ldx As Integer,
                               b As Double(), ldb As Integer,
                               y As Double(), ldy As Integer,
                               m As Integer, n As Integer, k As Integer)
            Call validateCommon(x, ldx, y, ldy, m, n, k)

            If b Is Nothing Then Throw New ArgumentNullException(NameOf(b))
            If ldb < n Then Throw New ArgumentException("ldb 必须不小于列数 n")
            If k > 0 AndAlso n > 0 AndAlso CLng(k - 1) * ldb + n > b.Length Then
                Throw New ArgumentException("右矩阵的切片区间超出数组长度")
            End If
        End Sub

        Private Sub validateCommon(x As Double(), ldx As Integer,
                                   y As Double(), ldy As Integer,
                                   m As Integer, n As Integer, k As Integer)
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If y Is Nothing Then Throw New ArgumentNullException(NameOf(y))
            If m < 0 OrElse n < 0 OrElse k < 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(m), "GEMM 的维度不能为负数")
            End If
            If ldx < k OrElse ldy < n Then
                Throw New ArgumentException("前导维必须不小于对应的内维/列数")
            End If
            If m > 0 AndAlso k > 0 AndAlso CLng(m - 1) * ldx + k > x.Length Then
                Throw New ArgumentException("左矩阵的切片区间超出数组长度")
            End If
            If m > 0 AndAlso n > 0 AndAlso CLng(m - 1) * ldy + n > y.Length Then
                Throw New ArgumentException("输出矩阵的切片区间超出数组长度")
            End If
        End Sub

    End Module

End Namespace
