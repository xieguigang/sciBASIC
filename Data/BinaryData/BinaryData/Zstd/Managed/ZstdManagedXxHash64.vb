Option Strict On
Option Explicit On

Imports System

Namespace Zstd

    ''' <summary>XXH64 校验和实现（seed=0），用于 zstd 帧校验。</summary>
    Friend Module ZstdManagedXxHash64

        Private Const P1 As ULong = 11400714785074694791UL
        Private Const P2 As ULong = 14029467366897019727UL
        Private Const P3 As ULong = 1609587929392839161UL
        Private Const P4 As ULong = 9650029242287828579UL
        Private Const P5 As ULong = 2870177450012600261UL

        Private Function RotL64(x As ULong, r As Integer) As ULong
            Return (x << r) Or (x >> (64 - r))
        End Function

        Private Function Round(acc As ULong, inputVal As ULong) As ULong
            acc += inputVal * P2
            acc = RotL64(acc, 31)
            acc *= P1
            Return acc
        End Function

        Private Function MergeRound(acc As ULong, val As ULong) As ULong
            val = Round(0UL, val)
            acc = acc Xor val
            acc = acc * P1 + P4
            Return acc
        End Function

        Public Function ComputeHash(data As Byte(), offset As Integer, length As Integer) As ULong
            Dim seed As ULong = 0UL
            Dim index As Integer = offset
            Dim remaining As Integer = length
            Dim h As ULong

            If length >= 32 Then
                Dim v1 As ULong = seed + P1 + P2
                Dim v2 As ULong = seed + P2
                Dim v3 As ULong = seed
                Dim v4 As ULong = seed - P1

                While remaining >= 32
                    v1 = Round(v1, ZstdManagedTables.ReadLE64(data, index))
                    v2 = Round(v2, ZstdManagedTables.ReadLE64(data, index + 8))
                    v3 = Round(v3, ZstdManagedTables.ReadLE64(data, index + 16))
                    v4 = Round(v4, ZstdManagedTables.ReadLE64(data, index + 24))
                    index += 32
                    remaining -= 32
                End While

                h = RotL64(v1, 1) + RotL64(v2, 7) + RotL64(v3, 12) + RotL64(v4, 18)
                h = MergeRound(h, v1)
                h = MergeRound(h, v2)
                h = MergeRound(h, v3)
                h = MergeRound(h, v4)
            Else
                h = seed + P5
            End If

            h += CULng(length)

            While remaining >= 8
                Dim k1 As ULong = Round(0UL, ZstdManagedTables.ReadLE64(data, index))
                h = h Xor k1
                h = RotL64(h, 27) * P1 + P4
                index += 8
                remaining -= 8
            End While

            If remaining >= 4 Then
                Dim k1 As ULong = CULng(ZstdManagedTables.ReadLE32(data, index))
                h = h Xor (k1 * P1)
                h = RotL64(h, 23) * P2 + P3
                index += 4
                remaining -= 4
            End If

            While remaining > 0
                Dim b As ULong = CULng(data(index))
                h = h Xor (b * P5)
                h = RotL64(h, 11) * P1
                index += 1
                remaining -= 1
            End While

            h = h Xor (h >> 33)
            h *= P2
            h = h Xor (h >> 29)
            h *= P3
            h = h Xor (h >> 32)
            Return h
        End Function

    End Module

End Namespace
