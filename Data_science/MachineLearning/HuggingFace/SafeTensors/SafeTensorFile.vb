' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\SafeTensors\SafeTensorFile.vb
' /********************************************************************************/

Imports System.IO
Imports System.Text
Imports Microsoft.VisualBasic.Data.IO
Imports IOPath = System.IO.Path

Namespace SafeTensors

    ''' <summary>
    ''' safetensors 权重文件的读写门面。
    ''' </summary>
    ''' <remarks>
    ''' 文件布局：<c>[8 字节小端 UInt64 头部长度][UTF-8 JSON 头部（空格补齐至 8 字节）][裸张量字节]</c>。
    ''' 数据区不允许空洞；写出时按元素大小降序排列张量，使每个张量的起始偏移按其元素大小对齐。
    ''' 张量数据只按请求读取，不会把整个大模型文件加载进内存。
    ''' </remarks>
    Public NotInheritable Class SafeTensorFile

        ''' <summary>头部长度字段占用的字节数。</summary>
        Public Const HeaderLengthSize As Integer = 8

        ''' <summary>safetensors 规范规定的头部长度上限（100 MB）。</summary>
        Public Const MaxHeaderBytes As Long = 100000000

        ''' <summary>读取文件头部元信息。</summary>
        Public Shared Function LoadHeader(path As String) As SafeTensorHeader
            If String.IsNullOrEmpty(path) Then
                Throw New ArgumentException("文件路径不能为空", NameOf(path))
            End If

            If Not File.Exists(path) Then
                Throw New FileNotFoundException($"safetensors 文件不存在：'{path}'", path)
            End If

            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                Return LoadHeader(stream)
            End Using
        End Function

        ''' <summary>从流读取头部元信息。</summary>
        Public Shared Function LoadHeader(stream As Stream, Optional leaveOpen As Boolean = False) As SafeTensorHeader
            Dim header As SafeTensorHeader = ReadHeaderCore(stream)
            Dim dataLength As Long = If(stream.CanSeek, stream.Length - stream.Position, -1)

            If dataLength >= 0 Then
                Call header.ValidateDataLength(dataLength)
            End If

            If Not leaveOpen Then
                stream.Dispose()
            End If

            Return header
        End Function

        ''' <summary>读取整个权重文件（惰性建立张量视图，原始字节按条目读入内存）。</summary>
        Public Shared Function Load(path As String) As HuggingFaceWeightSet
            Return Load(path, Nothing)
        End Function

        ''' <summary>
        ''' 只读取指定的参数；<paramref name="names"/> 为 <c>Nothing</c> 时读取全部。
        ''' </summary>
        Public Shared Function Load(path As String, names As IEnumerable(Of String)) As HuggingFaceWeightSet
            If String.IsNullOrEmpty(path) Then
                Throw New ArgumentException("文件路径不能为空", NameOf(path))
            End If

            If Not File.Exists(path) Then
                Throw New FileNotFoundException($"safetensors 文件不存在：'{path}'", path)
            End If

            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan)
                Return Load(stream, names, leaveOpen:=False)
            End Using
        End Function

        ''' <summary>从流读取权重文件。</summary>
        Public Shared Function Load(stream As Stream, Optional leaveOpen As Boolean = False) As HuggingFaceWeightSet
            Return Load(stream, Nothing, leaveOpen)
        End Function

        Private Shared Function Load(stream As Stream, names As IEnumerable(Of String), leaveOpen As Boolean) As HuggingFaceWeightSet
            If stream Is Nothing Then
                Throw New ArgumentNullException(NameOf(stream))
            End If

            If Not stream.CanRead Then
                Throw New ArgumentException("safetensors 流必须可读", NameOf(stream))
            End If

            If Not stream.CanSeek Then
                Throw New ArgumentException("读取 safetensors 权重需要可定位的流", NameOf(stream))
            End If

            Dim header As SafeTensorHeader = ReadHeaderCore(stream)
            Dim dataStart As Long = stream.Position
            Call header.ValidateDataLength(stream.Length - dataStart)

            Dim wanted As New HashSet(Of String)(StringComparer.Ordinal)

            If names Is Nothing Then
                For Each key As String In header.Tensors.Keys
                    Call wanted.Add(key)
                Next
            Else
                For Each name As String In names
                    If Not header.Tensors.ContainsKey(name) Then
                        Throw New KeyNotFoundException($"safetensors 文件中不存在参数 '{name}'")
                    End If

                    Call wanted.Add(name)
                Next
            End If

            Dim weights As New HuggingFaceWeightSet()
            Dim infos As List(Of SafeTensorTensorInfo) = header.Tensors.Values _
                .Where(Function(t) wanted.Contains(t.Name)) _
                .OrderBy(Function(t) t.DataOffsets(0)) _
                .ToList()

            For Each info As SafeTensorTensorInfo In infos
                Dim length As Long = info.DataOffsets(1) - info.DataOffsets(0)

                If length > Integer.MaxValue Then
                    Throw New InvalidDataException(
                        $"张量 '{info.Name}' 超过单个数组的字节上限：{length}")
                End If

                Dim raw As Byte() = New Byte(CInt(length) - 1) {}
                stream.Seek(dataStart + info.DataOffsets(0), SeekOrigin.Begin)
                Call ReadExactly(stream, raw, raw.Length)
                Call weights.Add(info.Name, raw, info.DType, info.Shape)
            Next

            If Not leaveOpen Then
                stream.Dispose()
            End If

            Return weights
        End Function

        ''' <summary>把权重写入指定路径；父目录不存在时自动创建。</summary>
        Public Shared Sub Save(path As String, weights As HuggingFaceWeightSet,
                               Optional metadata As IDictionary(Of String, String) = Nothing)
            If String.IsNullOrEmpty(path) Then
                Throw New ArgumentException("文件路径不能为空", NameOf(path))
            End If

            Dim directory As String = IOPath.GetDirectoryName(IOPath.GetFullPath(path))

            If Not String.IsNullOrEmpty(directory) AndAlso Not System.IO.Directory.Exists(directory) Then
                Call System.IO.Directory.CreateDirectory(directory)
            End If

            Using stream As New FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None)
                Call Save(stream, weights, metadata, leaveOpen:=False)
            End Using
        End Sub

        ''' <summary>把权重写入流。</summary>
        Public Shared Sub Save(stream As Stream, weights As HuggingFaceWeightSet,
                               Optional metadata As IDictionary(Of String, String) = Nothing,
                               Optional leaveOpen As Boolean = False)
            If stream Is Nothing Then
                Throw New ArgumentNullException(NameOf(stream))
            End If

            If weights Is Nothing Then
                Throw New ArgumentNullException(NameOf(weights))
            End If

            Dim header As SafeTensorHeader = weights.ToHeader()

            If metadata IsNot Nothing Then
                For Each item As KeyValuePair(Of String, String) In metadata
                    header.Metadata(item.Key) = If(item.Value, "")
                Next
            End If

            Dim json As String = header.ToJson()
            Dim jsonBytes As Byte() = Encoding.UTF8.GetBytes(json)

            If jsonBytes.Length > MaxHeaderBytes Then
                Throw New InvalidDataException($"safetensors 头部超过 100 MB 上限：{jsonBytes.Length} 字节")
            End If

            Dim paddedLength As Long = Align8(CLng(jsonBytes.Length))

            Using writer As New BinaryDataWriter(stream, Encoding.UTF8, True)
                writer.ByteOrder = ByteOrder.LittleEndian
                Call writer.Write(CULng(paddedLength))
                Call writer.Write(jsonBytes)

                Dim padding As Integer = CInt(paddedLength) - jsonBytes.Length

                If padding > 0 Then
                    Call writer.Write(New String(" "c, padding), BinaryStringFormat.NoPrefixOrTermination, Encoding.ASCII)
                End If

                For Each entry As SafeTensorEntry In weights.GetOrderedEntries()
                    Call writer.Write(entry.RawBytes)
                Next

                Call writer.Flush()
            End Using

            If Not leaveOpen Then
                stream.Dispose()
            End If
        End Sub

        ''' <summary>解析远程读取到的前 8 字节，得到 safetensors 头部长度。</summary>
        Public Shared Function ReadHeaderLength(bytes As Byte()) As Long
            If bytes Is Nothing OrElse bytes.Length < HeaderLengthSize Then
                Throw New InvalidDataException("远程 safetensors 头部数据不足 8 字节")
            End If

            Dim prefix As Byte() = New Byte(HeaderLengthSize - 1) {}
            Call Array.Copy(bytes, prefix, HeaderLengthSize)

            If Not BitConverter.IsLittleEndian Then
                Call Array.Reverse(prefix)
            End If

            Dim length As ULong = BitConverter.ToUInt64(prefix, 0)

            If length = 0 OrElse length > CULng(MaxHeaderBytes) Then
                Throw New InvalidDataException($"远程 safetensors 头部长度非法：{length}")
            End If

            Return CLng(length)
        End Function

        ''' <summary>
        ''' 从 HTTP Range 读取到的字节中解析头部（前 8 字节为长度，其后为 JSON）。
        ''' </summary>
        Public Shared Function ReadHeaderRange(bytes As Byte()) As SafeTensorHeader
            Dim length As Long = ReadHeaderLength(bytes)
            Dim expected As Long = HeaderLengthSize + length

            If bytes.Length < expected Then
                Throw New InvalidDataException(
                    $"远程 safetensors 头部数据不完整：需要 {expected} 字节，实际 {bytes.Length} 字节")
            End If

            Dim json As String = Encoding.UTF8.GetString(bytes, HeaderLengthSize, CInt(length))

            Return SafeTensorHeader.Parse(json)
        End Function

        Private Shared Function ReadHeaderCore(stream As Stream) As SafeTensorHeader
            Using reader As New BinaryDataReader(stream, Encoding.UTF8, True)
                reader.ByteOrder = ByteOrder.LittleEndian
                Dim length As ULong = reader.ReadUInt64()

                If length = 0 OrElse length > CULng(MaxHeaderBytes) Then
                    Throw New InvalidDataException($"safetensors 头部长度非法：{length}")
                End If

                Dim buffer As Byte() = New Byte(CInt(length) - 1) {}
                Call ReadExactly(reader, buffer, buffer.Length)
                Dim json As String = Encoding.UTF8.GetString(buffer)

                Return SafeTensorHeader.Parse(json)
            End Using
        End Function

        Private Shared Sub ReadExactly(reader As BinaryDataReader, buffer As Byte(), count As Integer)
            Dim offset As Integer = 0

            While offset < count
                Dim read As Integer = reader.Read(buffer, offset, count - offset)

                If read <= 0 Then
                    Throw New EndOfStreamException($"safetensors 数据提前结束：已读取 {offset}/{count} 字节")
                End If

                offset += read
            End While
        End Sub

        Private Shared Sub ReadExactly(stream As Stream, buffer As Byte(), count As Integer)
            Dim offset As Integer = 0

            While offset < count
                Dim read As Integer = stream.Read(buffer, offset, count - offset)

                If read <= 0 Then
                    Throw New EndOfStreamException($"safetensors 数据提前结束：已读取 {offset}/{count} 字节")
                End If

                offset += read
            End While
        End Sub

        Private Shared Function Align8(value As Long) As Long
            Return (value + 7L) And Not 7L
        End Function

    End Class

End Namespace
