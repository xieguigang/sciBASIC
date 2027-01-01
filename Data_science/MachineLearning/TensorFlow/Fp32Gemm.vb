' ---------------------------------------------------------------------------
' 混合精度（hotspot FP32）扁平矩阵乘：GPU CUDA 优先，SIMD+Parallel 回退。
'
' 策略边界（与仓库既有的 MixedPrecisionPolicy 一致）：
'   * 热点 GEMM（投影 / FFN / 注意力加权等算力密集算子）走 FP32；
'   * 其余数值敏感计算（RMSNorm / softmax / 损失 / 梯度 / 优化器）保持 FP64。
'
' 权重缓存：
'   * 每个主机 Double() 权重只窄化一次为 Single() 与 TensorF；
'   * GPU 可用时钉住权重（设备常驻显存），避免每次推理重复上传；
'   * 版本变化（训练更新）时自动重建。
'
' GPU 后端激活：
'   * 本程序集不直接依赖任何 CUDA 实现。持有 GPU 具体实现的程序集
'     （例如 ILCudaTensor 之上的封装）通过
'     <see cref="MixedPrecisionGemm.GpuBackendInitializer"/> 注册一个幂等的
'     激活器，即可在首次热点 GEMM 时自动把 TensorF 切到 CUDA 后端；
'     未注册时仅使用当前已注册的 TensorF.computeKernelF 后端。
' ---------------------------------------------------------------------------

Imports System.Numerics
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute

''' <summary>
''' 一次主机数组到 FP32 的转换结果（含供 GPU 使用的 TensorF 视图）。
''' </summary>
Public Class Fp32Buffer

    ''' <summary>行优先单精度数组。</summary>
    Public ReadOnly Data As Single()
    ''' <summary>与 <see cref="Data"/> 共享底层数组的 TensorF 视图。</summary>
    Public ReadOnly Tensor As TensorF
    ''' <summary>各维度大小。</summary>
    Public ReadOnly Shape As Integer()

    ''' <summary>该缓冲是否为可缓存的权重（参与设备常驻显存钉住优化）。</summary>
    Public IsWeight As Boolean

    Friend ReadOnly Source As Double()
    Friend ReadOnly SourceVersion As Long
    Friend PinnedBackend As Object

    ''' <summary>
    ''' 创建 FP32 缓冲。<paramref name="source"/>/<paramref name="version"/> 用于权重缓存
    ''' 的 Double 源数组与版本跟踪；临时数据缓冲可不提供。
    ''' </summary>
    Public Sub New(data As Single(), shape As Integer(),
                   Optional source As Double() = Nothing,
                   Optional version As Long = Long.MinValue)
        If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
        If shape Is Nothing Then Throw New ArgumentNullException(NameOf(shape))

        Me.Data = data
        Me.Shape = CType(shape.Clone(), Integer())
        Me.Tensor = TensorF.Wrap(data, Me.Shape)
        Me.Source = source
        Me.SourceVersion = version
    End Sub

End Class

''' <summary>
''' 面向热点矩阵乘的混合精度执行器：GPU CUDA（FP32 内核）优先，CPU 使用 SIMD(FP32)+Parallel 回退。
''' </summary>
Public Module MixedPrecisionGemm

    ''' <summary>是否允许使用 GPU 上的 FP32 计算路径。</summary>
    Public Property UseGpu As Boolean = True

    ''' <summary>是否自动尝试启用 CUDA 后端（幂等，失败后自动回退 SIMD）。</summary>
    Public Property AutoEnableGpu As Boolean = True

    ''' <summary>走 GPU 的最小乘加规模（m·k·n）；低于该值交给 SIMD+Parallel。</summary>
    Public Property GpuMinOps As Long = 262144L

    ''' <summary>CPU 路径启用并行与向量化的最小乘加规模。</summary>
    Public Property ParallelThreshold As Long = 32768L

    ''' <summary>
    ''' 可选的 GPU 后端激活器：由持有 CUDA 具体实现的程序集注册（要求幂等、失败不抛异常）。
    ''' </summary>
    Public Property GpuBackendInitializer As Func(Of Boolean)

    Private _gpuChecked As Boolean
    Private _gpuFailed As Boolean
    Private _lastGpuError As String
    Private _gpuCalls As Long
    Private _cpuCalls As Long
    Private _fallbackCalls As Long
    Private ReadOnly _cacheLock As New Object()
    Private ReadOnly _weights As New ConditionalWeakTable(Of Double(), Fp32Buffer)

    ''' <summary>成功通过 GPU 内核执行的矩阵乘次数。</summary>
    Public ReadOnly Property GpuCalls As Long
        Get
            Return Interlocked.Read(_gpuCalls)
        End Get
    End Property

    ''' <summary>走 CPU SIMD+Parallel 路径的矩阵乘次数。</summary>
    Public ReadOnly Property CpuCalls As Long
        Get
            Return Interlocked.Read(_cpuCalls)
        End Get
    End Property

    ''' <summary>GPU 路径失败后回退到 CPU 的次数。</summary>
    Public ReadOnly Property FallbackCalls As Long
        Get
            Return Interlocked.Read(_fallbackCalls)
        End Get
    End Property

    ''' <summary>最近一次 GPU 失败原因（成功时为空）。</summary>
    Public ReadOnly Property LastGpuError As String
        Get
            Return _lastGpuError
        End Get
    End Property

    ''' <summary>当前是否处于可用的 CUDA FP32 后端之上。</summary>
    Public ReadOnly Property GpuActive As Boolean
        Get
            Return GetGpuKernel() IsNot Nothing
        End Get
    End Property

    ''' <summary>重置 GPU 失败状态并清空权重缓存（测试/重新注册后端后调用）。</summary>
    Public Sub ResetState()
        _gpuFailed = False
        _gpuChecked = False
        _lastGpuError = Nothing
        SyncLock _cacheLock
            _weights.Clear()
        End SyncLock
    End Sub

    ''' <summary>
    ''' 把 Double() 权重窄化为缓存的 FP32 缓冲；同一个数组只转换一次。
    ''' </summary>
    ''' <param name="source">行优先主机权重数组。</param>
    ''' <param name="shape">权重形状。</param>
    ''' <param name="version">源张量版本号；为 <see cref="Long.MinValue"/> 时忽略版本检查。</param>
    Public Function GetWeightBuffer(source As Double(), shape As Integer(),
                                    Optional version As Long = Long.MinValue) As Fp32Buffer
        If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
        If shape Is Nothing Then Throw New ArgumentNullException(NameOf(shape))

        SyncLock _cacheLock
            Dim existing As Fp32Buffer = Nothing

            If _weights.TryGetValue(source, existing) AndAlso
               SameShape(existing.Shape, shape) AndAlso
               (version = Long.MinValue OrElse existing.SourceVersion = version) Then
                Return existing
            End If

            Dim singles = convertToSingle(source)
            Dim created As New Fp32Buffer(singles, shape, source, version) With {.IsWeight = True}

            If existing IsNot Nothing Then _weights.Remove(source)
            _weights.Add(source, created)

            Return created
        End SyncLock
    End Function

    ''' <summary>
    ''' 把临时 Double() 数据转换为 FP32 缓冲（不进入权重缓存）。
    ''' </summary>
    ''' <param name="source">行优先主机数组。</param>
    ''' <param name="shape">形状。</param>
    Public Function ToFp32(source As Double(), shape As Integer()) As Fp32Buffer
        If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
        If shape Is Nothing Then Throw New ArgumentNullException(NameOf(shape))

        Return New Fp32Buffer(convertToSingle(source), shape)
    End Function

    ''' <summary>
    ''' FP32 矩阵乘：<c>C[m, n] = A[m, k] · B[k, n]</c>，结果以 FP64 返回以便后续非热点计算保持双精度。
    ''' </summary>
    ''' <param name="a">左矩阵（形状 m×k）。</param>
    ''' <param name="b">右矩阵（形状 k×n）。</param>
    ''' <param name="m">输出行数。</param>
    ''' <param name="k">内维。</param>
    ''' <param name="n">输出列数。</param>
    Public Function MatMul(a As Fp32Buffer, b As Fp32Buffer, m As Integer, k As Integer, n As Integer) As Double()
        If m <= 0 OrElse k <= 0 OrElse n <= 0 Then Return Array.Empty(Of Double)()
        If a Is Nothing OrElse b Is Nothing Then Throw New ArgumentNullException("a/b")

        Dim ops As Long = CLng(m) * k * n
        Dim kernel = GetGpuKernel()

        If kernel IsNot Nothing AndAlso ops >= GpuMinOps Then
            If Not b.IsWeight OrElse TryPinWeight(b, kernel) Then
                Dim result As Single() = Nothing

                Try
                    Dim product As TensorF = kernel.MatMul(a.Tensor, b.Tensor)

                    If product IsNot Nothing Then
                        result = product.Data
                    End If
                Catch ex As Exception
                    _lastGpuError = ex.Message
                    _gpuFailed = True
                End Try

                If result IsNot Nothing Then
                    Interlocked.Increment(_gpuCalls)
                    Return toDouble(result)
                Else
                    Interlocked.Increment(_fallbackCalls)
                End If
            End If
        End If

        Interlocked.Increment(_cpuCalls)
        Return CpuMatMul(a.Data, b.Data, m, k, n)
    End Function

    ''' <summary>
    ''' FP32 转置右矩阵乘：<c>C[m, n] = A[m, k] · B[n, k]</c>（用于 PyTorch <c>[out, in]</c> 布局的权重）。
    ''' </summary>
    ''' <param name="x">左矩阵，行优先 <c>[m, k]</c>。</param>
    ''' <param name="w">权重矩阵，行优先 <c>[n, k]</c>。</param>
    ''' <param name="m">输出行数。</param>
    ''' <param name="n">输出列数。</param>
    ''' <param name="k">内维。</param>
    Public Function MatMulTransposed(x As Double(), w As Double(),
                                     m As Integer, n As Integer, k As Integer) As Double()
        If m <= 0 OrElse n <= 0 OrElse k <= 0 Then Return Array.Empty(Of Double)()
        If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
        If w Is Nothing Then Throw New ArgumentNullException(NameOf(w))

        Dim xBuf = ToFp32(x, {m, k})
        Dim wBuf = GetWeightBuffer(w, {n, k})
        Dim y(m * n - 1) As Double

        Call MatMulTransposedTo(xBuf.Data, 0, wBuf.Data, 0, y, 0, m, n, k)

        Interlocked.Increment(_cpuCalls)
        Return y
    End Function

    ''' <summary>
    ''' 单精度切片转置乘：<c>y[m, n] = x[m, k] · w[n, k]</c>，使用 SIMD(FP32)+Parallel 计算。
    ''' </summary>
    Public Sub MatMulTransposedTo(x As Single(), xOffset As Integer,
                                  w As Single(), wOffset As Integer,
                                  y As Double(), yOffset As Integer,
                                  m As Integer, n As Integer, k As Integer)
        If m <= 0 OrElse n <= 0 OrElse k <= 0 Then Return

        Dim total As Long = CLng(m) * n
        Dim workOps As Long = total * k

        If workOps >= ParallelThreshold AndAlso total >= 4 Then
            System.Threading.Tasks.Parallel.For(0, m * n,
                Sub(idx)
                    Dim i = idx \ n
                    Dim j = idx - i * n
                    y(yOffset + idx) = dotSingle(x, xOffset + i * k, w, wOffset + j * k, k)
                End Sub)
        Else
            For i As Integer = 0 To m - 1
                For j As Integer = 0 To n - 1
                    y(yOffset + i * n + j) = dotSingle(x, xOffset + i * k, w, wOffset + j * k, k)
                Next
            Next
        End If
    End Sub

    ''' <summary>取得当前 CUDA FP32 内核；按需调用已注册的后端激活器并缓存失败状态。</summary>
    Private Function GetGpuKernel() As ITensorComputeF
        If Not UseGpu OrElse _gpuFailed Then Return Nothing

        If AutoEnableGpu AndAlso Not _gpuChecked Then
            SyncLock _cacheLock
                If Not _gpuChecked Then
                    _gpuChecked = True

                    Dim initializer As Func(Of Boolean) = GpuBackendInitializer

                    If initializer IsNot Nothing Then
                        Try
                            Call initializer()
                        Catch ex As Exception
                            _lastGpuError = ex.Message
                            _gpuFailed = True
                        End Try
                    End If
                End If
            End SyncLock
        End If

        If _gpuFailed Then Return Nothing

        Dim kernel = TensorF.computeKernelF

        If kernel Is Nothing Then Return Nothing
        If kernel.Name Is Nothing OrElse Not kernel.Name.StartsWith("CUDA", StringComparison.OrdinalIgnoreCase) Then
            Return Nothing
        End If

        Return kernel
    End Function

    ''' <summary>把权重缓冲钉成设备常驻显存；失败时标记 GPU 不可用并退回 CPU。</summary>
    Private Function TryPinWeight(buffer As Fp32Buffer, kernel As ITensorComputeF) As Boolean
        If ReferenceEquals(buffer.PinnedBackend, kernel) Then Return True

        Try
            If kernel.IsDevicePinned(buffer.Tensor) Then
                buffer.PinnedBackend = kernel
                Return True
            End If

            If Not kernel.SupportsDeviceResidency Then Return True

            Dim pinned = kernel.PinDevice(buffer.Tensor, "weight", zeroFill:=False)

            If pinned OrElse kernel.IsDevicePinned(buffer.Tensor) Then
                buffer.PinnedBackend = kernel
                Return True
            End If
        Catch ex As Exception
            _lastGpuError = ex.Message
            _gpuFailed = True
            Return False
        End Try

        Return True
    End Function

    ''' <summary>CPU SIMD(FP32)+Parallel 矩阵乘实现。</summary>
    Private Function CpuMatMul(x As Single(), b As Single(), m As Integer, k As Integer, n As Integer) As Double()
        Dim y As Single() = New Single(m * n - 1) {}
        Dim width As Integer = Vector(Of Single).Count
        Dim ops As Long = CLng(m) * k * n

        If n >= 256 AndAlso ops >= ParallelThreshold Then
            ' 列分块 + 并行：权重按列块只读一次，输出块保留在 L2 内累加。
            Dim blockWidth As Integer = 65536 \ System.Math.Max(1, m)
            Dim cores As Integer = System.Math.Max(1, Environment.ProcessorCount)

            blockWidth = System.Math.Min(blockWidth, 1024)
            blockWidth = System.Math.Min(blockWidth, System.Math.Max(width, ((n + cores - 1) \ cores + width - 1) \ width * width))
            blockWidth = System.Math.Max(width, (blockWidth \ width) * width)
            blockWidth = System.Math.Min(blockWidth, n)

            Dim blocks As Integer = (n + blockWidth - 1) \ blockWidth

            System.Threading.Tasks.Parallel.For(0, blocks,
                Sub(bi)
                    Dim j0 = bi * blockWidth
                    Dim j1 = System.Math.Min(n, j0 + blockWidth)
                    Dim w = j1 - j0

                    For i As Integer = 0 To m - 1
                        Array.Clear(y, i * n + j0, w)
                    Next

                    For p As Integer = 0 To k - 1
                        Dim bo = p * n + j0

                        For i As Integer = 0 To m - 1
                            Dim a = x(i * k + p)
                            If a = 0.0F Then Continue For

                            Dim yo = i * n + j0
                            Dim j = 0
                            Dim va = New Vector(Of Single)(a)

                            While j <= w - width
                                Dim vy = New Vector(Of Single)(y, yo + j)
                                Dim vb = New Vector(Of Single)(b, bo + j)
                                Vector.Add(vy, Vector.Multiply(vb, va)).CopyTo(y, yo + j)
                                j += width
                            End While

                            While j < w
                                y(yo + j) += a * b(bo + j)
                                j += 1
                            End While
                        Next
                    Next
                End Sub)
        ElseIf m >= 2 AndAlso ops >= ParallelThreshold Then
            System.Threading.Tasks.Parallel.For(0, m,
                Sub(i)
                    Dim yo = i * n
                    Dim xo = i * k

                    For p As Integer = 0 To k - 1
                        Dim a = x(xo + p)
                        If a = 0.0F Then Continue For

                        Dim bo = p * n
                        Dim j = 0
                        Dim va = New Vector(Of Single)(a)

                        While j <= n - width
                            Dim vy = New Vector(Of Single)(y, yo + j)
                            Dim vb = New Vector(Of Single)(b, bo + j)
                            Vector.Add(vy, Vector.Multiply(vb, va)).CopyTo(y, yo + j)
                            j += width
                        End While

                        While j < n
                            y(yo + j) += a * b(bo + j)
                            j += 1
                        End While
                    Next
                End Sub)
        Else
            For i As Integer = 0 To m - 1
                Dim yo = i * n
                Dim xo = i * k

                For p As Integer = 0 To k - 1
                    Dim a = x(xo + p)
                    If a = 0.0F Then Continue For

                    Dim bo = p * n
                    Dim j = 0
                    Dim va = New Vector(Of Single)(a)

                    While j <= n - width
                        Dim vy = New Vector(Of Single)(y, yo + j)
                        Dim vb = New Vector(Of Single)(b, bo + j)
                        Vector.Add(vy, Vector.Multiply(vb, va)).CopyTo(y, yo + j)
                        j += width
                    End While

                    While j < n
                        y(yo + j) += a * b(bo + j)
                        j += 1
                    End While
                Next
            Next
        End If

        Return toDouble(y)
    End Function

    ''' <summary>SIMD(FP32) 点积，使用 4 路向量累加器提高吞吐并降低单路舍入误差。</summary>
    Private Function dotSingle(a As Single(), aOffset As Integer,
                                      b As Single(), bOffset As Integer, k As Integer) As Double
        Dim width As Integer = Vector(Of Single).Count
        Dim stride As Integer = width * 4
        Dim v0 As Vector(Of Single) = Vector(Of Single).Zero
        Dim v1 As Vector(Of Single) = Vector(Of Single).Zero
        Dim v2 As Vector(Of Single) = Vector(Of Single).Zero
        Dim v3 As Vector(Of Single) = Vector(Of Single).Zero
        Dim i As Integer = 0

        While i <= k - stride
            v0 = Vector.Add(v0, Vector.Multiply(New Vector(Of Single)(a, aOffset + i), New Vector(Of Single)(b, bOffset + i)))
            v1 = Vector.Add(v1, Vector.Multiply(New Vector(Of Single)(a, aOffset + i + width), New Vector(Of Single)(b, bOffset + i + width)))
            v2 = Vector.Add(v2, Vector.Multiply(New Vector(Of Single)(a, aOffset + i + width * 2), New Vector(Of Single)(b, bOffset + i + width * 2)))
            v3 = Vector.Add(v3, Vector.Multiply(New Vector(Of Single)(a, aOffset + i + width * 3), New Vector(Of Single)(b, bOffset + i + width * 3)))
            i += stride
        End While

        While i <= k - width
            v0 = Vector.Add(v0, Vector.Multiply(New Vector(Of Single)(a, aOffset + i), New Vector(Of Single)(b, bOffset + i)))
            i += width
        End While

        Dim acc = Vector.Add(Vector.Add(v0, v1), Vector.Add(v2, v3))
        Dim total As Double = 0.0

        For lane As Integer = 0 To width - 1
            total += CDbl(acc(lane))
        Next

        While i < k
            total += CDbl(a(aOffset + i)) * CDbl(b(bOffset + i))
            i += 1
        End While

        Return total
    End Function

    ''' <summary>并行/向量化 Double -> Single 窄化。</summary>
    Private Function convertToSingle(source As Double()) As Single()
        Dim result As Single() = New Single(source.Length - 1) {}

        If source.Length >= 131072 Then
            Dim chunks As Integer = System.Math.Max(1, System.Math.Min(Environment.ProcessorCount, source.Length \ 32768))
            Dim chunkSize As Integer = (source.Length + chunks - 1) \ chunks

            System.Threading.Tasks.Parallel.For(0, chunks,
                Sub(c)
                    Dim s = c * chunkSize
                    Dim e = System.Math.Min(source.Length, s + chunkSize)

                    For i As Integer = s To e - 1
                        result(i) = CSng(source(i))
                    Next
                End Sub)
        Else
            For i As Integer = 0 To source.Length - 1
                result(i) = CSng(source(i))
            Next
        End If

        Return result
    End Function

    Private Function toDouble(source As Single()) As Double()
        Dim result As Double() = New Double(source.Length - 1) {}

        If source.Length >= 131072 Then
            Dim chunks As Integer = System.Math.Max(1, System.Math.Min(Environment.ProcessorCount, source.Length \ 32768))
            Dim chunkSize As Integer = (source.Length + chunks - 1) \ chunks

            System.Threading.Tasks.Parallel.For(0, chunks,
                Sub(c)
                    Dim s = c * chunkSize
                    Dim e = System.Math.Min(source.Length, s + chunkSize)

                    For i As Integer = s To e - 1
                        result(i) = CDbl(source(i))
                    Next
                End Sub)
        Else
            For i As Integer = 0 To source.Length - 1
                result(i) = CDbl(source(i))
            Next
        End If

        Return result
    End Function

    Private Function SameShape(a As Integer(), b As Integer()) As Boolean
        If a Is Nothing OrElse b Is Nothing OrElse a.Length <> b.Length Then Return False

        For i As Integer = 0 To a.Length - 1
            If a(i) <> b(i) Then Return False
        Next

        Return True
    End Function

End Module
