Option Strict On
Option Explicit On

Imports System.IO

Namespace Zstd

    ''' <summary>
    ''' Zstandard（RFC 8878）压缩与解压入口。
    ''' <para>
    ''' 本实现为纯托管 VB.NET 代码（从 ZstdSharp 的 zstd v1.6.0 算法移植并改为托管数组访问），
    ''' 不依赖任何原生动态库，也不依赖第三方 NuGet 包，跨平台行为与本项目其它 codec 一致。
    ''' 输出为标准 zstd frame 格式：可与 <c>zstd</c> 命令行、python-zstandard 以及其它
    ''' 语言实现互操作。
    ''' </para>
    ''' <para>
    ''' 需要边写边压缩 / 边读边解压时请使用 <see cref="ZstdOutputStream"/> 与
    ''' <see cref="ZstdInputStream"/>。
    ''' </para>
    ''' </summary>
    Public NotInheritable Class Zstd

        Private Sub New()
        End Sub

        ''' <summary>Zstandard frame 魔数 <c>0xFD2FB528</c>（小端字节 28 B5 2F FD）。</summary>
        Public Const MagicNumber As UInteger = &HFD2FB528UI

        ''' <summary>默认压缩级别，与 zstd 默认值一致。</summary>
        Public Const DefaultCompressionLevel As Integer = 3

        ''' <summary>压缩字节数组，使用 <see cref="DefaultCompressionLevel"/>。</summary>
        ''' <exception cref="ArgumentNullException"><paramref name="input"/> 为 Nothing。</exception>
        Public Shared Function Compress(input As Byte()) As Byte()
            If input Is Nothing Then Throw New ArgumentNullException(NameOf(input))
            Return Compress(input, 0, input.Length, DefaultCompressionLevel)
        End Function

        ''' <summary>压缩字节数组。</summary>
        ''' <param name="input">原始数据。</param>
        ''' <param name="level">压缩级别；zstd 支持负数（更快）到 22（更高压缩率）。</param>
        ''' <exception cref="ArgumentNullException"><paramref name="input"/> 为 Nothing。</exception>
        Public Shared Function Compress(input As Byte(), level As Integer) As Byte()
            If input Is Nothing Then Throw New ArgumentNullException(NameOf(input))
            Return Compress(input, 0, input.Length, level)
        End Function

        ''' <summary>从流中读取全部数据并压缩，使用 <see cref="DefaultCompressionLevel"/>。</summary>
        Public Shared Function Compress(input As Stream) As Byte()
            Return Compress(input, DefaultCompressionLevel)
        End Function

        ''' <summary>从流中读取全部数据并压缩。</summary>
        ''' <exception cref="ArgumentNullException"><paramref name="input"/> 为 Nothing。</exception>
        ''' <exception cref="ArgumentException">输入流不可读。</exception>
        Public Shared Function Compress(input As Stream, level As Integer) As Byte()
            If input Is Nothing Then Throw New ArgumentNullException(NameOf(input))
            If Not input.CanRead Then Throw New ArgumentException("输入流必须可读。", NameOf(input))

            Using copy As New MemoryStream()
                Call input.CopyTo(copy)
                Return Compress(copy.GetBuffer(), 0, CInt(copy.Length), level)
            End Using
        End Function

        ''' <summary>压缩字节数组中从 <paramref name="offset"/> 开始的 <paramref name="count"/> 个字节。</summary>
        ''' <exception cref="ArgumentNullException"><paramref name="input"/> 为 Nothing。</exception>
        Public Shared Function Compress(input As Byte(), offset As Integer, count As Integer,
                                        Optional level As Integer = DefaultCompressionLevel) As Byte()
            If input Is Nothing Then Throw New ArgumentNullException(NameOf(input))
            If offset < 0 OrElse count < 0 OrElse offset > input.Length - count Then
                Throw New ArgumentOutOfRangeException("offset/count 超出了数据范围。")
            End If

            Return ZstdManagedEncoder.Compress(input, offset, count, level)
        End Function

        ''' <summary>解压一个完整的 Zstandard frame（或拼接的多个 frame）。</summary>
        ''' <exception cref="ArgumentNullException"><paramref name="compressed"/> 为 Nothing。</exception>
        ''' <exception cref="InvalidDataException">数据损坏或不是合法的 zstd frame。</exception>
        Public Shared Function Uncompress(compressed As Byte()) As Byte()
            If compressed Is Nothing Then Throw New ArgumentNullException(NameOf(compressed))
            Return Uncompress(compressed, 0, compressed.Length)
        End Function

        ''' <summary>从流中读取一个完整的 Zstandard frame 并解压。</summary>
        ''' <exception cref="ArgumentNullException"><paramref name="input"/> 为 Nothing。</exception>
        ''' <exception cref="ArgumentException">输入流不可读。</exception>
        Public Shared Function Uncompress(input As Stream) As Byte()
            If input Is Nothing Then Throw New ArgumentNullException(NameOf(input))
            If Not input.CanRead Then Throw New ArgumentException("输入流必须可读。", NameOf(input))

            Using copy As New MemoryStream()
                Call input.CopyTo(copy)
                Return Uncompress(copy.GetBuffer(), 0, CInt(copy.Length))
            End Using
        End Function

        ''' <summary>解压字节数组中从 <paramref name="offset"/> 开始的 <paramref name="count"/> 个字节。</summary>
        ''' <exception cref="InvalidDataException">数据损坏或不是合法的 zstd frame。</exception>
        Public Shared Function Uncompress(compressed As Byte(), offset As Integer, count As Integer) As Byte()
            If compressed Is Nothing Then Throw New ArgumentNullException(NameOf(compressed))
            If offset < 0 OrElse count < 0 OrElse offset > compressed.Length - count Then
                Throw New ArgumentOutOfRangeException("offset/count 超出了数据范围。")
            End If

            Return ZstdManagedDecoder.Decompress(compressed, offset, count)
        End Function

        ''' <summary>
        ''' 读取 frame header 中声明的未压缩大小。返回 -1 表示未知或无法解析。
        ''' </summary>
        Public Shared Function GetDecompressedSize(compressed As Byte()) As Long
            If compressed Is Nothing OrElse compressed.Length = 0 Then Return -1L
            Return ZstdManagedDecoder.GetDecompressedSize(compressed, 0, compressed.Length)
        End Function

        ''' <summary>返回压缩 <paramref name="sourceLength"/> 字节所需的输出缓冲上界。</summary>
        ''' <exception cref="ArgumentOutOfRangeException"><paramref name="sourceLength"/> 为负数。</exception>
        Public Shared Function MaxCompressedLength(sourceLength As Integer) As Integer
            If sourceLength < 0 Then Throw New ArgumentOutOfRangeException(NameOf(sourceLength))
            Return ZstdManagedEncoder.CompressBound(sourceLength)
        End Function

        ''' <summary>判断缓冲区开头是否为标准 Zstandard frame 魔数。</summary>
        Public Shared Function IsZstdFrame(compressed As Byte()) As Boolean
            If compressed Is Nothing OrElse compressed.Length < 4 Then Return False
            Return ReadUInt32LE(compressed, 0) = MagicNumber
        End Function

        ''' <summary>判断缓冲区开头是否为可跳过的 frame（magic 0x184D2A50..5F）。</summary>
        Public Shared Function IsSkippableFrame(compressed As Byte()) As Boolean
            If compressed Is Nothing OrElse compressed.Length < 4 Then Return False

            Dim magic As UInteger = ReadUInt32LE(compressed, 0)
            Return magic >= &H184D2A50UI AndAlso magic <= &H184D2A5FUI
        End Function

        ''' <summary>尝试完整解压给定缓冲区，成功返回 True，数据非法返回 False。</summary>
        Public Shared Function IsValidCompressedBuffer(compressed As Byte()) As Boolean
            If compressed Is Nothing OrElse compressed.Length = 0 Then Return False

            Try
                Uncompress(compressed)
                Return True
            Catch ex As InvalidDataException
                Return False
            Catch ex As ArgumentException
                Return False
            End Try
        End Function

        Private Shared Function ReadUInt32LE(buffer As Byte(), index As Integer) As UInteger
            Return CUInt(buffer(index)) Or
                   (CUInt(buffer(index + 1)) << 8) Or
                   (CUInt(buffer(index + 2)) << 16) Or
                   (CUInt(buffer(index + 3)) << 24)
        End Function

    End Class
End Namespace
