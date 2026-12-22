' ---------------------------------------------------------------------------
'  Runtime/DeviceWeightStore.vb
'
'  设备常驻权重仓库：把 FP32 / FP64 / BF16 / FP16 权重一次性上传到显存，
'  按名字取用；内核参数可直接接收 <see cref="GpuResidentWeight.Memory"/>。
'  支持显存占用统计、下载回读与统一释放。
' ---------------------------------------------------------------------------

Imports Microsoft.VisualBasic.Computing.ILCuda.Precision

Namespace Runtime

    ''' <summary>设备常驻权重的数据类型。</summary>
    Public Enum GpuWeightDType
        Float32 = 0
        BFloat16 = 1
        Float16 = 2
        Float64 = 3
    End Enum

    ''' <summary>一段设备常驻的权重。</summary>
    Public NotInheritable Class GpuResidentWeight

        Public Property Name As String
        Public Property DType As GpuWeightDType
        Public Property Shape As Integer()
        Public Property ElementCount As Integer
        Public Property Bytes As Long
        Public Property Memory As DeviceMemory

        ''' <summary>设备指针（可作为内核参数传递）</summary>
        Public ReadOnly Property DevicePointer As ULong
            Get
                If Memory Is Nothing Then Return 0UL
                Return Memory.Pointer
            End Get
        End Property

        ''' <summary>单个元素字节数</summary>
        Public ReadOnly Property ElementSize As Integer
            Get
                Select Case DType
                    Case GpuWeightDType.Float32
                        Return 4
                    Case GpuWeightDType.Float64
                        Return 8
                    Case GpuWeightDType.BFloat16, GpuWeightDType.Float16
                        Return 2
                    Case Else
                        Return 0
                End Select
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return $"{Name} [{String.Join(",", Shape)}] {DType} ({Bytes} bytes)"
        End Function

    End Class

    ''' <summary>设备常驻权重仓库（按名字管理，生命周期由本对象持有）。</summary>
    Public NotInheritable Class DeviceWeightStore
        Implements IDisposable

        Private ReadOnly _weights As New Dictionary(Of String, GpuResidentWeight)(StringComparer.Ordinal)
        Private _totalBytes As Long
        Private _disposed As Boolean

        Public ReadOnly Property Count As Integer
            Get
                Return _weights.Count
            End Get
        End Property

        Public ReadOnly Property TotalBytes As Long
            Get
                Return _totalBytes
            End Get
        End Property

        ''' <summary>按名称排序的全部权重名。</summary>
        Public Function Names() As String()
            Dim list As New List(Of String)(_weights.Keys)
            list.Sort(StringComparer.Ordinal)
            Return list.ToArray()
        End Function

        Public Function Contains(name As String) As Boolean
            Return _weights.ContainsKey(name)
        End Function

        Public Function GetWeight(name As String) As GpuResidentWeight
            Dim w As GpuResidentWeight = Nothing
            If Not _weights.TryGetValue(name, w) Then
                Throw New KeyNotFoundException($"设备权重仓库中不存在权重 '{name}'")
            End If
            Return w
        End Function

        Public Function TryGetWeight(name As String, ByRef weight As GpuResidentWeight) As Boolean
            Return _weights.TryGetValue(name, weight)
        End Function

        ''' <summary>上传 FP32 权重。</summary>
        Public Function UploadF32(name As String, data As Single(), Optional shape As Integer() = Nothing) As GpuResidentWeight
            ValidateUpload(name, data.Length, shape)
            Dim buffer As New DeviceBuffer(Of Single)(data.Length)
            Try
                buffer.Write(data)
                Return Register(name, GpuWeightDType.Float32, shape, data.Length, buffer.ByteSize, buffer)
            Catch
                buffer.Dispose()
                Throw
            End Try
        End Function

        ''' <summary>上传 FP64 权重。</summary>
        Public Function UploadF64(name As String, data As Double(), Optional shape As Integer() = Nothing) As GpuResidentWeight
            ValidateUpload(name, data.Length, shape)
            Dim buffer As New DeviceBuffer(Of Double)(data.Length)
            Try
                buffer.Write(data)
                Return Register(name, GpuWeightDType.Float64, shape, data.Length, buffer.ByteSize, buffer)
            Catch
                buffer.Dispose()
                Throw
            End Try
        End Function

        ''' <summary>上传 BF16 权重。</summary>
        Public Function UploadBf16(name As String, data As BFloat16(), Optional shape As Integer() = Nothing) As GpuResidentWeight
            ValidateUpload(name, data.Length, shape)
            Dim buffer As New DeviceBuffer(Of BFloat16)(data.Length)
            Try
                buffer.Write(data)
                Return Register(name, GpuWeightDType.BFloat16, shape, data.Length, buffer.ByteSize, buffer)
            Catch
                buffer.Dispose()
                Throw
            End Try
        End Function

        ''' <summary>上传 FP16 权重。</summary>
        Public Function UploadFp16(name As String, data As Float16(), Optional shape As Integer() = Nothing) As GpuResidentWeight
            ValidateUpload(name, data.Length, shape)
            Dim buffer As New DeviceBuffer(Of Float16)(data.Length)
            Try
                buffer.Write(data)
                Return Register(name, GpuWeightDType.Float16, shape, data.Length, buffer.ByteSize, buffer)
            Catch
                buffer.Dispose()
                Throw
            End Try
        End Function

        ' ---- 下载回读 ----

        Public Function DownloadF32(name As String) As Single()
            Dim w As GpuResidentWeight = GetWeight(name)
            RequireDType(w, GpuWeightDType.Float32)
            Using tmp As New DeviceBuffer(Of Single)(w.ElementCount)
                CopyDeviceToDevice(w.Memory, tmp)
                Return tmp.Read()
            End Using
        End Function

        Public Function DownloadF64(name As String) As Double()
            Dim w As GpuResidentWeight = GetWeight(name)
            RequireDType(w, GpuWeightDType.Float64)
            Using tmp As New DeviceBuffer(Of Double)(w.ElementCount)
                CopyDeviceToDevice(w.Memory, tmp)
                Return tmp.Read()
            End Using
        End Function

        Public Function DownloadBf16(name As String) As BFloat16()
            Dim w As GpuResidentWeight = GetWeight(name)
            RequireDType(w, GpuWeightDType.BFloat16)
            Using tmp As New DeviceBuffer(Of BFloat16)(w.ElementCount)
                CopyDeviceToDevice(w.Memory, tmp)
                Return tmp.Read()
            End Using
        End Function

        Public Function DownloadFp16(name As String) As Float16()
            Dim w As GpuResidentWeight = GetWeight(name)
            RequireDType(w, GpuWeightDType.Float16)
            Using tmp As New DeviceBuffer(Of Float16)(w.ElementCount)
                CopyDeviceToDevice(w.Memory, tmp)
                Return tmp.Read()
            End Using
        End Function

        ''' <summary>移除单个权重并释放其显存。</summary>
        Public Function Remove(name As String) As Boolean
            Dim w As GpuResidentWeight = Nothing

            If Not _weights.TryGetValue(name, w) Then Return False

            _weights.Remove(name)
            _totalBytes -= w.Bytes
            If w.Memory IsNot Nothing Then w.Memory.Dispose()
            w.Memory = Nothing
            Return True
        End Function

        ''' <summary>释放全部权重。</summary>
        Public Sub Clear()
            For Each item As KeyValuePair(Of String, GpuResidentWeight) In _weights
                If item.Value.Memory IsNot Nothing Then item.Value.Memory.Dispose()
                item.Value.Memory = Nothing
            Next

            _weights.Clear()
            _totalBytes = 0
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            Clear()
        End Sub

        ' ---- 内部 ----

        Private Sub ValidateUpload(name As String, count As Integer, shape As Integer())
            If _disposed Then Throw New ObjectDisposedException(NameOf(DeviceWeightStore))
            If String.IsNullOrWhiteSpace(name) Then Throw New ArgumentException("权重名不能为空", NameOf(name))
            If _weights.ContainsKey(name) Then Throw New ArgumentException($"权重 '{name}' 已存在", NameOf(name))
            If count <= 0 Then Throw New ArgumentException("权重数组不能为空", NameOf(name))

            If shape IsNot Nothing Then
                Dim total As Long = 1

                For Each n As Integer In shape
                    If n < 0 Then Throw New ArgumentException("shape 中存在负维度", NameOf(shape))
                    total *= n
                Next

                If total <> count Then
                    Throw New ArgumentException($"shape {String.Join("x", shape)} 的元素数 {total} 与数据长度 {count} 不一致", NameOf(shape))
                End If
            End If
        End Sub

        Private Function Register(name As String, dtype As GpuWeightDType, shape As Integer(),
                                  count As Integer, bytes As ULong, memory As DeviceMemory) As GpuResidentWeight
            Dim actualShape As Integer() = If(shape IsNot Nothing, CType(shape.Clone(), Integer()), New Integer() {count})
            Dim w As New GpuResidentWeight With {
                .Name = name,
                .DType = dtype,
                .Shape = actualShape,
                .ElementCount = count,
                .Bytes = CLng(bytes),
                .Memory = memory
            }

            _weights.Add(name, w)
            _totalBytes += w.Bytes
            Return w
        End Function

        Private Sub RequireDType(w As GpuResidentWeight, dtype As GpuWeightDType)
            If w.DType <> dtype Then
                Throw New InvalidOperationException($"权重 '{w.Name}' 的类型是 {w.DType}，不是 {dtype}")
            End If
        End Sub

        Private Shared Sub CopyDeviceToDevice(src As DeviceMemory, dst As DeviceMemory)
            If src Is Nothing OrElse dst Is Nothing Then Throw New ArgumentNullException()
            If src.ByteSize <> dst.ByteSize Then Throw New ArgumentException("拷贝字节数不一致")

            CudaRuntime.EnsureCurrent()
            CudaDriverApi.Check(
                CudaDriverApi.cuMemcpyDtoD_v2(dst.Pointer, src.Pointer, dst.ByteSize),
                "cuMemcpyDtoD_v2")
        End Sub

    End Class

End Namespace
