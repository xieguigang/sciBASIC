Option Strict On
Option Explicit On

Imports System

Namespace Zstd

    ''' <summary>
    ''' Zstandard 编解码用到的常量表（LL/ML/OF 的 base、额外位数、默认归一化分布等）。
    ''' </summary>
    Friend Module ZstdManagedTables

        Public Const MagicNumber As UInteger = &HFD2FB528UI
        Public Const SkippableMagic As UInteger = &H184D2A50UI
        Public Const SkippableMagicMask As UInteger = &HFFFFFFF0UI

        Public Const MaxBlockSize As Integer = 131072
        Public Const MinMatch As Integer = 4

        Public ReadOnly LL_bits As Byte() = {
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 1, 1, 2, 2, 3, 3, 4, 6, 7, 8, 9, 10, 11, 12,
            13, 14, 15, 16
        }

        Public ReadOnly LL_base As UInteger() = {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            16, 18, 20, 22, 24, 28, 32, 40, 48, 64, 128, 256, 512, 1024, 2048,
            4096, 8192, 16384, 32768, 65536
        }

        Public ReadOnly ML_bits As Byte() = {
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 1, 1, 2, 2, 3, 3, 4, 4, 5, 7, 8, 9, 10, 11,
            12, 13, 14, 15, 16
        }

        Public ReadOnly ML_base As UInteger() = {
            3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18,
            19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34,
            35, 37, 39, 41, 43, 47, 51, 59, 67, 83, 99, 131, 259, 515, 1027,
            2051, 4099, 8195, 16387, 32771, 65539
        }

        Public ReadOnly OF_bits As Byte() = {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31
        }

        Public ReadOnly OF_base As UInteger() = {
            0, 1, 1, 5, 13, 29, 61, 125, 253, 509, 1021, 2045, 4093, 8189,
            16381, 32765, 65533, 131069, 262141, 524285, 1048573, 2097149,
            4194301, 8388605, 16777213, 33554429, 67108861, 134217725,
            268435453, 536870909, 1073741821, 2147483645
        }

        Public ReadOnly LL_defaultNorm As Short() = {
            4S, 3S, 2S, 2S, 2S, 2S, 2S, 2S, 2S, 2S, 2S, 2S, 2S, 1S, 1S, 1S,
            2S, 2S, 2S, 2S, 2S, 2S, 2S, 2S, 2S, 3S, 2S, 1S, 1S, 1S, 1S, 1S,
            -1S, -1S, -1S, -1S
        }

        Public ReadOnly ML_defaultNorm As Short() = {
            1S, 4S, 3S, 2S, 2S, 2S, 2S, 2S, 2S, 1S, 1S, 1S, 1S, 1S, 1S, 1S,
            1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S,
            1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S,
            -1S, -1S, -1S, -1S, -1S, -1S
        }

        Public ReadOnly OF_defaultNorm As Short() = {
            1S, 1S, 1S, 1S, 1S, 1S, 2S, 2S, 2S, 1S, 1S, 1S, 1S, 1S, 1S,
            1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, 1S, -1S, -1S, -1S, -1S, -1S
        }

        Private ReadOnly LL_Code As Byte() = {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            16, 16, 17, 17, 18, 18, 19, 19, 20, 20, 20, 20, 21, 21, 21, 21,
            22, 22, 22, 22, 22, 22, 22, 22, 23, 23, 23, 23, 23, 23, 23, 23,
            24, 24, 24, 24, 24, 24, 24, 24, 24, 24, 24, 24, 24, 24, 24, 24
        }

        Private ReadOnly ML_Code As Byte() = {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31,
            32, 32, 33, 33, 34, 34, 35, 35, 36, 36, 36, 36, 37, 37, 37, 37,
            38, 38, 38, 38, 38, 38, 38, 38, 39, 39, 39, 39, 39, 39, 39, 39,
            40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40,
            41, 41, 41, 41, 41, 41, 41, 41, 41, 41, 41, 41, 41, 41, 41, 41,
            42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42,
            42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42, 42
        }

        Public Function HighBit32(v As UInteger) As Integer
            If v = 0UI Then Return 0
            Dim n As Integer = 31
            While (v And (1UI << n)) = 0UI
                n -= 1
            End While
            Return n
        End Function

        Public Function CountTrailingZeros32(v As UInteger) As Integer
            If v = 0UI Then Return 32
            Dim n As Integer = 0
            While (v And 1UI) = 0UI
                v >>= 1
                n += 1
            End While
            Return n
        End Function

        Public Function LLcode(litLength As UInteger) As Integer
            If litLength > 63UI Then Return HighBit32(litLength) + 19
            Return CInt(LL_Code(CInt(litLength)))
        End Function

        Public Function MLcode(mlBase As UInteger) As Integer
            If mlBase > 127UI Then Return HighBit32(mlBase) + 36
            Return CInt(ML_Code(CInt(mlBase)))
        End Function

        Public Function ReadLE16(src As Byte(), index As Integer) As UInteger
            Return CUInt(src(index)) Or (CUInt(src(index + 1)) << 8)
        End Function

        Public Function ReadLE24(src As Byte(), index As Integer) As UInteger
            Return CUInt(src(index)) Or (CUInt(src(index + 1)) << 8) Or (CUInt(src(index + 2)) << 16)
        End Function

        Public Function ReadLE32(src As Byte(), index As Integer) As UInteger
            Return CUInt(src(index)) Or (CUInt(src(index + 1)) << 8) Or
                   (CUInt(src(index + 2)) << 16) Or (CUInt(src(index + 3)) << 24)
        End Function

        Public Function ReadLE64(src As Byte(), index As Integer) As ULong
            Dim v As ULong = 0UL
            For i As Integer = 0 To 7
                v = v Or (CULng(src(index + i)) << (8 * i))
            Next
            Return v
        End Function

        Public Function ReadLE64Safe(src As Byte(), index As Integer) As ULong
            Dim v As ULong = 0UL
            For i As Integer = 0 To 7
                Dim idx As Integer = index + i
                If idx >= 0 AndAlso idx < src.Length Then
                    v = v Or (CULng(src(idx)) << (8 * i))
                End If
            Next
            Return v
        End Function

        Public Sub WriteLE24(dst As Byte(), index As Integer, value As UInteger)
            dst(index) = CByte(value And &HFFUI)
            dst(index + 1) = CByte((value >> 8) And &HFFUI)
            dst(index + 2) = CByte((value >> 16) And &HFFUI)
        End Sub

        Public Sub WriteLE32(dst As Byte(), index As Integer, value As UInteger)
            dst(index) = CByte(value And &HFFUI)
            dst(index + 1) = CByte((value >> 8) And &HFFUI)
            dst(index + 2) = CByte((value >> 16) And &HFFUI)
            dst(index + 3) = CByte((value >> 24) And &HFFUI)
        End Sub

        Public Sub WriteUInt16LE(output As ZstdByteBuffer, value As UInteger)
            output.Append(CByte(value And &HFFUI))
            output.Append(CByte((value >> 8) And &HFFUI))
        End Sub

        Public Sub WriteUInt32LE(output As ZstdByteBuffer, value As UInteger)
            output.Append(CByte(value And &HFFUI))
            output.Append(CByte((value >> 8) And &HFFUI))
            output.Append(CByte((value >> 16) And &HFFUI))
            output.Append(CByte((value >> 24) And &HFFUI))
        End Sub

        Public Sub WriteUInt64LE(output As ZstdByteBuffer, value As ULong)
            For i As Integer = 0 To 7
                output.Append(CByte((value >> (8 * i)) And &HFFUL))
            Next
        End Sub

    End Module

End Namespace
