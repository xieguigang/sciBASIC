' ---------------------------------------------------------------------------
'  Runtime/GpuBufferPool.vb
'
'  可租还的显存缓冲区池，避免逐算子反复 cuMemAlloc / cuMemFree。
'  按元素个数分桶（同一 T 类型），超过缓存上限时直接释放。
' ---------------------------------------------------------------------------

Namespace Runtime

    ''' <summary>一次从 <see cref="GpuBufferPool(Of T)"/> 租借的缓冲区租约；Dispose 时归还。</summary>
    Public NotInheritable Class GpuBufferLease(Of T As Structure)
        Implements IDisposable

        Private _pool As GpuBufferPool(Of T)
        Private _buffer As DeviceBuffer(Of T)
        Private _disposed As Boolean

        Friend Sub New(pool As GpuBufferPool(Of T), buffer As DeviceBuffer(Of T))
            _pool = pool
            _buffer = buffer
        End Sub

        ''' <summary>借到的设备缓冲区（Dispose 后不可再使用）</summary>
        Public ReadOnly Property Buffer As DeviceBuffer(Of T)
            Get
                If _disposed Then Throw New ObjectDisposedException(NameOf(GpuBufferLease(Of T)))
                Return _buffer
            End Get
        End Property

        Public ReadOnly Property Count As Integer
            Get
                If _disposed Then Throw New ObjectDisposedException(NameOf(GpuBufferLease(Of T)))
                Return _buffer.Count
            End Get
        End Property

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True

            Dim pool As GpuBufferPool(Of T) = _pool
            Dim buffer As DeviceBuffer(Of T) = _buffer
            _pool = Nothing
            _buffer = Nothing

            If pool IsNot Nothing AndAlso buffer IsNot Nothing Then
                pool.ReturnCore(buffer)
            End If
        End Sub

    End Class

    ''' <summary>
    ''' 泛型显存缓冲区池（按 <typeparamref name="T"/> 与实际元素个数缓存）。
    ''' </summary>
    Public NotInheritable Class GpuBufferPool(Of T As Structure)
        Implements IDisposable

        Private ReadOnly _free As New Dictionary(Of Integer, Stack(Of DeviceBuffer(Of T)))()
        Private ReadOnly _sync As New Object()

        Private _cachedBytes As Long
        Private _rentedCount As Integer
        Private _createdBytes As Long
        Private _rentCount As Long
        Private _returnCount As Long
        Private _disposed As Boolean

        ''' <summary>最多缓存多少字节的空闲缓冲区（默认 256 MiB）</summary>
        Public Property MaxCachedBytes As Long = 256L * 1024L * 1024L

        ''' <summary>当前池中缓存（空闲）的字节数</summary>
        Public ReadOnly Property CachedBytes As Long
            Get
                SyncLock _sync
                    Return _cachedBytes
                End SyncLock
            End Get
        End Property

        ''' <summary>当前池中缓存（空闲）的缓冲区个数</summary>
        Public ReadOnly Property CachedCount As Integer
            Get
                SyncLock _sync
                    Dim n As Integer = 0

                    For Each stack As Stack(Of DeviceBuffer(Of T)) In _free.Values
                        n += stack.Count
                    Next

                    Return n
                End SyncLock
            End Get
        End Property

        ''' <summary>当前已借出未归还的缓冲区数量</summary>
        Public ReadOnly Property RentedCount As Integer
            Get
                SyncLock _sync
                    Return _rentedCount
                End SyncLock
            End Get
        End Property

        ''' <summary>历史上由本池新建的显存缓冲区总字节数（用于观察复用收益）</summary>
        Public ReadOnly Property TotalCreatedBytes As Long
            Get
                SyncLock _sync
                    Return _createdBytes
                End SyncLock
            End Get
        End Property

        Public ReadOnly Property RentCount As Long
            Get
                SyncLock _sync
                    Return _rentCount
                End SyncLock
            End Get
        End Property

        Public ReadOnly Property ReturnCount As Long
            Get
                SyncLock _sync
                    Return _returnCount
                End SyncLock
            End Get
        End Property

        ''' <summary>租借一个至少包含 <paramref name="count"/> 个 T 元素的设备缓冲区。</summary>
        Public Function Rent(count As Integer) As GpuBufferLease(Of T)
            If count <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            If _disposed Then Throw New ObjectDisposedException(GetType(GpuBufferPool(Of T)).Name)

            Dim buffer As DeviceBuffer(Of T) = Nothing

            SyncLock _sync
                Dim stack As Stack(Of DeviceBuffer(Of T)) = Nothing

                If _free.TryGetValue(count, stack) AndAlso stack.Count > 0 Then
                    buffer = stack.Pop()
                    _cachedBytes -= CLng(buffer.ByteSize)
                End If
            End SyncLock

            If buffer Is Nothing Then
                buffer = New DeviceBuffer(Of T)(count)

                SyncLock _sync
                    _createdBytes += CLng(buffer.ByteSize)
                End SyncLock
            End If

            SyncLock _sync
                _rentedCount += 1
                _rentCount += 1
            End SyncLock

            Return New GpuBufferLease(Of T)(Me, buffer)
        End Function

        Friend Sub ReturnCore(buffer As DeviceBuffer(Of T))
            If buffer Is Nothing Then Return

            SyncLock _sync
                _rentedCount -= 1
                _returnCount += 1

                If _disposed OrElse _cachedBytes + CLng(buffer.ByteSize) > MaxCachedBytes Then
                    buffer.Dispose()
                    Return
                End If

                Dim stack As Stack(Of DeviceBuffer(Of T)) = Nothing

                If Not _free.TryGetValue(buffer.Count, stack) Then
                    stack = New Stack(Of DeviceBuffer(Of T))()
                    _free(buffer.Count) = stack
                End If

                stack.Push(buffer)
                _cachedBytes += CLng(buffer.ByteSize)
            End SyncLock
        End Sub

        ''' <summary>释放所有空闲缓存（借出的租约归还时会直接释放）。</summary>
        Public Sub Trim()
            SyncLock _sync
                For Each stack As Stack(Of DeviceBuffer(Of T)) In _free.Values
                    While stack.Count > 0
                        stack.Pop().Dispose()
                    End While
                Next

                _free.Clear()
                _cachedBytes = 0
            End SyncLock
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            Trim()
        End Sub

    End Class

End Namespace
