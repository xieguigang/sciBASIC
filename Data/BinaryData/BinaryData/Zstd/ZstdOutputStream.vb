Option Strict On
Option Explicit On

Imports System.IO

Namespace Zstd

    ''' <summary>
    ''' Zstandard 压缩写入流。写入的数据按标准 zstd frame 输出到底层流。
    ''' <para>
    ''' 释放本流时会结束当前 frame；<paramref name="leaveOpen"/> 为 False 时同时释放
    ''' 底层 <paramref name="output"/>。
    ''' </para>
    ''' </summary>
    Public NotInheritable Class ZstdOutputStream
        Inherits ZstdSharp.CompressionStream

        ''' <summary>创建一个 Zstandard 压缩写入流。</summary>
        ''' <param name="output">接收压缩数据的流，必须可写。</param>
        ''' <param name="level">压缩级别，默认 <see cref="Zstd.DefaultCompressionLevel"/>。</param>
        ''' <param name="leaveOpen">释放本流时是否保留 <paramref name="output"/> 打开。</param>
        ''' <exception cref="ArgumentNullException"><paramref name="output"/> 为 Nothing。</exception>
        ''' <exception cref="ArgumentException">输出流不可写。</exception>
        Public Sub New(output As Stream,
                       Optional level As Integer = Zstd.DefaultCompressionLevel,
                       Optional leaveOpen As Boolean = False)
            MyBase.New(output, level, 0, leaveOpen)
        End Sub

    End Class
End Namespace
