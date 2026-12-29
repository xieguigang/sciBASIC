Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.IO

Namespace Zstd

    Friend Enum ZstdBitStatus
        Unfinished = 0
        EndOfBuffer = 1
        Completed = 2
        Overflow = 3
    End Enum

    ''' <summary>
    ''' 从尾部向头部读取的比特流读取器，行为对齐 ZstdSharp 的 BIT_DStream_t。
    ''' </summary>
    Friend NotInheritable Class ZstdReverseBitReader

        Private _src As Byte()
        Private _start As Integer
        Private _end As Integer
        Private _ptr As Integer
        Private _limitPtr As Integer
        Private _bitContainer As ULong
        Private _bitsConsumed As Integer
        Private _overflowed As Boolean

        Public Sub Init(src As Byte(), offset As Integer, size As Integer)
            If src Is Nothing Then Throw New ArgumentNullException(NameOf(src))
            If size < 1 Then Throw New InvalidDataException("Zstd: 比特流为空。")
            If offset < 0 OrElse offset > src.Length - size Then Throw New ArgumentOutOfRangeException(NameOf(offset))

            _src = src
            _start = offset
            _end = offset + size
            _limitPtr = offset + 8
            _overflowed = False

            Dim lastByte As Byte = src(_end - 1)
            If lastByte = 0 Then Throw New InvalidDataException("Zstd: 比特流末尾字节为零。")

            If size >= 8 Then
                _ptr = offset + size - 8
                _bitContainer = ZstdManagedTables.ReadLE64Safe(src, _ptr)
                _bitsConsumed = 8 - ZstdManagedTables.HighBit32(CUInt(lastByte))
            Else
                _ptr = offset
                Dim bc As ULong = 0UL
                For i As Integer = 0 To size - 1
                    bc = bc Or (CULng(src(offset + i)) << (8 * i))
                Next
                _bitContainer = bc
                _bitsConsumed = 8 - ZstdManagedTables.HighBit32(CUInt(lastByte))
                _bitsConsumed += (8 - size) * 8
            End If
        End Sub

        Public Function ReloadDStream() As ZstdBitStatus
            If _overflowed Then Return ZstdBitStatus.Overflow
            If _bitsConsumed > 64 Then
                _overflowed = True
                _ptr = _start
                Return ZstdBitStatus.Overflow
            End If

            If _ptr >= _limitPtr Then
                _ptr -= _bitsConsumed >> 3
                _bitsConsumed = _bitsConsumed And 7
                _bitContainer = ZstdManagedTables.ReadLE64Safe(_src, _ptr)
                Return ZstdBitStatus.Unfinished
            End If

            If _ptr = _start Then
                If _bitsConsumed < 64 Then
                    Return ZstdBitStatus.EndOfBuffer
                End If
                Return ZstdBitStatus.Completed
            End If

            Dim nbBytes As Integer = _bitsConsumed >> 3
            Dim result As ZstdBitStatus = ZstdBitStatus.Unfinished
            If nbBytes > (_ptr - _start) Then
                nbBytes = _ptr - _start
                result = ZstdBitStatus.EndOfBuffer
            End If

            _ptr -= nbBytes
            _bitsConsumed -= nbBytes * 8
            _bitContainer = ZstdManagedTables.ReadLE64Safe(_src, _ptr)
            Return result
        End Function

        Public Function EndOfDStream() As Boolean
            Return (Not _overflowed) AndAlso _ptr = _start AndAlso _bitsConsumed = 64
        End Function

        Public Function LookBits(nbBits As Integer) As ULong
            If nbBits <= 0 Then Return 0UL
            Dim start As Integer = (64 - _bitsConsumed - nbBits) And 63
            Return GetMiddleBits(_bitContainer, start, nbBits)
        End Function

        Public Function LookBitsFast(nbBits As Integer) As ULong
            If nbBits <= 0 Then Return 0UL
            Dim left As Integer = _bitsConsumed And 63
            Dim right As Integer = (0 - nbBits) And 63
            Return (_bitContainer << left) >> right
        End Function

        Public Function ReadBits(nbBits As Integer) As ULong
            If nbBits <= 0 Then Return 0UL
            _bitsConsumed += nbBits
            Dim start As Integer = (0 - _bitsConsumed) And 63
            Return GetMiddleBits(_bitContainer, start, nbBits)
        End Function

        Public Function ReadBitsFast(nbBits As Integer) As ULong
            If nbBits <= 0 Then Return 0UL
            Dim v As ULong = LookBitsFast(nbBits)
            _bitsConsumed += nbBits
            Return v
        End Function

        Public Sub SkipBits(nbBits As Integer)
            _bitsConsumed += nbBits
        End Sub

        Private Shared Function GetMiddleBits(container As ULong, start As Integer, nbBits As Integer) As ULong
            ' C: container >> (start & regMask) & ((1 << nbBits) - 1)
            Dim s As Integer = start And 63
            Dim shifted As ULong = container >> s
            Dim mask As ULong = (1UL << nbBits) - 1UL
            Return shifted And mask
        End Function

    End Class

    ''' <summary>
    ''' 反向比特流写入器（写出的比特流由 ZstdReverseBitReader 从尾部读取）。
    ''' </summary>
    Friend NotInheritable Class ZstdBitWriter

        Private ReadOnly _bytes As New List(Of Byte)()
        Private _bitContainer As ULong
        Private _bitPos As Integer

        Public Sub AddBits(value As ULong, nbBits As Integer)
            If nbBits <= 0 Then Exit Sub
            Dim mask As ULong = If(nbBits >= 64, ULong.MaxValue, (1UL << nbBits) - 1UL)
            _bitContainer = _bitContainer Or ((value And mask) << _bitPos)
            _bitPos += nbBits
        End Sub

        Public Sub FlushBits()
            Dim nbBytes As Integer = _bitPos >> 3
            Dim v As ULong = _bitContainer
            For i As Integer = 0 To nbBytes - 1
                _bytes.Add(CByte(v And &HFFUL))
                v >>= 8
            Next
            If nbBytes >= 8 Then
                _bitContainer = 0UL
            Else
                _bitContainer >>= (nbBytes * 8)
            End If
            _bitPos = _bitPos And 7
        End Sub

        Public Function Close() As Byte()
            AddBits(1UL, 1)
            FlushBits()
            If _bitPos > 0 Then
                _bytes.Add(CByte(_bitContainer And &HFFUL))
            End If
            Return _bytes.ToArray()
        End Function

        Public ReadOnly Property Length As Integer
            Get
                Return _bytes.Count
            End Get
        End Property

    End Class

End Namespace
