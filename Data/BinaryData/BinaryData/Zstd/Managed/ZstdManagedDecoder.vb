Option Strict On
Option Explicit On
Imports std = System.Math

Imports System
Imports System.IO

Namespace Zstd

    Friend NotInheritable Class ZstdFrameState
        Public Rep0 As UInteger = 1UI
        Public Rep1 As UInteger = 4UI
        Public Rep2 As UInteger = 8UI
        Public HasHuffman As Boolean
        Public Huffman As ZstdHuffmanTable
        Public HasSeqTables As Boolean
        Public LLTable As ZstdSeqDecodeTable
        Public OFTable As ZstdSeqDecodeTable
        Public MLTable As ZstdSeqDecodeTable
    End Class

    Friend NotInheritable Class ZstdFrameHeaderInfo
        Public HeaderEnd As Integer
        Public HasContentSize As Boolean
        Public ContentSize As ULong
        Public HasChecksum As Boolean
        Public WindowSize As ULong
        Public DictId As UInteger
        Public SingleSegment As Boolean
    End Class

    Friend Module ZstdManagedDecoder

        Private ReadOnly _presetLock As New Object()
        Private _presetLL As ZstdSeqDecodeTable
        Private _presetOF As ZstdSeqDecodeTable
        Private _presetML As ZstdSeqDecodeTable

        Private Sub EnsurePresets()
            If _presetLL IsNot Nothing Then Return
            SyncLock _presetLock
                If _presetLL Is Nothing Then
                    _presetLL = ZstdManagedFse.FseBuildSeqTable(ZstdManagedTables.LL_defaultNorm, 35, 6,
                                                                 ZstdManagedTables.LL_base, ZstdManagedTables.LL_bits)
                    _presetOF = ZstdManagedFse.FseBuildSeqTable(ZstdManagedTables.OF_defaultNorm, 28, 5,
                                                                 ZstdManagedTables.OF_base, ZstdManagedTables.OF_bits)
                    _presetML = ZstdManagedFse.FseBuildSeqTable(ZstdManagedTables.ML_defaultNorm, 52, 6,
                                                                 ZstdManagedTables.ML_base, ZstdManagedTables.ML_bits)
                End If
            End SyncLock
        End Sub

        Private Function NewZeroBytes(size As Integer) As Byte()
            If size <= 0 Then Return Array.Empty(Of Byte)()
            Return New Byte(size - 1) {}
        End Function

        Public Function ParseFrameHeader(src As Byte(), pos As Integer, endPos As Integer) As ZstdFrameHeaderInfo
            If pos >= endPos Then Throw New InvalidDataException("Zstd: 帧头被截断。")
            Dim fhd As Byte = src(pos)
            pos += 1

            If (fhd And 8) <> 0 Then Throw New InvalidDataException("Zstd: 帧头保留位非零。")

            Dim fcsFlag As Integer = (CInt(fhd) >> 6) And 3
            Dim singleSegment As Boolean = ((CInt(fhd) >> 5) And 1) <> 0
            Dim checksumFlag As Boolean = ((CInt(fhd) >> 2) And 1) <> 0
            Dim dictFlag As Integer = CInt(fhd) And 3

            Dim windowSize As ULong = 0UL
            If Not singleSegment Then
                If pos >= endPos Then Throw New InvalidDataException("Zstd: 缺少 Window_Descriptor。")
                Dim wl As Byte = src(pos)
                pos += 1
                Dim exponent As Integer = CInt(wl) >> 3
                Dim mantissa As Integer = CInt(wl) And 7
                Dim windowLog As Integer = 10 + exponent
                If windowLog > 31 Then Throw New InvalidDataException("Zstd: 窗口过大。")
                Dim baseSize As ULong = 1UL << windowLog
                windowSize = baseSize + ((baseSize >> 3) * CULng(mantissa))
            End If

            Dim dictSize As Integer
            Select Case dictFlag
                Case 0 : dictSize = 0
                Case 1 : dictSize = 1
                Case 2 : dictSize = 2
                Case Else : dictSize = 4
            End Select
            Dim dictId As UInteger = 0UI
            If dictSize > 0 Then
                If pos + dictSize > endPos Then Throw New InvalidDataException("Zstd: Dictionary_ID 被截断。")
                Select Case dictSize
                    Case 1 : dictId = CUInt(src(pos))
                    Case 2 : dictId = ZstdManagedTables.ReadLE16(src, pos)
                    Case 4 : dictId = ZstdManagedTables.ReadLE32(src, pos)
                End Select
                pos += dictSize
            End If

            Dim fcsSize As Integer
            Select Case fcsFlag
                Case 0
                    fcsSize = If(singleSegment, 1, 0)
                Case 1
                    fcsSize = 2
                Case 2
                    fcsSize = 4
                Case Else
                    fcsSize = 8
            End Select

            Dim hasContentSize As Boolean = fcsSize > 0
            Dim contentSize As ULong = 0UL
            If fcsSize > 0 Then
                If pos + fcsSize > endPos Then Throw New InvalidDataException("Zstd: Frame_Content_Size 被截断。")
                Select Case fcsSize
                    Case 1
                        contentSize = CULng(src(pos))
                    Case 2
                        contentSize = CULng(ZstdManagedTables.ReadLE16(src, pos)) + 256UL
                    Case 4
                        contentSize = CULng(ZstdManagedTables.ReadLE32(src, pos))
                    Case 8
                        contentSize = ZstdManagedTables.ReadLE64(src, pos)
                End Select
                pos += fcsSize
                If contentSize >= ULong.MaxValue - 1UL Then
                    Throw New InvalidDataException("Zstd: Frame_Content_Size 使用了保留值。")
                End If
            End If

            If singleSegment Then
                If Not hasContentSize Then Throw New InvalidDataException("Zstd: 单段帧缺少内容大小。")
                windowSize = contentSize
            End If

            Return New ZstdFrameHeaderInfo() With {
                .HeaderEnd = pos,
                .HasContentSize = hasContentSize,
                .ContentSize = contentSize,
                .HasChecksum = checksumFlag,
                .WindowSize = windowSize,
                .DictId = dictId,
                .SingleSegment = singleSegment
            }
        End Function

        Public Function Decompress(src As Byte(), offset As Integer, count As Integer) As Byte()
            If count = 0 Then Return Array.Empty(Of Byte)()

            Dim output As New ZstdByteBuffer(std.Min(std.Max(count, 64), 1048576))
            Dim pos As Integer = offset
            Dim endPos As Integer = offset + count

            Try
                While pos < endPos
                    If endPos - pos < 4 Then Throw New InvalidDataException("Zstd: 帧魔数被截断。")
                    Dim magic As UInteger = ZstdManagedTables.ReadLE32(src, pos)
                    If (magic And ZstdManagedTables.SkippableMagicMask) = ZstdManagedTables.SkippableMagic Then
                        If endPos - pos < 8 Then Throw New InvalidDataException("Zstd: 可跳过帧被截断。")
                        Dim skipSize As UInteger = ZstdManagedTables.ReadLE32(src, pos + 4)
                        pos += 8
                        If CLng(skipSize) > CLng(endPos - pos) Then Throw New InvalidDataException("Zstd: 可跳过帧长度非法。")
                        pos += CInt(skipSize)
                        Continue While
                    End If

                    If magic <> ZstdManagedTables.MagicNumber Then
                        Throw New InvalidDataException("Zstd: 非法的帧魔数。")
                    End If
                    pos += 4
                    pos = DecodeFrame(src, pos, endPos, output)
                End While

                Return output.ToArray()
            Catch ex As InvalidDataException
                Throw
            Catch ex As IndexOutOfRangeException
                Throw New InvalidDataException("Zstd: 数据损坏或被截断。", ex)
            Catch ex As ArgumentOutOfRangeException
                Throw New InvalidDataException("Zstd: 数据损坏或被截断。", ex)
            Catch ex As OverflowException
                Throw New InvalidDataException("Zstd: 数据损坏或被截断。", ex)
            Catch ex As ArithmeticException
                Throw New InvalidDataException("Zstd: 数据损坏或被截断。", ex)
            End Try
        End Function

        Private Function DecodeFrame(src As Byte(), pos As Integer, endPos As Integer, output As ZstdByteBuffer) As Integer
            Dim header As ZstdFrameHeaderInfo = ParseFrameHeader(src, pos, endPos)
            If header.DictId <> 0UI Then Throw New InvalidDataException("Zstd: 不支持带字典的帧。")
            pos = header.HeaderEnd

            Dim blockMaxUL As ULong = If(header.WindowSize < 131072UL, header.WindowSize, 131072UL)
            Dim state As New ZstdFrameState()
            Dim frameStartOut As Integer = output.Length

            While True
                If endPos - pos < 3 Then Throw New InvalidDataException("Zstd: 块头被截断。")
                Dim blockHeader As UInteger = ZstdManagedTables.ReadLE24(src, pos)
                pos += 3
                Dim lastBlock As Boolean = (blockHeader And 1UI) <> 0UI
                Dim blockType As Integer = CInt((blockHeader >> 1) And 3UI)
                Dim blockSize As Integer = CInt(blockHeader >> 3)

                Select Case blockType
                    Case 0
                        ' Raw
                        If CULng(blockSize) > blockMaxUL Then Throw New InvalidDataException("Zstd: 原始块超出块上限。")
                        If endPos - pos < blockSize Then Throw New InvalidDataException("Zstd: 原始块被截断。")
                        output.AppendRange(src, pos, blockSize)
                        pos += blockSize
                    Case 1
                        ' RLE
                        If CULng(blockSize) > blockMaxUL Then Throw New InvalidDataException("Zstd: RLE 块超出块上限。")
                        If endPos - pos < 1 Then Throw New InvalidDataException("Zstd: RLE 块被截断。")
                        Dim b As Byte = src(pos)
                        pos += 1
                        output.AppendRepeated(b, blockSize)
                    Case 2
                        ' Compressed
                        If blockSize <= 0 Then Throw New InvalidDataException("Zstd: 压缩块为空。")
                        If endPos - pos < blockSize Then Throw New InvalidDataException("Zstd: 压缩块被截断。")
                        Dim outStart As Integer = output.Length
                        DecodeCompressedBlock(state, src, pos, blockSize, output, blockMaxUL)
                        If CULng(output.Length - outStart) > blockMaxUL Then
                            Throw New InvalidDataException("Zstd: 压缩块输出超出块上限。")
                        End If
                        pos += blockSize
                    Case Else
                        Throw New InvalidDataException("Zstd: 非法的块类型。")
                End Select

                If lastBlock Then Exit While
            End While

            If header.HasChecksum Then
                If endPos - pos < 4 Then Throw New InvalidDataException("Zstd: 校验和被截断。")
                Dim stored As UInteger = ZstdManagedTables.ReadLE32(src, pos)
                pos += 4
                Dim frameLen As Integer = output.Length - frameStartOut
                Dim hash As ULong = ZstdManagedXxHash64.ComputeHash(output.Buffer, frameStartOut, frameLen)
                Dim actual As UInteger = CUInt(hash And &HFFFFFFFFUL)
                If actual <> stored Then Throw New InvalidDataException("Zstd: 内容校验和不匹配。")
            End If

            Return pos
        End Function

        Private Sub DecodeCompressedBlock(state As ZstdFrameState, src As Byte(), blockStart As Integer,
                                          blockSize As Integer, output As ZstdByteBuffer, blockMaxUL As ULong)
            Dim ip As Integer = blockStart
            Dim blockEnd As Integer = blockStart + blockSize
            If blockSize < 2 Then Throw New InvalidDataException("Zstd: 压缩块过短。")

            ' ---------------- Literals Section ----------------
            Dim b0 As Byte = src(ip)
            Dim litType As Integer = CInt(b0) And 3
            Dim sizeFormat As Integer = (CInt(b0) >> 2) And 3
            Dim litSize As Integer = 0
            Dim lhSize As Integer = 0
            Dim literals As Byte()

            If litType = 0 OrElse litType = 1 Then
                Select Case sizeFormat
                    Case 0, 2
                        lhSize = 1
                        litSize = CInt(b0) >> 3
                    Case 1
                        If blockSize - 2 < 0 Then Throw New InvalidDataException("Zstd: literals 头被截断。")
                        lhSize = 2
                        litSize = CInt(ZstdManagedTables.ReadLE16(src, ip) >> 4)
                    Case Else
                        If blockSize - 3 < 0 Then Throw New InvalidDataException("Zstd: literals 头被截断。")
                        lhSize = 3
                        litSize = CInt(ZstdManagedTables.ReadLE24(src, ip) >> 4)
                End Select

                If CULng(litSize) > blockMaxUL Then Throw New InvalidDataException("Zstd: literals 超出块上限。")

                If litType = 0 Then
                    If blockSize - lhSize < litSize Then Throw New InvalidDataException("Zstd: Raw literals 被截断。")
                    literals = NewZeroBytes(litSize)
                    If litSize > 0 Then System.Buffer.BlockCopy(src, ip + lhSize, literals, 0, litSize)
                    ip += lhSize + litSize
                Else
                    If blockSize - lhSize < 1 Then Throw New InvalidDataException("Zstd: RLE literals 被截断。")
                    Dim val As Byte = src(ip + lhSize)
                    literals = NewZeroBytes(litSize)
                    If litSize > 0 Then
                        For i As Integer = 0 To litSize - 1
                            literals(i) = val
                        Next
                    End If
                    ip += lhSize + 1
                End If
            Else
                ' Compressed / Treeless literals
                If blockSize < 5 Then Throw New InvalidDataException("Zstd: Huffman literals 头过短。")
                Dim lhc As UInteger = ZstdManagedTables.ReadLE32(src, ip)
                Dim litCSize As Integer
                Dim singleStream As Boolean
                Select Case sizeFormat
                    Case 0, 1
                        lhSize = 3
                        litSize = CInt((lhc >> 4) And &H3FFUI)
                        litCSize = CInt((lhc >> 14) And &H3FFUI)
                        singleStream = (sizeFormat = 0)
                    Case 2
                        lhSize = 4
                        litSize = CInt((lhc >> 4) And &H3FFFUI)
                        litCSize = CInt(lhc >> 18)
                        singleStream = False
                    Case Else
                        lhSize = 5
                        If ip + 4 >= blockEnd Then Throw New InvalidDataException("Zstd: literals 头被截断。")
                        litSize = CInt((lhc >> 4) And &H3FFFFUI)
                        litCSize = CInt((lhc >> 22) + (CUInt(src(ip + 4)) << 10))
                        singleStream = False
                End Select

                If CULng(litSize) > blockMaxUL Then Throw New InvalidDataException("Zstd: literals 超出块上限。")
                If litCSize + lhSize > blockSize Then Throw New InvalidDataException("Zstd: 压缩 literals 超出块范围。")
                If (Not singleStream) AndAlso litSize < 6 Then Throw New InvalidDataException("Zstd: 4 流 literals 过短。")

                Dim dataOff As Integer = ip + lhSize
                Dim dataSize As Integer = litCSize
                Dim hufTable As ZstdHuffmanTable
                Dim hufHeaderSize As Integer = 0

                If litType = 2 Then
                    hufTable = ZstdManagedHuffman.BuildTable(src, dataOff, dataSize, hufHeaderSize)
                    If hufHeaderSize >= dataSize Then Throw New InvalidDataException("Zstd: Huffman 树缺少数据流。")
                    state.Huffman = hufTable
                    state.HasHuffman = True
                Else
                    If Not state.HasHuffman Then Throw New InvalidDataException("Zstd: Treeless literals 缺少 Huffman 表。")
                    hufTable = state.Huffman
                End If

                Dim streamOff As Integer = dataOff + hufHeaderSize
                Dim streamSize As Integer = dataSize - hufHeaderSize
                literals = NewZeroBytes(litSize)

                If singleStream Then
                    ZstdManagedHuffman.Decode1X(hufTable, src, streamOff, streamSize, literals, 0, litSize)
                Else
                    ZstdManagedHuffman.Decode4X(hufTable, src, streamOff, streamSize, literals, 0, litSize)
                End If

                ip += lhSize + litCSize
            End If

            ' ---------------- Sequences Section ----------------
            If ip >= blockEnd Then Throw New InvalidDataException("Zstd: 缺少 sequences 段。")
            Dim sb As Integer = CInt(src(ip))
            ip += 1
            Dim nbSeq As Integer
            If sb > &H7F Then
                If sb = &HFF Then
                    If blockEnd - ip < 2 Then Throw New InvalidDataException("Zstd: 序列数量被截断。")
                    nbSeq = CInt(ZstdManagedTables.ReadLE16(src, ip)) + &H7F00
                    ip += 2
                Else
                    If ip >= blockEnd Then Throw New InvalidDataException("Zstd: 序列数量被截断。")
                    nbSeq = ((sb - &H80) << 8) + CInt(src(ip))
                    ip += 1
                End If
            Else
                nbSeq = sb
            End If

            If nbSeq = 0 Then
                If ip <> blockEnd Then Throw New InvalidDataException("Zstd: 序列段存在多余数据。")
                output.AppendRange(literals, 0, literals.Length)
                Return
            End If

            If ip >= blockEnd Then Throw New InvalidDataException("Zstd: 缺少 sequences 模式字节。")
            Dim modes As Byte = src(ip)
            ip += 1
            If (modes And 3) <> 0 Then Throw New InvalidDataException("Zstd: sequences 模式保留位非零。")
            Dim llMode As Integer = (CInt(modes) >> 6) And 3
            Dim ofMode As Integer = (CInt(modes) >> 4) And 3
            Dim mlMode As Integer = (CInt(modes) >> 2) And 3

            EnsurePresets()

            Dim llTable As ZstdSeqDecodeTable = BuildSeqTable(llMode, 35, 9, ZstdManagedTables.LL_base,
                                                               ZstdManagedTables.LL_bits, _presetLL, state.LLTable,
                                                               src, ip, blockEnd, ip)
            Dim ofTable As ZstdSeqDecodeTable = BuildSeqTable(ofMode, 31, 8, ZstdManagedTables.OF_base,
                                                               ZstdManagedTables.OF_bits, _presetOF, state.OFTable,
                                                               src, ip, blockEnd, ip)
            Dim mlTable As ZstdSeqDecodeTable = BuildSeqTable(mlMode, 52, 9, ZstdManagedTables.ML_base,
                                                               ZstdManagedTables.ML_bits, _presetML, state.MLTable,
                                                               src, ip, blockEnd, ip)

            state.LLTable = llTable
            state.OFTable = ofTable
            state.MLTable = mlTable
            state.HasSeqTables = True

            If ip >= blockEnd Then Throw New InvalidDataException("Zstd: 缺少 sequences 比特流。")
            Dim seqBitSize As Integer = blockEnd - ip

            Dim br As New ZstdReverseBitReader()
            br.Init(src, ip, seqBitSize)

            Dim stateLL As Integer = CInt(br.ReadBits(llTable.TableLog))
            br.ReloadDStream()
            Dim stateOF As Integer = CInt(br.ReadBits(ofTable.TableLog))
            br.ReloadDStream()
            Dim stateML As Integer = CInt(br.ReadBits(mlTable.TableLog))
            br.ReloadDStream()

            Dim litPos As Integer = 0
            Dim blockOutStart As Integer = output.Length
            Dim maxBlockOut As ULong = blockMaxUL

            For seqIdx As Integer = 0 To nbSeq - 1
                Dim llBase As UInteger = llTable.BaseValue(stateLL)
                Dim mlBase As UInteger = mlTable.BaseValue(stateML)
                Dim ofBase As UInteger = ofTable.BaseValue(stateOF)
                Dim llBits As Integer = CInt(llTable.NbAdditionalBits(stateLL))
                Dim mlBits As Integer = CInt(mlTable.NbAdditionalBits(stateML))
                Dim ofBits As Integer = CInt(ofTable.NbAdditionalBits(stateOF))

                Dim litLen As UInteger = llBase
                Dim matchLen As UInteger = mlBase
                Dim offset As UInteger

                If ofBits > 1 Then
                    offset = ofBase + CUInt(br.ReadBitsFast(ofBits))
                    state.Rep2 = state.Rep1
                    state.Rep1 = state.Rep0
                    state.Rep0 = offset
                Else
                    Dim ll0 As UInteger = If(llBase = 0UI, 1UI, 0UI)
                    If ofBits = 0 Then
                        If ll0 = 0UI Then
                            offset = state.Rep0
                            state.Rep0 = offset
                        Else
                            offset = state.Rep1
                            state.Rep1 = state.Rep0
                            state.Rep0 = offset
                        End If
                    Else
                        offset = ofBase + ll0 + CUInt(br.ReadBitsFast(1))
                        Dim temp As UInteger
                        If offset = 3UI Then
                            temp = state.Rep0 - 1UI
                        Else
                            temp = GetRep(state, CInt(offset))
                        End If
                        If temp = 0UI Then temp = UInteger.MaxValue
                        If offset <> 1UI Then state.Rep2 = state.Rep1
                        state.Rep1 = state.Rep0
                        state.Rep0 = temp
                        offset = temp
                    End If
                End If

                If mlBits > 0 Then matchLen += CUInt(br.ReadBitsFast(mlBits))
                If (llBits + mlBits + ofBits) >= 31 Then br.ReloadDStream()
                If llBits > 0 Then litLen += CUInt(br.ReadBitsFast(llBits))

                ' execute sequence
                If CULng(litLen) > CULng(literals.Length - litPos) Then Throw New InvalidDataException("Zstd: literals 引用越界。")
                If offset = 0UI Then Throw New InvalidDataException("Zstd: 匹配偏移为零。")
                If CLng(offset) > CLng(output.Length) + CLng(litLen) Then Throw New InvalidDataException("Zstd: 匹配偏移超出已解压数据。")

                Dim producedBefore As Long = CLng(output.Length - blockOutStart)
                Dim addLen As Long = CLng(litLen) + CLng(matchLen)
                If producedBefore + addLen > CLng(maxBlockOut) Then Throw New InvalidDataException("Zstd: 序列输出超出块上限。")

                output.AppendRange(literals, litPos, CInt(litLen))
                litPos += CInt(litLen)
                output.AppendMatch(CInt(offset), CInt(matchLen))

                If seqIdx < nbSeq - 1 Then
                    Dim newLL As Integer = CInt(llTable.NextState(stateLL)) + CInt(br.ReadBits(CInt(llTable.NbBits(stateLL))))
                    Dim newML As Integer = CInt(mlTable.NextState(stateML)) + CInt(br.ReadBits(CInt(mlTable.NbBits(stateML))))
                    Dim newOF As Integer = CInt(ofTable.NextState(stateOF)) + CInt(br.ReadBits(CInt(ofTable.NbBits(stateOF))))
                    stateLL = newLL
                    stateML = newML
                    stateOF = newOF
                    br.ReloadDStream()
                End If
            Next

            If Not br.EndOfDStream() Then Throw New InvalidDataException("Zstd: sequences 比特流未完全消费。")

            Dim remain As Integer = literals.Length - litPos
            If remain < 0 Then Throw New InvalidDataException("Zstd: literals 长度异常。")
            If CLng(output.Length - blockOutStart) + CLng(remain) > CLng(maxBlockOut) Then
                Throw New InvalidDataException("Zstd: 尾部 literals 超出块上限。")
            End If
            output.AppendRange(literals, litPos, remain)
        End Sub

        Private Function GetRep(state As ZstdFrameState, idx As Integer) As UInteger
            Select Case idx
                Case 0 : Return state.Rep0
                Case 1 : Return state.Rep1
                Case 2 : Return state.Rep2
                Case Else : Throw New InvalidDataException("Zstd: 重复偏移索引非法。")
            End Select
        End Function

        ''' <summary>解析一个序列符号表的描述，并通过 nextPos 返回下一个字节位置。</summary>
        Private Function BuildSeqTable(mode As Integer, maxSymbol As Integer, maxLog As Integer,
                                       baseTable As UInteger(), bitsTable As Byte(),
                                       preset As ZstdSeqDecodeTable, prevTable As ZstdSeqDecodeTable,
                                       src As Byte(), pos As Integer, endPos As Integer,
                                       ByRef nextPos As Integer) As ZstdSeqDecodeTable
            Select Case mode
                Case 0
                    nextPos = pos
                    Return preset
                Case 1
                    If pos >= endPos Then Throw New InvalidDataException("Zstd: RLE 序列表符号被截断。")
                    Dim sym As Integer = CInt(src(pos))
                    If sym > maxSymbol Then Throw New InvalidDataException("Zstd: RLE 序列表符号超限。")
                    nextPos = pos + 1
                    Return ZstdManagedFse.FseBuildRleSeqTable(baseTable(sym), bitsTable(sym))
                Case 2
                    Dim norm(52) As Short
                    Dim maxSV As Integer = maxSymbol
                    Dim tableLog As Integer = 0
                    Dim consumed As Integer = ZstdManagedFse.FseReadNCount(norm, maxSV, tableLog, src, pos, endPos - pos)
                    If tableLog > maxLog Then Throw New InvalidDataException("Zstd: 序列 FSE tableLog 超限。")
                    nextPos = pos + consumed
                    Return ZstdManagedFse.FseBuildSeqTable(norm, maxSV, tableLog, baseTable, bitsTable)
                Case 3
                    If prevTable Is Nothing Then Throw New InvalidDataException("Zstd: Repeat 序列表不存在。")
                    nextPos = pos
                    Return prevTable
                Case Else
                    Throw New InvalidDataException("Zstd: 非法的序列表模式。")
            End Select
        End Function

        Public Function GetDecompressedSize(data As Byte(), offset As Integer, count As Integer) As Long
            If data Is Nothing OrElse count <= 0 Then Return -1L
            Try
                Dim pos As Integer = offset
                Dim endPos As Integer = offset + count
                Dim total As Long = 0L

                While pos < endPos
                    If endPos - pos < 4 Then Return -1L
                    Dim magic As UInteger = ZstdManagedTables.ReadLE32(data, pos)
                    If (magic And ZstdManagedTables.SkippableMagicMask) = ZstdManagedTables.SkippableMagic Then
                        If endPos - pos < 8 Then Return -1L
                        Dim skipSize As UInteger = ZstdManagedTables.ReadLE32(data, pos + 4)
                        pos += 8
                        If CLng(skipSize) > CLng(endPos - pos) Then Return -1L
                        pos += CInt(skipSize)
                        Continue While
                    End If
                    If magic <> ZstdManagedTables.MagicNumber Then Return -1L
                    pos += 4
                    Dim info As ZstdFrameHeaderInfo = ParseFrameHeader(data, pos, endPos)
                    pos = info.HeaderEnd
                    If Not info.HasContentSize Then Return -1L
                    If info.ContentSize > CLng(Long.MaxValue) - total Then Return -1L
                    total += CLng(info.ContentSize)

                    Dim lastBlock As Boolean = False
                    While Not lastBlock
                        If endPos - pos < 3 Then Return -1L
                        Dim bh As UInteger = ZstdManagedTables.ReadLE24(data, pos)
                        pos += 3
                        lastBlock = (bh And 1UI) <> 0UI
                        Dim bt As Integer = CInt((bh >> 1) And 3UI)
                        Dim bsz As Integer = CInt(bh >> 3)
                        Select Case bt
                            Case 0, 2
                                If endPos - pos < bsz Then Return -1L
                                pos += bsz
                            Case 1
                                If endPos - pos < 1 Then Return -1L
                                pos += 1
                            Case Else
                                Return -1L
                        End Select
                    End While
                    If info.HasChecksum Then
                        If endPos - pos < 4 Then Return -1L
                        pos += 4
                    End If
                End While

                Return total
            Catch ex As Exception
                Return -1L
            End Try
        End Function

    End Module

End Namespace
