Option Strict On
Option Explicit On

' /********************************************************************************/
'  Microsoft.VisualBasic.Data.IO.Zstd tests
'  Data\BinaryData\BinaryData\test\ZstdTests\ZstdTests.vb
' /********************************************************************************/

Imports System
Imports System.IO
Imports System.Text
Imports Microsoft.VisualBasic.Data.IO.Zstd

''' <summary>
''' Zstandard frame 编解码测试：已知向量、往返、流式与错误输入。
''' </summary>
Friend Module ZstdTests

    ''' <summary>已知向量与魔数识别。</summary>
    Friend Sub Vectors()
        TestSupport.AssertEqual(&HFD2FB528UI, Zstd.MagicNumber, "Zstd 魔数常量")

        Dim emptyFrame As Byte() = TestSupport.HexBytes("28 B5 2F FD 20 00 01 00 00")
        Dim helloFrame As Byte() = TestSupport.HexBytes("28 B5 2F FD 20 11 89 00 00 48 65 6C 6C 6F 2C 20 5A 73 74 61 6E 64 61 72 64 21")

        TestSupport.AssertTrue(Zstd.IsZstdFrame(emptyFrame), "空数据 frame 魔数")
        TestSupport.AssertTrue(Zstd.IsZstdFrame(helloFrame), "文本 frame 魔数")
        TestSupport.AssertFalse(Zstd.IsZstdFrame(New Byte() {}), "空缓冲区不是 frame")
        TestSupport.AssertFalse(Zstd.IsZstdFrame(Nothing), "Nothing 不是 frame")
        TestSupport.AssertFalse(Zstd.IsZstdFrame(TestSupport.HexBytes("28 B5 2F FD")), "仅魔数不足以构成完整 frame")

        TestSupport.AssertBytesEqual(New Byte() {}, Zstd.Uncompress(emptyFrame), "空数据已知向量")
        TestSupport.AssertBytesEqual(Encoding.ASCII.GetBytes("Hello, Zstandard!"), Zstd.Uncompress(helloFrame), "文本已知向量")
        TestSupport.AssertEqual(0L, Zstd.GetDecompressedSize(emptyFrame), "空数据 frame 声明大小")
        TestSupport.AssertEqual(17L, Zstd.GetDecompressedSize(helloFrame), "文本 frame 声明大小")

        Dim skippable As Byte() = TestSupport.Concat(
            TestSupport.HexBytes("50 2A 4D 18 03 00 00 00 01 02 03"),
            helloFrame)
        TestSupport.AssertTrue(Zstd.IsSkippableFrame(skippable), "可跳过分块魔数")
        TestSupport.AssertFalse(Zstd.IsSkippableFrame(helloFrame), "标准 frame 不是可跳过分块")
        TestSupport.AssertBytesEqual(Encoding.ASCII.GetBytes("Hello, Zstandard!"), Zstd.Uncompress(skippable), "带可跳过分块的解压")

        Dim joined As Byte() = TestSupport.Concat(helloFrame, helloFrame)
        TestSupport.AssertBytesEqual(
            Encoding.ASCII.GetBytes("Hello, Zstandard!Hello, Zstandard!"),
            Zstd.Uncompress(joined),
            "拼接 frame 解压")
    End Sub

    ''' <summary>不同大小、内容类型与压缩级别的往返一致性。</summary>
    Friend Sub RoundTrip()
        Dim sizes As Integer() = {0, 1, 2, 3, 4, 5, 10, 59, 60, 61, 255, 256, 1000, 65535, 65536, 65537, 200000}

        For Each size As Integer In sizes
            Dim data As Byte() = TestSupport.RandomBytes(2000 + size, size)
            Dim packed As Byte() = Zstd.Compress(data)

            TestSupport.AssertTrue(packed.Length <= Zstd.MaxCompressedLength(size), $"随机 {size} 字节：压缩长度不超过上界")
            TestSupport.AssertTrue(Zstd.IsZstdFrame(packed), $"随机 {size} 字节：输出为 zstd frame")
            TestSupport.AssertTrue(Zstd.IsValidCompressedBuffer(packed), $"随机 {size} 字节：缓冲区有效")
            TestSupport.AssertEqual(CLng(size), Zstd.GetDecompressedSize(packed), $"随机 {size} 字节：声明大小")
            TestSupport.AssertBytesEqual(data, Zstd.Uncompress(packed), $"随机 {size} 字节：往返")
        Next

        For Each level As Integer In New Integer() {-3, 1, Zstd.DefaultCompressionLevel, 9, 19}
            Dim data As Byte() = TestSupport.TextBytes(100000)
            Dim packed As Byte() = Zstd.Compress(data, level)

            TestSupport.AssertBytesEqual(data, Zstd.Uncompress(packed), $"级别 {level}：往返")
            TestSupport.AssertTrue(packed.Length < data.Length, $"级别 {level}：文本数据被压缩")
        Next

        Dim mixed As Byte() = TestSupport.Concat(
            TestSupport.Repeat(&H41, 70000),
            TestSupport.TextBytes(130000),
            TestSupport.Repeat(&H0, 3000))
        TestSupport.AssertBytesEqual(mixed, Zstd.Uncompress(Zstd.Compress(mixed)), "混合数据往返")

        Dim prefix(9) As Byte
        Dim source As Byte() = TestSupport.TextBytes(1000)
        Buffer.BlockCopy(source, 10, prefix, 0, prefix.Length)
        Dim sliced As Byte() = Zstd.Compress(source, 10, prefix.Length)
        TestSupport.AssertBytesEqual(prefix, Zstd.Uncompress(sliced), "带 offset/count 的压缩往返")
        TestSupport.AssertBytesEqual(prefix, Zstd.Uncompress(sliced, 0, sliced.Length), "带 offset/count 的解压往返")

        TestSupport.AssertTrue(Zstd.MaxCompressedLength(100) > 100, "压缩长度上界大于输入长度")
    End Sub

    ''' <summary>流式压缩与解压，包括分次写入与 leaveOpen 语义。</summary>
    Friend Sub Streams()
        Dim data As Byte() = TestSupport.TextBytes(300000)

        Using input As New MemoryStream(data)
            Dim packed As Byte() = Zstd.Compress(input)

            TestSupport.AssertBytesEqual(data, Zstd.Uncompress(New MemoryStream(packed)), "流重载往返")
        End Using

        Using output As New MemoryStream()
            Using compressor As New ZstdOutputStream(output, level:=6, leaveOpen:=True)
                compressor.Write(data, 0, 10000)
                compressor.Write(data, 10000, 50000)
                compressor.Write(data, 60000, data.Length - 60000)
                compressor.Flush()
            End Using

            Dim packed As Byte() = output.ToArray()
            TestSupport.AssertTrue(Zstd.IsZstdFrame(packed), "ZstdOutputStream 输出 frame")

            Using compressed As New MemoryStream(packed)
                Using decompressor As New ZstdInputStream(compressed, leaveOpen:=True)
                    TestSupport.AssertBytesEqual(data, TestSupport.ReadAll(decompressor), "ZstdInputStream 往返")
                End Using

                TestSupport.AssertTrue(compressed.CanRead, "leaveOpen 保留输入流")
            End Using
        End Using

        Using output As New MemoryStream()
            Using compressor As New ZstdOutputStream(output, leaveOpen:=True)
                compressor.Write(data, 0, data.Length)
            End Using

            Using compressed As New MemoryStream(output.ToArray())
                Using decompressor As New ZstdInputStream(compressed, leaveOpen:=True)
                    Dim buffer(8191) As Byte
                    Dim used As Integer = decompressor.Read(buffer, 0, buffer.Length)
                    TestSupport.AssertTrue(used > 0, "ZstdInputStream 首次读取返回数据")
                End Using
            End Using
        End Using
    End Sub

    ''' <summary>非法输入必须被拒绝，而不是产生错误结果。</summary>
    Friend Sub Errors()
        TestSupport.AssertThrows(Of ArgumentNullException)(Sub() Zstd.Compress(CType(Nothing, Byte())), "压缩 Nothing 数组")
        TestSupport.AssertThrows(Of ArgumentNullException)(Sub() Zstd.Uncompress(CType(Nothing, Byte())), "解压 Nothing 数组")
        TestSupport.AssertThrows(Of ArgumentNullException)(Sub() Zstd.Compress(CType(Nothing, Stream)), "压缩 Nothing 流")
        TestSupport.AssertThrows(Of ArgumentNullException)(Sub() Zstd.Uncompress(CType(Nothing, Stream)), "解压 Nothing 流")
        TestSupport.AssertThrows(Of ArgumentOutOfRangeException)(Sub() Zstd.MaxCompressedLength(-1), "负数长度上界")
        TestSupport.AssertThrows(Of ArgumentOutOfRangeException)(Sub() Zstd.Compress(New Byte(2) {}, -1, 5), "越界的压缩片段")
        TestSupport.AssertThrows(Of ArgumentOutOfRangeException)(Sub() Zstd.Uncompress(New Byte(2) {}, 0, 5), "越界的解压片段")

        TestSupport.AssertThrows(Of InvalidDataException)(Sub() Zstd.Uncompress(New Byte() {}), "空压缩缓冲区")
        TestSupport.AssertThrows(Of InvalidDataException)(Sub() Zstd.Uncompress(TestSupport.HexBytes("28 B5 2F FD")), "截断的 frame")
        TestSupport.AssertThrows(Of InvalidDataException)(Sub() Zstd.Uncompress(TestSupport.RandomBytes(1, 64)), "随机字节不是 zstd frame")
        TestSupport.AssertThrows(Of InvalidDataException)(Sub() Zstd.Uncompress(TestSupport.HexBytes("28 B5 2F FD 20 64 45 00 00 10 61 61 01 00 3F")), "截断的压缩块")

        TestSupport.AssertFalse(Zstd.IsValidCompressedBuffer(Nothing), "Nothing 缓冲区判定")
        TestSupport.AssertFalse(Zstd.IsValidCompressedBuffer(New Byte() {}), "空缓冲区判定")
        TestSupport.AssertFalse(Zstd.IsValidCompressedBuffer(TestSupport.RandomBytes(2, 32)), "非法缓冲区判定")
        TestSupport.AssertEqual(-1L, Zstd.GetDecompressedSize(Nothing), "Nothing 的大小查询")
        TestSupport.AssertEqual(-1L, Zstd.GetDecompressedSize(TestSupport.RandomBytes(3, 16)), "非法数据的大小查询")
    End Sub

End Module
