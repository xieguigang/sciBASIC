Option Strict On
Option Explicit On

Imports System
Imports System.IO

Namespace Zstd

    ''' <summary>
    ''' Zstandard 压缩写入流。写入的数据在 Flush 或 Dispose 时压缩为标准 zstd frame 写出。
    ''' <para>
    ''' 每次 Flush 会把当前缓冲写成一个完整的 frame；多次 Flush 产生的是多个拼接的标准 frame，
    ''' Zstandard 规范允许拼接 frame。leaveOpen 为 False 时释放本流会同时释放底层输出流。
    ''' </para>
    ''' </summary>
    Public NotInheritable Class ZstdOutputStream
        Inherits Stream

        Private ReadOnly _output As Stream
        Private ReadOnly _leaveOpen As Boolean
        Private ReadOnly _level As Integer
        Private ReadOnly _buffer As New MemoryStream()
        Private _disposed As Boolean

        ''' <summary>创建一个 Zstandard 压缩写入流。</summary>
        ''' <param name="output">接收压缩数据的流，必须可写。</param>
        ''' <param name="level">压缩级别，默认 <see cref="Zstd.DefaultCompressionLevel"/>。</param>
        ''' <param name="leaveOpen">释放本流时是否保留 output 打开。</param>
        ''' <exception cref="ArgumentNullException"><paramref name="output"/> 为 Nothing。</exception>
        ''' <exception cref="ArgumentException">输出流不可写。</exception>
        Public Sub New(output As Stream,
                       Optional level As Integer = Zstd.DefaultCompressionLevel,
                       Optional leaveOpen As Boolean = False)
            If output Is Nothing Then Throw New ArgumentNullException(NameOf(output))
            If Not output.CanWrite Then Throw New ArgumentException("输出流必须可写。", NameOf(output))

            _output = output
            _leaveOpen = leaveOpen
            _level = level
        End Sub

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property

        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property

        Public Overrides Sub Flush()
            ThrowIfDisposed()
            FlushBuffer()
            _output.Flush()
        End Sub

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            ThrowIfDisposed()
            If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
            If offset < 0 OrElse count < 0 OrElse offset > buffer.Length OrElse count > buffer.Length - offset Then
                Throw New ArgumentOutOfRangeException("offset/count 超出了缓冲区范围。")
            End If
            If count = 0 Then Return

            _buffer.Write(buffer, offset, count)
        End Sub

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Throw New NotSupportedException()
        End Function

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub

        Private Sub FlushBuffer()
            If _buffer.Length = 0 Then Return

            Dim raw As Byte() = _buffer.GetBuffer()
            Dim length As Integer = CInt(_buffer.Length)
            Dim packed As Byte() = ZstdManagedEncoder.Compress(raw, 0, length, _level)
            _output.Write(packed, 0, packed.Length)
            _buffer.SetLength(0)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso Not _disposed Then
                _disposed = True
                Try
                    FlushBuffer()
                    _output.Flush()
                Finally
                    _buffer.Dispose()
                    If Not _leaveOpen Then _output.Dispose()
                End Try
            End If
            MyBase.Dispose(disposing)
        End Sub

        Private Sub ThrowIfDisposed()
            If _disposed Then Throw New ObjectDisposedException(NameOf(ZstdOutputStream))
        End Sub

    End Class
End Namespace
