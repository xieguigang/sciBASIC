Option Strict On
Option Explicit On
Imports std = System.Math

Imports System
Imports System.Collections.Generic

Namespace Zstd

    Friend Module ZstdManagedEncoder

        Private ReadOnly _encLock As New Object()
        Private _encLL As ZstdFseEncodeTable
        Private _encOF As ZstdFseEncodeTable
        Private _encML As ZstdFseEncodeTable

        Private Sub EnsureEncodeTables()
            If _encLL IsNot Nothing Then Return
            SyncLock _encLock
                If _encLL Is Nothing Then
                    _encLL = ZstdManagedFse.FseBuildEncodeTable(ZstdManagedTables.LL_defaultNorm, 35, 6)
                    _encOF = ZstdManagedFse.FseBuildEncodeTable(ZstdManagedTables.OF_defaultNorm, 28, 5)
                    _encML = ZstdManagedFse.FseBuildEncodeTable(ZstdManagedTables.ML_defaultNorm, 52, 6)
                End If
            End SyncLock
        End Sub

        Private Function SearchDepth(level As Integer) As Integer
            If level <= 1 Then Return 1
            If level <= 3 Then Return 2
            If level <= 6 Then Return 4
            If level <= 9 Then Return 8
            If level <= 15 Then Return 12
            Return 16
        End Function

        Private Function Hash4(src As Byte(), index As Integer) As Integer
            Dim v As UInteger = ZstdManagedTables.ReadLE32(src, index)
            Return CInt(((CULng(v) * 2654435761UL) >> 16) And 65535UL)
        End Function

        Private Function MatchLength(src As Byte(), offset As Integer, cand As Integer, pos As Integer, maxLen As Integer) As Integer
            Dim k As Integer = 0
            While k < maxLen AndAlso src(offset + cand + k) = src(offset + pos + k)
                k += 1
            End While
            Return k
        End Function

        Private Sub AppendByte(output As ZstdByteBuffer, value As Integer)
            output.Append(CByte(value And &HFF))
        End Sub

        Private Sub WriteBlockHeader(output As ZstdByteBuffer, blockType As Integer, size As Integer, last As Boolean)
            Dim v As UInteger = (CUInt(size) << 3) Or (CUInt(blockType And 3) << 1) Or If(last, 1UI, 0UI)
            Dim hdr(2) As Byte
            ZstdManagedTables.WriteLE24(hdr, 0, v)
            output.AppendRange(hdr, 0, 3)
        End Sub

        Private Sub WriteFrameHeader(output As ZstdByteBuffer, contentSize As ULong)
            ZstdManagedTables.WriteUInt32LE(output, ZstdManagedTables.MagicNumber)

            Dim fcsFlag As Integer
            If contentSize <= 255UL Then
                fcsFlag = 0
            ElseIf contentSize <= 65791UL Then
                fcsFlag = 1
            ElseIf contentSize <= &HFFFFFFFFUL Then
                fcsFlag = 2
            Else
                fcsFlag = 3
            End If

            Dim fhd As Integer = (fcsFlag << 6) Or (1 << 5)
            output.Append(CByte(fhd))

            Select Case fcsFlag
                Case 0
                    output.Append(CByte(contentSize And &HFFUL))
                Case 1
                    Dim v As UInteger = CUInt(contentSize - 256UL)
                    ZstdManagedTables.WriteUInt16LE(output, v)
                Case 2
                    ZstdManagedTables.WriteUInt32LE(output, CUInt(contentSize))
                Case Else
                    ZstdManagedTables.WriteUInt64LE(output, contentSize)
            End Select
        End Sub

        Private Sub WriteLiteralsSection(output As ZstdByteBuffer, literals As ZstdByteBuffer)
            Dim litSize As Integer = literals.Length

            If litSize <= 31 Then
                output.Append(CByte(litSize << 3))
            ElseIf litSize <= 4095 Then
                Dim v As UInteger = (CUInt(litSize) << 4) Or 4UI
                ZstdManagedTables.WriteUInt16LE(output, v)
            Else
                Dim v As UInteger = (CUInt(litSize) << 4) Or 12UI
                Dim b0 As Byte = CByte(v And &HFFUI)
                Dim b1 As Byte = CByte((v >> 8) And &HFFUI)
                Dim b2 As Byte = CByte((v >> 16) And &HFFUI)
                output.Append(b0)
                output.Append(b1)
                output.Append(b2)
            End If

            If litSize > 0 Then
                output.AppendRange(literals.Buffer, 0, litSize)
            End If
        End Sub

        Private Sub WriteSequenceCount(output As ZstdByteBuffer, nbSeq As Integer)
            If nbSeq < 128 Then
                output.Append(CByte(nbSeq))
            ElseIf nbSeq < 32512 Then
                Dim b0 As Integer = &H80 + ((nbSeq >> 8) And &H7F)
                Dim b1 As Integer = nbSeq And &HFF
                output.Append(CByte(b0))
                output.Append(CByte(b1))
            Else
                Dim v As Integer = nbSeq - &H7F00
                output.Append(CByte(&HFF))
                output.Append(CByte(v And &HFF))
                output.Append(CByte((v >> 8) And &HFF))
            End If
        End Sub

        Private Structure SeqDef
            Public LitLen As Integer
            Public MatchLen As Integer
            Public Offset As Integer
        End Structure

        Private Sub WriteSequencesSection(output As ZstdByteBuffer, seqs As List(Of SeqDef))
            Dim nbSeq As Integer = seqs.Count
            WriteSequenceCount(output, nbSeq)
            If nbSeq = 0 Then Exit Sub

            ' modes: predefined for LL / OF / ML, reserved bits = 0
            output.Append(0)

            EnsureEncodeTables()

            Dim litLens(nbSeq - 1) As UInteger
            Dim mlBases(nbSeq - 1) As UInteger
            Dim offBases(nbSeq - 1) As UInteger
            Dim llCodes(nbSeq - 1) As Integer
            Dim mlCodes(nbSeq - 1) As Integer
            Dim ofCodes(nbSeq - 1) As Integer

            For i As Integer = 0 To nbSeq - 1
                Dim l As UInteger = CUInt(seqs(i).LitLen)
                Dim mBase As UInteger = CUInt(seqs(i).MatchLen - 3)
                Dim oBase As UInteger = CUInt(seqs(i).Offset) + 3UI

                litLens(i) = l
                mlBases(i) = mBase
                offBases(i) = oBase

                Dim llc As Integer = ZstdManagedTables.LLcode(l)
                Dim mlc As Integer = ZstdManagedTables.MLcode(mBase)
                Dim ofc As Integer = ZstdManagedTables.HighBit32(oBase)

                If llc > 35 Then Throw New InvalidOperationException("Zstd: LL code 超出预定义表范围。")
                If mlc > 52 Then Throw New InvalidOperationException("Zstd: ML code 超出预定义表范围。")
                If ofc > 28 Then Throw New InvalidOperationException("Zstd: OF code 超出预定义表范围。")

                llCodes(i) = llc
                mlCodes(i) = mlc
                ofCodes(i) = ofc
            Next

            Dim bw As New ZstdBitWriter()
            Dim stML As ZstdFseCState = Nothing
            Dim stOF As ZstdFseCState = Nothing
            Dim stLL As ZstdFseCState = Nothing

            Dim last As Integer = nbSeq - 1
            ZstdManagedFse.FseInitCState2(stML, _encML, mlCodes(last))
            ZstdManagedFse.FseInitCState2(stOF, _encOF, ofCodes(last))
            ZstdManagedFse.FseInitCState2(stLL, _encLL, llCodes(last))

            bw.AddBits(CULng(litLens(last)), CInt(ZstdManagedTables.LL_bits(llCodes(last))))
            bw.AddBits(CULng(mlBases(last)), CInt(ZstdManagedTables.ML_bits(mlCodes(last))))
            bw.AddBits(CULng(offBases(last)), ofCodes(last))
            bw.FlushBits()

            For n As Integer = nbSeq - 2 To 0 Step -1
                Dim llC As Integer = llCodes(n)
                Dim ofC As Integer = ofCodes(n)
                Dim mlC As Integer = mlCodes(n)
                Dim llB As Integer = CInt(ZstdManagedTables.LL_bits(llC))
                Dim ofB As Integer = ofC
                Dim mlB As Integer = CInt(ZstdManagedTables.ML_bits(mlC))

                ZstdManagedFse.FseEncodeSymbol(bw, stOF, _encOF, ofC)
                ZstdManagedFse.FseEncodeSymbol(bw, stML, _encML, mlC)
                ZstdManagedFse.FseEncodeSymbol(bw, stLL, _encLL, llC)

                If ofB + mlB + llB >= 31 Then bw.FlushBits()

                bw.AddBits(CULng(litLens(n)), llB)
                bw.AddBits(CULng(mlBases(n)), mlB)
                If ofB + mlB + llB > 56 Then bw.FlushBits()
                bw.AddBits(CULng(offBases(n)), ofB)
                bw.FlushBits()
            Next

            ZstdManagedFse.FseFlushCState(bw, stML, _encML)
            ZstdManagedFse.FseFlushCState(bw, stOF, _encOF)
            ZstdManagedFse.FseFlushCState(bw, stLL, _encLL)

            Dim stream As Byte() = bw.Close()
            output.AppendRange(stream, 0, stream.Length)
        End Sub

        Public Function Compress(src As Byte(), offset As Integer, count As Integer, level As Integer) As Byte()
            If count = 0 Then
                Dim emptyOut As New ZstdByteBuffer(32)
                WriteFrameHeader(emptyOut, 0UL)
                WriteBlockHeader(emptyOut, 0, 0, True)
                Return emptyOut.ToArray()
            End If

            Dim output As New ZstdByteBuffer(std.Max(128, count \ 2 + 128))
            WriteFrameHeader(output, CULng(count))

            Dim head(65535) As Integer
            For i As Integer = 0 To head.Length - 1
                head(i) = -1
            Next
            Dim prev(count - 1) As Integer

            Dim depthBase As Integer = SearchDepth(level)
            Dim blockStart As Integer = 0
            Const WindowMax As Integer = 131072

            While blockStart < count
                Dim blockLen As Integer = std.Min(131072, count - blockStart)
                Dim blockEnd As Integer = blockStart + blockLen
                Dim literals As New ZstdByteBuffer(std.Min(blockLen, 4096))
                Dim seqs As New List(Of SeqDef)()
                Dim anchor As Integer = blockStart
                Dim pos As Integer = blockStart

                While pos < blockEnd
                    If pos + 4 <= count Then
                        Dim h As Integer = Hash4(src, offset + pos)
                        Dim cand As Integer = head(h)
                        Dim bestLen As Integer = 0
                        Dim bestOff As Integer = 0
                        Dim depth As Integer = depthBase
                        Dim minPos As Integer = pos - WindowMax

                        While cand >= 0 AndAlso cand >= minPos AndAlso depth > 0
                            Dim maxLen As Integer = blockEnd - pos
                            Dim mlen As Integer = MatchLength(src, offset, cand, pos, maxLen)
                            If mlen > bestLen Then
                                bestLen = mlen
                                bestOff = pos - cand
                                If bestLen >= 2048 Then Exit While
                            End If
                            cand = prev(cand)
                            depth -= 1
                        End While

                        ' insert current position
                        prev(pos) = head(h)
                        head(h) = pos

                        If bestLen >= 4 Then
                            Dim litLen As Integer = pos - anchor
                            If litLen > 0 Then
                                literals.AppendRange(src, offset + anchor, litLen)
                            End If
                            Dim s As New SeqDef() With {
                                .LitLen = litLen,
                                .MatchLen = bestLen,
                                .Offset = bestOff
                            }
                            seqs.Add(s)

                            Dim k As Integer = 1
                            While k < bestLen
                                Dim ipos As Integer = pos + k
                                If ipos + 4 <= count Then
                                    Dim hh As Integer = Hash4(src, offset + ipos)
                                    prev(ipos) = head(hh)
                                    head(hh) = ipos
                                End If
                                k += 1
                            End While

                            pos += bestLen
                            anchor = pos
                        Else
                            pos += 1
                        End If
                    Else
                        pos += 1
                    End If
                End While

                If blockEnd > anchor Then
                    literals.AppendRange(src, offset + anchor, blockEnd - anchor)
                End If

                Dim isLast As Boolean = (blockEnd >= count)
                Dim srcOffset As Integer = offset + blockStart

                ' RLE check
                Dim isRle As Boolean = blockLen > 0
                If isRle Then
                    Dim first As Byte = src(srcOffset)
                    For i As Integer = 1 To blockLen - 1
                        If src(srcOffset + i) <> first Then
                            isRle = False
                            Exit For
                        End If
                    Next
                End If

                If isRle Then
                    WriteBlockHeader(output, 1, blockLen, isLast)
                    output.Append(src(srcOffset))
                Else
                    Dim compressed As ZstdByteBuffer = Nothing
                    If seqs.Count > 0 Then
                        compressed = New ZstdByteBuffer(std.Max(64, literals.Length + seqs.Count * 8))
                        WriteLiteralsSection(compressed, literals)
                        WriteSequencesSection(compressed, seqs)
                    End If

                    If compressed IsNot Nothing AndAlso compressed.Length < blockLen Then
                        WriteBlockHeader(output, 2, compressed.Length, isLast)
                        output.AppendRange(compressed.Buffer, 0, compressed.Length)
                    Else
                        WriteBlockHeader(output, 0, blockLen, isLast)
                        output.AppendRange(src, srcOffset, blockLen)
                    End If
                End If

                blockStart = blockEnd
            End While

            Return output.ToArray()
        End Function

        Public Function CompressBound(length As Integer) As Integer
            If length < 0 Then Throw New ArgumentOutOfRangeException(NameOf(length))
            Dim r As Long = CLng(length) + (CLng(length) >> 8)
            If length < 131072 Then
                r += CLng((131072 - length) >> 11)
            End If
            If r > Integer.MaxValue Then Throw New ArgumentOutOfRangeException(NameOf(length))
            Return CInt(r)
        End Function

    End Module

End Namespace
