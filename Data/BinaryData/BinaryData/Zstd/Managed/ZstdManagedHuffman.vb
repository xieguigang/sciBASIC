Option Strict On
Option Explicit On

Imports System
Imports System.IO

Namespace Zstd

    Friend NotInheritable Class ZstdHuffmanTable
        Public TableLog As Integer
        Public Symbols As Byte()
        Public NbBits As Byte()
    End Class

    Friend NotInheritable Class ZstdHuffmanStats
        Public Weights As Byte()
        Public RankVal As UInteger()
        Public NbSymbols As Integer
        Public TableLog As Integer
        Public Consumed As Integer
    End Class

    Friend Module ZstdManagedHuffman

        Public Function ReadStats(src As Byte(), offset As Integer, srcSize As Integer) As ZstdHuffmanStats
            If srcSize < 1 Then Throw New InvalidDataException("Zstd: Huffman 树描述为空。")

            Dim huffWeight(255) As Byte
            Dim iSize As Integer = CInt(src(offset))
            Dim oSize As Integer
            Dim consumed As Integer

            If iSize >= 128 Then
                oSize = iSize - 127
                Dim hufHeaderSize As Integer = (oSize + 1) \ 2
                If hufHeaderSize + 1 > srcSize Then Throw New InvalidDataException("Zstd: Huffman 权重被截断。")
                If oSize >= 256 Then Throw New InvalidDataException("Zstd: Huffman 符号数量过多。")
                Dim ip As Integer = offset + 1
                Dim n As Integer = 0
                While n < oSize
                    Dim b As Byte = src(ip + (n \ 2))
                    huffWeight(n) = CByte(b >> 4)
                    huffWeight(n + 1) = CByte(b And 15)
                    n += 2
                End While
                consumed = hufHeaderSize + 1
            Else
                If iSize + 1 > srcSize Then Throw New InvalidDataException("Zstd: Huffman 权重被截断。")
                Dim weights As Byte() = ZstdManagedFse.FseDecompressWeights(src, offset + 1, iSize, 255, 6)
                oSize = weights.Length
                System.Buffer.BlockCopy(weights, 0, huffWeight, 0, oSize)
                consumed = iSize + 1
            End If

            Dim rankStats(12) As UInteger
            Dim weightTotal As UInteger = 0UI
            For n As Integer = 0 To oSize - 1
                Dim w As Byte = huffWeight(n)
                If w > 12 Then Throw New InvalidDataException("Zstd: Huffman 权重超出范围。")
                rankStats(CInt(w)) += 1UI
                weightTotal += (1UI << CInt(w)) >> 1
            Next

            If weightTotal = 0UI Then Throw New InvalidDataException("Zstd: Huffman 权重总数为零。")

            Dim tableLog As Integer = ZstdManagedTables.HighBit32(weightTotal) + 1
            If tableLog > 12 Then Throw New InvalidDataException("Zstd: Huffman tableLog 过大。")

            Dim total As UInteger = 1UI << tableLog
            Dim rest As UInteger = total - weightTotal
            Dim verif As UInteger = 1UI << ZstdManagedTables.HighBit32(rest)
            Dim lastWeight As Integer = ZstdManagedTables.HighBit32(rest) + 1
            If verif <> rest Then Throw New InvalidDataException("Zstd: Huffman 权重和不是 2 的幂。")

            huffWeight(oSize) = CByte(lastWeight)
            rankStats(lastWeight) += 1UI

            If rankStats(1) < 2UI OrElse (rankStats(1) And 1UI) <> 0UI Then
                Throw New InvalidDataException("Zstd: Huffman 权重分布非法。")
            End If

            Return New ZstdHuffmanStats() With {
                .Weights = huffWeight,
                .RankVal = rankStats,
                .NbSymbols = oSize + 1,
                .TableLog = tableLog,
                .Consumed = consumed
            }
        End Function

        Public Function BuildTable(src As Byte(), offset As Integer, srcSize As Integer, ByRef consumed As Integer) As ZstdHuffmanTable
            Dim stats As ZstdHuffmanStats = ReadStats(src, offset, srcSize)
            consumed = stats.Consumed

            Dim tableLog As Integer = stats.TableLog
            If tableLog > 12 Then Throw New InvalidDataException("Zstd: Huffman tableLog 过大。")

            Dim nbSymbols As Integer = stats.NbSymbols
            Dim rankVal As UInteger() = stats.RankVal
            Dim huffWeight As Byte() = stats.Weights

            Dim rankStart(tableLog) As Integer
            Dim nextRankStart As Integer = 0
            For n As Integer = 0 To tableLog
                Dim curr As Integer = nextRankStart
                nextRankStart += CInt(rankVal(n))
                rankStart(n) = curr
            Next

            Dim symbols(nbSymbols - 1) As Byte
            For s As Integer = 0 To nbSymbols - 1
                Dim w As Integer = CInt(huffWeight(s))
                Dim idx As Integer = rankStart(w)
                symbols(idx) = CByte(s)
                rankStart(w) = idx + 1
            Next

            Dim tableSize As Integer = 1 << tableLog
            Dim syms(tableSize - 1) As Byte
            Dim nbits(tableSize - 1) As Byte

            Dim symIdx As Integer = CInt(rankVal(0))
            Dim rankStartPos As Integer = 0
            For w As Integer = 1 To tableLog
                Dim symbolCount As Integer = CInt(rankVal(w))
                Dim length As Integer = 1 << (w - 1)
                Dim uStart As Integer = rankStartPos
                Dim nb As Byte = CByte(tableLog + 1 - w)
                For s As Integer = 0 To symbolCount - 1
                    Dim sym As Byte = symbols(symIdx + s)
                    For u As Integer = 0 To length - 1
                        syms(uStart + u) = sym
                        nbits(uStart + u) = nb
                    Next
                    uStart += length
                Next
                symIdx += symbolCount
                rankStartPos += symbolCount * length
            Next

            If rankStartPos <> tableSize Then Throw New InvalidDataException("Zstd: Huffman 解码表未填满。")

            Return New ZstdHuffmanTable() With {
                .TableLog = tableLog,
                .Symbols = syms,
                .NbBits = nbits
            }
        End Function

        Private Function DecodeSymbol(dt As ZstdHuffmanTable, br As ZstdReverseBitReader) As Byte
            Dim val As Integer = CInt(br.LookBitsFast(dt.TableLog))
            Dim sym As Byte = dt.Symbols(val)
            br.SkipBits(CInt(dt.NbBits(val)))
            Return sym
        End Function

        Public Sub DecodeStream(dt As ZstdHuffmanTable, src As Byte(), offset As Integer, size As Integer,
                                dst As Byte(), dstOffset As Integer, dstSize As Integer)
            If size < 1 Then Throw New InvalidDataException("Zstd: Huffman 比特流为空。")
            Dim br As New ZstdReverseBitReader()
            br.Init(src, offset, size)
            For i As Integer = 0 To dstSize - 1
                dst(dstOffset + i) = DecodeSymbol(dt, br)
            Next
            If Not br.EndOfDStream() Then Throw New InvalidDataException("Zstd: Huffman 比特流未完全消费。")
        End Sub

        Public Sub Decode1X(dt As ZstdHuffmanTable, src As Byte(), offset As Integer, size As Integer,
                            dst As Byte(), dstOffset As Integer, dstSize As Integer)
            DecodeStream(dt, src, offset, size, dst, dstOffset, dstSize)
        End Sub

        Public Sub Decode4X(dt As ZstdHuffmanTable, src As Byte(), offset As Integer, size As Integer,
                            dst As Byte(), dstOffset As Integer, dstSize As Integer)
            If size < 10 Then Throw New InvalidDataException("Zstd: Huffman 4 流数据过短。")
            If dstSize < 6 Then Throw New InvalidDataException("Zstd: Huffman 4 流输出过短。")

            Dim len1 As Integer = CInt(ZstdManagedTables.ReadLE16(src, offset))
            Dim len2 As Integer = CInt(ZstdManagedTables.ReadLE16(src, offset + 2))
            Dim len3 As Integer = CInt(ZstdManagedTables.ReadLE16(src, offset + 4))
            Dim len4 As Integer = size - (len1 + len2 + len3 + 6)
            If len4 < 0 Then Throw New InvalidDataException("Zstd: Huffman 跳转表非法。")

            Dim seg As Integer = (dstSize + 3) \ 4
            If seg * 3 > dstSize Then Throw New InvalidDataException("Zstd: Huffman 分段非法。")

            Dim s1 As Integer = offset + 6
            Dim s2 As Integer = s1 + len1
            Dim s3 As Integer = s2 + len2
            Dim s4 As Integer = s3 + len3

            DecodeStream(dt, src, s1, len1, dst, dstOffset, seg)
            DecodeStream(dt, src, s2, len2, dst, dstOffset + seg, seg)
            DecodeStream(dt, src, s3, len3, dst, dstOffset + seg * 2, seg)
            DecodeStream(dt, src, s4, len4, dst, dstOffset + seg * 3, dstSize - seg * 3)
        End Sub

    End Module

End Namespace
