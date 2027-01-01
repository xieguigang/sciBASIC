Option Strict On
Option Explicit On
Imports std = System.Math

Imports System
Imports System.IO

Namespace Zstd

    Friend NotInheritable Class ZstdFseDecodeTable
        Public TableLog As Integer
        Public Symbols As Byte()
        Public NbBits As Byte()
        Public NewState As UShort()
    End Class

    Friend NotInheritable Class ZstdSeqDecodeTable
        Public TableLog As Integer
        Public NextState As UShort()
        Public NbBits As Byte()
        Public NbAdditionalBits As Byte()
        Public BaseValue As UInteger()
    End Class

    Friend NotInheritable Class ZstdFseEncodeTable
        Public TableLog As Integer
        Public StateTable As UShort()
        Public DeltaNbBits As UInteger()
        Public DeltaFindState As Integer()
    End Class

    Friend Module ZstdManagedFse

        ' ---------- helpers ----------

        Private Function MemReadLE32Pad(pad As Byte(), index As Integer) As UInteger
            If index < 0 OrElse index + 3 >= pad.Length Then
                If index < 0 OrElse index >= pad.Length Then Return 0UI
                Dim v As UInteger = 0UI
                For i As Integer = 0 To 3
                    If index + i < pad.Length Then
                        v = v Or (CUInt(pad(index + i)) << (8 * i))
                    End If
                Next
                Return v
            End If
            Return ZstdManagedTables.ReadLE32(pad, index)
        End Function

        Private Function UncheckedToInt32(u As UInteger) As Integer
            If u <= &H7FFFFFFFUI Then Return CInt(u)
            Return CInt(CLng(u) - 4294967296L)
        End Function

        ' ---------- FSE_readNCount ----------

        ''' <summary>读取归一化分布，返回消耗的字节数。</summary>
        Public Function FseReadNCount(norm As Short(), ByRef maxSymbolValue As Integer,
                                      ByRef tableLog As Integer,
                                      src As Byte(), offset As Integer, srcSize As Integer) As Integer
            If srcSize < 1 Then Throw New InvalidDataException("Zstd: FSE 分布表为空。")

            Dim effectiveLen As Integer = std.Max(srcSize, 8)
            Dim pad(effectiveLen + 8 + 4) As Byte
            System.Buffer.BlockCopy(src, offset, pad, 0, srcSize)

            Dim iend As Integer = effectiveLen
            Dim ip As Integer = 0
            Dim nbBits As Integer
            Dim remaining As Integer
            Dim threshold As Integer
            Dim bitStream As UInteger
            Dim bitCount As Integer
            Dim charnum As Integer = 0
            Dim maxSV1 As Integer = maxSymbolValue + 1
            Dim previous0 As Integer = 0

            For i As Integer = 0 To maxSymbolValue
                norm(i) = 0S
            Next

            bitStream = MemReadLE32Pad(pad, ip)
            nbBits = CInt((bitStream And 15UI) + 5UI)
            If nbBits > 15 Then Throw New InvalidDataException("Zstd: FSE tableLog 过大。")
            bitStream >>= 4
            bitCount = 4
            tableLog = nbBits
            remaining = (1 << nbBits) + 1
            threshold = 1 << nbBits
            nbBits += 1

            Do
                If previous0 <> 0 Then
                    Dim repeats As Integer = ZstdManagedTables.CountTrailingZeros32((Not bitStream) Or &H80000000UI) >> 1
                    While repeats >= 12
                        charnum += 3 * 12
                        If ip <= iend - 7 Then
                            ip += 3
                        Else
                            bitCount -= 8 * (iend - 7 - ip)
                            bitCount = bitCount And 31
                            ip = iend - 4
                        End If
                        bitStream = MemReadLE32Pad(pad, ip) >> bitCount
                        repeats = ZstdManagedTables.CountTrailingZeros32((Not bitStream) Or &H80000000UI) >> 1
                    End While

                    charnum += 3 * repeats
                    bitStream >>= (2 * repeats)
                    bitCount += 2 * repeats
                    charnum += CInt(bitStream And 3UI)
                    bitCount += 2
                    If charnum >= maxSV1 Then Exit Do

                    If ip <= iend - 7 OrElse ip + (bitCount >> 3) <= iend - 4 Then
                        ip += bitCount >> 3
                        bitCount = bitCount And 7
                    Else
                        bitCount -= 8 * (iend - 4 - ip)
                        bitCount = bitCount And 31
                        ip = iend - 4
                    End If
                    bitStream = MemReadLE32Pad(pad, ip) >> bitCount
                End If

                Dim maxv As Integer = 2 * threshold - 1 - remaining
                Dim count As Integer
                If (bitStream And CUInt(threshold - 1)) < CUInt(maxv) Then
                    count = CInt(bitStream And CUInt(threshold - 1))
                    bitCount += nbBits - 1
                Else
                    count = CInt(bitStream And CUInt(2 * threshold - 1))
                    If count >= threshold Then count -= maxv
                    bitCount += nbBits
                End If

                count -= 1
                If count >= 0 Then
                    remaining -= count
                Else
                    remaining += count
                End If

                norm(charnum) = CShort(count)
                charnum += 1
                previous0 = If(count = 0, 1, 0)

                If remaining < threshold Then
                    If remaining <= 1 Then Exit Do
                    nbBits = ZstdManagedTables.HighBit32(CUInt(remaining)) + 1
                    threshold = 1 << (nbBits - 1)
                End If

                If charnum >= maxSV1 Then Exit Do

                If ip <= iend - 7 OrElse ip + (bitCount >> 3) <= iend - 4 Then
                    ip += bitCount >> 3
                    bitCount = bitCount And 7
                Else
                    bitCount -= 8 * (iend - 4 - ip)
                    bitCount = bitCount And 31
                    ip = iend - 4
                End If
                bitStream = MemReadLE32Pad(pad, ip) >> bitCount
            Loop

            If remaining <> 1 Then Throw New InvalidDataException("Zstd: FSE 分布表损坏。")
            If charnum > maxSV1 Then Throw New InvalidDataException("Zstd: FSE 符号数量过多。")
            If bitCount > 32 Then Throw New InvalidDataException("Zstd: FSE 比特计数损坏。")
            maxSymbolValue = charnum - 1
            Dim countSize As Integer = ip + ((bitCount + 7) >> 3)
            If countSize > srcSize Then Throw New InvalidDataException("Zstd: FSE 分布表被截断。")
            Return countSize
        End Function

        ' ---------- FSE_buildDTable (generic) ----------

        Public Function FseBuildDecodeTable(norm As Short(), maxSymbolValue As Integer, tableLog As Integer) As ZstdFseDecodeTable
            If maxSymbolValue > 255 Then Throw New InvalidDataException("Zstd: FSE maxSymbol 过大。")
            If tableLog > 12 Then Throw New InvalidDataException("Zstd: FSE tableLog 过大。")

            Dim maxSV1 As Integer = maxSymbolValue + 1
            Dim tableSize As Integer = 1 << tableLog
            Dim highThreshold As Integer = tableSize - 1

            Dim table As New ZstdFseDecodeTable() With {
                .TableLog = tableLog,
                .Symbols = New Byte(tableSize - 1) {},
                .NbBits = New Byte(tableSize - 1) {},
                .NewState = New UShort(tableSize - 1) {}
            }
            Dim symbolNext(maxSV1 - 1) As UShort

            For s As Integer = 0 To maxSV1 - 1
                If norm(s) = -1S Then
                    table.Symbols(highThreshold) = CByte(s)
                    highThreshold -= 1
                    symbolNext(s) = 1US
                Else
                    symbolNext(s) = CUShort(norm(s))
                End If
            Next

            Dim stepSize As Integer = (tableSize >> 1) + (tableSize >> 3) + 3
            Dim tableMask As Integer = tableSize - 1
            Dim position As Integer = 0
            For s As Integer = 0 To maxSV1 - 1
                Dim n As Integer = CInt(norm(s))
                For i As Integer = 0 To n - 1
                    table.Symbols(position) = CByte(s)
                    position = (position + stepSize) And tableMask
                    While position > highThreshold
                        position = (position + stepSize) And tableMask
                    End While
                Next
            Next
            If position <> 0 Then Throw New InvalidDataException("Zstd: FSE 解码表未填满。")

            For u As Integer = 0 To tableSize - 1
                Dim sym As Byte = table.Symbols(u)
                Dim nextState As Integer = CInt(symbolNext(sym))
                symbolNext(sym) = CUShort(nextState + 1)
                Dim nbBits As Integer = tableLog - ZstdManagedTables.HighBit32(CUInt(nextState))
                table.NbBits(u) = CByte(nbBits)
                table.NewState(u) = CUShort((nextState << nbBits) - tableSize)
            Next
            Return table
        End Function

        ' ---------- ZSTD_buildFSETable (sequence symbols) ----------

        Public Function FseBuildSeqTable(norm As Short(), maxSymbolValue As Integer, tableLog As Integer,
                                         baseTable As UInteger(), bitsTable As Byte()) As ZstdSeqDecodeTable
            Dim maxSV1 As Integer = maxSymbolValue + 1
            Dim tableSize As Integer = 1 << tableLog
            Dim highThreshold As Integer = tableSize - 1

            Dim table As New ZstdSeqDecodeTable() With {
                .TableLog = tableLog,
                .NextState = New UShort(tableSize - 1) {},
                .NbBits = New Byte(tableSize - 1) {},
                .NbAdditionalBits = New Byte(tableSize - 1) {},
                .BaseValue = New UInteger(tableSize - 1) {}
            }
            Dim symbolNext(maxSV1 - 1) As UShort

            For s As Integer = 0 To maxSV1 - 1
                If norm(s) = -1S Then
                    table.BaseValue(highThreshold) = CUInt(s)
                    highThreshold -= 1
                    symbolNext(s) = 1US
                Else
                    symbolNext(s) = CUShort(norm(s))
                End If
            Next

            Dim stepSize As Integer = (tableSize >> 1) + (tableSize >> 3) + 3
            Dim tableMask As Integer = tableSize - 1
            Dim position As Integer = 0
            For s As Integer = 0 To maxSV1 - 1
                Dim n As Integer = CInt(norm(s))
                For i As Integer = 0 To n - 1
                    table.BaseValue(position) = CUInt(s)
                    position = (position + stepSize) And tableMask
                    While position > highThreshold
                        position = (position + stepSize) And tableMask
                    End While
                Next
            Next
            If position <> 0 Then Throw New InvalidDataException("Zstd: 序列 FSE 表未填满。")

            For u As Integer = 0 To tableSize - 1
                Dim sym As Integer = CInt(table.BaseValue(u))
                Dim nextState As Integer = CInt(symbolNext(sym))
                symbolNext(sym) = CUShort(nextState + 1)
                Dim nbBits As Integer = tableLog - ZstdManagedTables.HighBit32(CUInt(nextState))
                table.NbBits(u) = CByte(nbBits)
                table.NextState(u) = CUShort((nextState << nbBits) - tableSize)
                table.NbAdditionalBits(u) = bitsTable(sym)
                table.BaseValue(u) = baseTable(sym)
            Next
            Return table
        End Function

        Public Function FseBuildRleSeqTable(baseValue As UInteger, nbAdditionalBits As Byte) As ZstdSeqDecodeTable
            Return New ZstdSeqDecodeTable() With {
                .TableLog = 0,
                .NextState = New UShort() {0US},
                .NbBits = New Byte() {0},
                .NbAdditionalBits = New Byte() {nbAdditionalBits},
                .BaseValue = New UInteger() {baseValue}
            }
        End Function

        ' ---------- FSE decompress (generic, used for Huffman weights) ----------

        Public Function FseDecompressWeights(src As Byte(), offset As Integer, size As Integer,
                                             maxOutput As Integer, maxTableLog As Integer) As Byte()
            If size < 1 Then Throw New InvalidDataException("Zstd: FSE 数据为空。")

            Dim norm(256) As Short
            Dim maxSV As Integer = 255
            Dim tableLog As Integer = 0
            Dim ncountSize As Integer = FseReadNCount(norm, maxSV, tableLog, src, offset, size)
            If tableLog > maxTableLog Then Throw New InvalidDataException("Zstd: FSE tableLog 超限。")

            Dim dt As ZstdFseDecodeTable = FseBuildDecodeTable(norm, maxSV, tableLog)

            Dim dataOffset As Integer = offset + ncountSize
            Dim dataSize As Integer = size - ncountSize
            If dataSize < 1 Then Throw New InvalidDataException("Zstd: FSE 比特流为空。")

            Dim br As New ZstdReverseBitReader()
            br.Init(src, dataOffset, dataSize)

            Dim out(maxOutput - 1) As Byte
            Dim state1 As Integer
            Dim state2 As Integer
            state1 = CInt(br.ReadBits(tableLog))
            br.ReloadDStream()
            state2 = CInt(br.ReadBits(tableLog))
            br.ReloadDStream()

            If br.ReloadDStream() = ZstdBitStatus.Overflow Then
                Throw New InvalidDataException("Zstd: FSE 初始状态溢出。")
            End If

            Dim op As Integer = 0
            Dim olimit As Integer = maxOutput - 3

            While br.ReloadDStream() = ZstdBitStatus.Unfinished AndAlso op < olimit
                out(op) = DecodeSymbol(dt, state1, br) : op += 1
                out(op) = DecodeSymbol(dt, state2, br) : op += 1
                out(op) = DecodeSymbol(dt, state1, br) : op += 1
                out(op) = DecodeSymbol(dt, state2, br) : op += 1
            End While

            Do
                If op > maxOutput - 2 Then Throw New InvalidDataException("Zstd: FSE 输出超出缓冲。")
                out(op) = DecodeSymbol(dt, state1, br) : op += 1
                If br.ReloadDStream() = ZstdBitStatus.Overflow Then
                    out(op) = DecodeSymbol(dt, state2, br) : op += 1
                    Exit Do
                End If
                If op > maxOutput - 2 Then Throw New InvalidDataException("Zstd: FSE 输出超出缓冲。")
                out(op) = DecodeSymbol(dt, state2, br) : op += 1
                If br.ReloadDStream() = ZstdBitStatus.Overflow Then
                    out(op) = DecodeSymbol(dt, state1, br) : op += 1
                    Exit Do
                End If
            Loop

            If op = out.Length Then Return out
            Dim result(op - 1) As Byte
            System.Buffer.BlockCopy(out, 0, result, 0, op)
            Return result
        End Function

        Public Function DecodeSymbol(dt As ZstdFseDecodeTable, ByRef state As Integer, br As ZstdReverseBitReader) As Byte
            Dim sym As Byte = dt.Symbols(state)
            Dim nb As Integer = CInt(dt.NbBits(state))
            Dim lowBits As ULong = br.ReadBits(nb)
            state = CInt(dt.NewState(state)) + CInt(lowBits)
            Return sym
        End Function

        ' ---------- FSE encode table build (used by encoder) ----------

        Public Function FseBuildEncodeTable(norm As Short(), maxSymbolValue As Integer, tableLog As Integer) As ZstdFseEncodeTable
            Dim tableSize As Integer = 1 << tableLog
            Dim tableMask As Integer = tableSize - 1
            Dim stepSize As Integer = (tableSize >> 1) + (tableSize >> 3) + 3
            Dim maxSV1 As Integer = maxSymbolValue + 1

            Dim cumul(maxSV1) As UShort
            Dim tableSymbol(tableSize + 8) As Byte
            Dim highThreshold As Integer = tableSize - 1

            cumul(0) = 0US
            For u As Integer = 1 To maxSV1
                Dim c As Short = norm(u - 1)
                If c = -1S Then
                    cumul(u) = CUShort(cumul(u - 1) + 1US)
                    tableSymbol(highThreshold) = CByte(u - 1)
                    highThreshold -= 1
                Else
                    cumul(u) = CUShort(cumul(u - 1) + CUShort(c))
                End If
            Next
            cumul(maxSV1) = CUShort(tableSize + 1)

            Dim position As Integer = 0
            For s As Integer = 0 To maxSV1 - 1
                Dim freq As Integer = CInt(norm(s))
                For occ As Integer = 0 To freq - 1
                    tableSymbol(position) = CByte(s)
                    position = (position + stepSize) And tableMask
                    While position > highThreshold
                        position = (position + stepSize) And tableMask
                    End While
                Next
            Next

            Dim stateTable(tableSize - 1) As UShort
            For u As Integer = 0 To tableSize - 1
                Dim s As Byte = tableSymbol(u)
                Dim idx As Integer = CInt(cumul(s))
                stateTable(idx) = CUShort(tableSize + u)
                cumul(s) = CUShort(idx + 1)
            Next

            Dim deltaNbBits(maxSymbolValue) As UInteger
            Dim deltaFindState(maxSymbolValue) As Integer

            Dim total As UInteger = 0UI
            For s As Integer = 0 To maxSymbolValue
                Dim c As Short = norm(s)
                If c = 0S Then
                    deltaNbBits(s) = CUInt(((tableLog + 1) << 16) - (1 << tableLog))
                    deltaFindState(s) = 0
                ElseIf c = -1S OrElse c = 1S Then
                    deltaNbBits(s) = CUInt((tableLog << 16) - (1 << tableLog))
                    deltaFindState(s) = UncheckedToInt32(total - 1UI)
                    total += 1UI
                Else
                    Dim maxBitsOut As Integer = tableLog - ZstdManagedTables.HighBit32(CUInt(c) - 1UI)
                    Dim minStatePlus As UInteger = CUInt(c) << maxBitsOut
                    deltaNbBits(s) = CUInt(maxBitsOut << 16) - minStatePlus
                    deltaFindState(s) = UncheckedToInt32(total - CUInt(c))
                    total += CUInt(c)
                End If
            Next

            Return New ZstdFseEncodeTable() With {
                .TableLog = tableLog,
                .StateTable = stateTable,
                .DeltaNbBits = deltaNbBits,
                .DeltaFindState = deltaFindState
            }
        End Function

        ' ---------- FSE encoding state machine ----------

        Public Structure ZstdFseCState
            Public Value As Long
        End Structure

        Public Sub FseInitCState2(ByRef state As ZstdFseCState, ct As ZstdFseEncodeTable, symbol As Integer)
            state.Value = CLng(1) << ct.TableLog
            Dim deltaNbBits As UInteger = ct.DeltaNbBits(symbol)
            Dim nbBitsOut As Integer = CInt((deltaNbBits + (1UI << 15)) >> 16)
            Dim v32 As UInteger = (CUInt(nbBitsOut) << 16) - deltaNbBits
            Dim value As Long = CLng(v32)
            ' C: stateTable[(statePtr.value >> nbBitsOut) + symbolTT.deltaFindState]
            Dim idx As Integer = CInt(value >> nbBitsOut) + ct.DeltaFindState(symbol)
            state.Value = ct.StateTable(idx)
        End Sub

        Public Sub FseEncodeSymbol(bw As ZstdBitWriter, ByRef state As ZstdFseCState, ct As ZstdFseEncodeTable, symbol As Integer)
            Dim deltaNbBits As UInteger = ct.DeltaNbBits(symbol)
            Dim nbBitsOut As Integer = CInt((CUInt(state.Value) + deltaNbBits) >> 16)
            bw.AddBits(CULng(state.Value), nbBitsOut)
            Dim idx As Integer = CInt(state.Value >> nbBitsOut) + ct.DeltaFindState(symbol)
            state.Value = ct.StateTable(idx)
        End Sub

        Public Sub FseFlushCState(bw As ZstdBitWriter, state As ZstdFseCState, ct As ZstdFseEncodeTable)
            bw.AddBits(CULng(state.Value), ct.TableLog)
            bw.FlushBits()
        End Sub

    End Module

End Namespace
