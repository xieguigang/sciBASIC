Option Strict On
Option Explicit On

Imports System
Imports System.IO

Namespace Zstd

    ''' <summary>可增长的字节缓冲。</summary>
    Friend NotInheritable Class ZstdByteBuffer

        Private _data As Byte()
        Private _length As Integer

        Public Sub New(Optional initialCapacity As Integer = 256)
            If initialCapacity < 16 Then initialCapacity = 16
            _data = New Byte(initialCapacity - 1) {}
            _length = 0
        End Sub

        Public ReadOnly Property Length As Integer
            Get
                Return _length
            End Get
        End Property

        Public ReadOnly Property Buffer As Byte()
            Get
                Return _data
            End Get
        End Property

        Public Sub Clear()
            _length = 0
        End Sub

        Public Sub EnsureCapacity(required As Integer)
            If required <= _data.Length Then Return
            Dim cap As Integer = _data.Length
            While cap < required
                If cap > Integer.MaxValue \ 2 Then
                    cap = required
                Else
                    cap = cap * 2
                End If
            End While
            Dim newData(cap - 1) As Byte
            System.Buffer.BlockCopy(_data, 0, newData, 0, _length)
            _data = newData
        End Sub

        Public Sub Append(value As Byte)
            EnsureCapacity(_length + 1)
            _data(_length) = value
            _length += 1
        End Sub

        Public Sub AppendRange(src As Byte(), offset As Integer, count As Integer)
            If count <= 0 Then Return
            EnsureCapacity(_length + count)
            System.Buffer.BlockCopy(src, offset, _data, _length, count)
            _length += count
        End Sub

        Public Sub AppendRepeated(value As Byte, count As Integer)
            If count <= 0 Then Return
            EnsureCapacity(_length + count)
            For i As Integer = 0 To count - 1
                _data(_length + i) = value
            Next
            _length += count
        End Sub

        Public Sub AppendMatch(offset As Integer, length As Integer)
            If offset <= 0 OrElse offset > _length Then Throw New InvalidDataException("Zstd: 匹配偏移越界。")
            EnsureCapacity(_length + length)
            Dim srcPos As Integer = _length - offset
            Dim dstPos As Integer = _length
            For i As Integer = 0 To length - 1
                _data(dstPos) = _data(srcPos)
                srcPos += 1
                dstPos += 1
            Next
            _length = dstPos
        End Sub

        Public Function ToArray() As Byte()
            If _length = 0 Then Return Array.Empty(Of Byte)()
            Dim result(_length - 1) As Byte
            System.Buffer.BlockCopy(_data, 0, result, 0, _length)
            Return result
        End Function

    End Class

End Namespace
