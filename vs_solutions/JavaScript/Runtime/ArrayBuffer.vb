Namespace Runtime

    ''' <summary>
    ''' Minimal contiguous binary buffer exposed to scripts as <c>ArrayBuffer</c>.
    ''' </summary>
    Public NotInheritable Class JsArrayBuffer

        Private ReadOnly bytes As Byte()

        Public ReadOnly Property byteLength As Integer
            Get
                Return bytes.Length
            End Get
        End Property

        Public ReadOnly Property Data As Byte()
            Get
                Return bytes
            End Get
        End Property

        Public Sub New(length As Integer)
            If length < 0 Then Throw New ArgumentOutOfRangeException(NameOf(length))
            bytes = New Byte(length - 1) {}
        End Sub

        Public Sub New(bytes As Byte())
            Me.bytes = If(bytes, New Byte() {})
        End Sub

        Public Function slice(start As Integer, Optional [end] As Integer = -1) As JsArrayBuffer
            Dim from = System.Math.Max(0, System.Math.Min(start, bytes.Length))
            Dim [to] = If([end] < 0, bytes.Length, System.Math.Max(from, System.Math.Min([end], bytes.Length)))
            Dim part([to] - from - 1) As Byte
            If [to] > from Then System.Array.Copy(bytes, from, part, 0, part.Length)
            Return New JsArrayBuffer(part)
        End Function

        Public Function toBase64() As String
            Return System.Convert.ToBase64String(bytes)
        End Function

        Public Overrides Function ToString() As String
            Return $"[object ArrayBuffer {bytes.Length}]"
        End Function

    End Class

    ''' <summary>
    ''' Minimal view over a <see cref="JsArrayBuffer"/> exposed to scripts as <c>Uint8Array</c>.
    ''' </summary>
    Public NotInheritable Class JsUint8Array

        Private ReadOnly sourceBuffer As JsArrayBuffer
        Private ReadOnly offset As Integer
        Private ReadOnly count As Integer

        Public ReadOnly Property length As Integer
            Get
                Return count
            End Get
        End Property

        Public ReadOnly Property byteLength As Integer
            Get
                Return count
            End Get
        End Property

        Public ReadOnly Property byteOffset As Integer
            Get
                Return offset
            End Get
        End Property

        Public ReadOnly Property buffer As JsArrayBuffer
            Get
                Return sourceBuffer
            End Get
        End Property

        Default Public Property Item(index As Integer) As Integer
            Get
                If index < 0 OrElse index >= count Then Return 0
                Return sourceBuffer.Data(offset + index)
            End Get
            Set(value As Integer)
                If index < 0 OrElse index >= count Then
                    Throw New IndexOutOfRangeException($"index {index} is outside the Uint8Array bounds")
                End If
                sourceBuffer.Data(offset + index) = CByte(System.Math.Max(0, System.Math.Min(255, value)))
            End Set
        End Property

        Public Sub New(length As Integer)
            Me.New(New JsArrayBuffer(length))
        End Sub

        Public Sub New(buffer As JsArrayBuffer)
            If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
            Me.sourceBuffer = buffer
            Me.offset = 0
            Me.count = buffer.Data.Length
        End Sub

        Public Sub New(buffer As JsArrayBuffer, byteOffset As Integer, length As Integer)
            If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
            Dim available = System.Math.Max(0, buffer.Data.Length - byteOffset)
            If byteOffset < 0 OrElse length < 0 OrElse length > available Then
                Throw New ArgumentOutOfRangeException("invalid Uint8Array view bounds")
            End If
            Me.sourceBuffer = buffer
            Me.offset = byteOffset
            Me.count = length
        End Sub

        Public Sub fill(value As Integer, Optional start As Integer = 0, Optional [end] As Integer = -1)
            Dim from = System.Math.Max(0, System.Math.Min(start, count))
            Dim [to] = If([end] < 0, count, System.Math.Max(from, System.Math.Min([end], count)))
            Dim b = CByte(System.Math.Max(0, System.Math.Min(255, value)))
            For i = from To [to] - 1
                sourceBuffer.Data(offset + i) = b
            Next
        End Sub

        Public Sub [set](source As JsUint8Array, Optional targetOffset As Integer = 0)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If targetOffset < 0 OrElse targetOffset + source.length > count Then
                Throw New ArgumentOutOfRangeException(NameOf(targetOffset))
            End If
            System.Array.Copy(source.sourceBuffer.Data, source.offset, sourceBuffer.Data, offset + targetOffset, source.length)
        End Sub

        Public Function slice(start As Integer, Optional [end] As Integer = -1) As JsUint8Array
            Dim from = System.Math.Max(0, System.Math.Min(start, count))
            Dim [to] = If([end] < 0, count, System.Math.Max(from, System.Math.Min([end], count)))
            Dim part([to] - from - 1) As Byte
            If [to] > from Then System.Array.Copy(sourceBuffer.Data, offset + from, part, 0, part.Length)
            Return New JsUint8Array(New JsArrayBuffer(part))
        End Function

        Public Function toBase64() As String
            Dim part(count - 1) As Byte
            If count > 0 Then System.Array.Copy(sourceBuffer.Data, offset, part, 0, count)
            Return System.Convert.ToBase64String(part)
        End Function

        Public Function toArray() As Integer()
            Dim values(count - 1) As Integer
            For i = 0 To count - 1
                values(i) = sourceBuffer.Data(offset + i)
            Next
            Return values
        End Function

        Public Overrides Function ToString() As String
            Return $"[object Uint8Array {count}]"
        End Function

    End Class

End Namespace
