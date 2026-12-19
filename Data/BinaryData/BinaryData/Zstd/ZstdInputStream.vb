Option Strict On
Option Explicit On

Imports System.IO

Namespace Zstd

    ''' <summary>
    ''' Zstandard 解压读取流。从底层流按需读取并解压标准 zstd frame。
    ''' <para>
    ''' 支持拼接的多个 frame；默认在流结束时校验 frame 完整性。
    ''' </para>
    ''' </summary>
    Public NotInheritable Class ZstdInputStream
        Inherits ZstdSharp.DecompressionStream

        ''' <summary>创建一个 Zstandard 解压读取流。</summary>
        ''' <param name="input">包含压缩数据的流，必须可读。</param>
        ''' <param name="leaveOpen">释放本流时是否保留 <paramref name="input"/> 打开。</param>
        ''' <exception cref="ArgumentNullException"><paramref name="input"/> 为 Nothing。</exception>
        ''' <exception cref="ArgumentException">输入流不可读。</exception>
        Public Sub New(input As Stream, Optional leaveOpen As Boolean = False)
            MyBase.New(input, 0, True, leaveOpen)
        End Sub

    End Class
End Namespace
