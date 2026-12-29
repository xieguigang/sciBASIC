Option Strict On
Option Explicit On

Imports System
Imports System.IO
Imports std = System.Math

Namespace Zstd

    ''' <summary>
    ''' Zstandard 解压读取流。首次读取时读取并解压底层流中的全部标准 zstd frame
    ''' （支持拼接 frame 与可跳过分块），随后按顺序提供解压后的数据。
    ''' </summary>
    Public NotInheritable Class ZstdInputStream
        Inherits Stream

        Private ReadOnly _input As Stream
        Private ReadOnly _leaveOpen As Boolean
        Private _data As Byte()
        Private _position As Integer
        Private _loaded As Boolean
        Private _disposed As Boolean

        ''' <summary>创建一个 Zstandard 解压读取流。</summary>
        ''' <param name="input">包含压缩数据的流，必须可读。</param>
        ''' <param name="leaveOpen">释放本流时是否保留 input 打开。</param>
        ''' <exception cref="ArgumentNullException"><paramref name="input"/> 为 Nothing。</exception>
        ''' <exception cref="ArgumentException">输入流不可读。</exception>
        Public Sub New(input As Stream, Optional leaveOpen As Boolean = False)
            If input Is Nothing Then Throw New ArgumentNullException(NameOf(input))
            If Not input.CanRead Then Throw New ArgumentException("输入流必须可读。", NameOf(input))

            _input = input
            _leaveOpen = leaveOpen
        End Sub

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return True
            End Get
        End Property

        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return False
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

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            ThrowIfDisposed()
            If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
            If offset < 0 OrElse count < 0 OrElse offset > buffer.Length OrElse count > buffer.Length - offset Then
                Throw New ArgumentOutOfRangeException("offset/count 超出了缓冲区范围。")
            End If
            If count = 0 Then Return 0

            EnsureLoaded()
            If _position >= _data.Length Then Return 0

            Dim n As Integer = std.Min(count, _data.Length - _position)
            System.Buffer.BlockCopy(_data, _position, buffer, offset, n)
            _position += n
            Return n
        End Function

        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            Throw New NotSupportedException()
        End Sub

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub

        Public Overrides Sub Flush()
        End Sub

        Private Sub EnsureLoaded()
            If _loaded Then Return

            Using copy As New MemoryStream()
                _input.CopyTo(copy)
                Dim raw As Byte() = copy.ToArray()
                If raw.Length = 0 Then
                    _data = Array.Empty(Of Byte)()
                Else
                    _data = ZstdManagedDecoder.Decompress(raw, 0, raw.Length)
                End If
            End Using

            _position = 0
            _loaded = True
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso Not _disposed Then
                _disposed = True
                If Not _leaveOpen Then _input.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub

        Private Sub ThrowIfDisposed()
            If _disposed Then Throw New ObjectDisposedException(NameOf(ZstdInputStream))
        End Sub

    End Class
End Namespace
