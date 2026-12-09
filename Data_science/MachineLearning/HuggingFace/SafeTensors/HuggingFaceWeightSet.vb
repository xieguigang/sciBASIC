' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\SafeTensors\HuggingFaceWeightSet.vb
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace SafeTensors

    ''' <summary>
    ''' 一个权重条目：保存原始字节，并按需提供框架 <see cref="Tensor"/> 视图。
    ''' </summary>
    ''' <remarks>
    ''' 原始字节是写回文件时的权威数据。通过 <see cref="GetTensor"/> 得到的张量会做惰性缓存；
    ''' 若修改了张量数据，需显式调用 <see cref="HuggingFaceWeightSet.UpdateFromTensor"/> 重新编码回原始字节。
    ''' </remarks>
    Public NotInheritable Class SafeTensorEntry

        Private m_tensor As Tensor

        Friend Sub New(name As String, dtype As SafeTensorDType, shape As Integer(), rawBytes As Byte())
            Me.Name = name
            Me.DType = dtype
            Me.Shape = If(shape, New Integer() {})
            Me.RawBytes = If(rawBytes, New Byte() {})
        End Sub

        ''' <summary>参数名。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>元素类型。</summary>
        Public ReadOnly Property DType As SafeTensorDType

        ''' <summary>张量形状；空数组表示标量。</summary>
        Public ReadOnly Property Shape As Integer()

        ''' <summary>原始小端字节。</summary>
        Friend Property RawBytes As Byte()

        ''' <summary>字节数。</summary>
        Public ReadOnly Property ByteLength As Long
            Get
                Return CLng(RawBytes.Length)
            End Get
        End Property

        ''' <summary>元素个数。</summary>
        Public ReadOnly Property ElementCount As Integer
            Get
                If Shape.Length = 0 Then
                    Return 1
                End If

                Dim count As Long = 1

                For Each size As Integer In Shape
                    If size < 0 Then
                        Throw New InvalidDataException($"张量 '{Name}' 的形状包含负数：{size}")
                    End If

                    count *= size
                Next

                If count > Integer.MaxValue Then
                    Throw New InvalidDataException($"张量 '{Name}' 的元素个数超过数组上限：{count}")
                End If

                Return CInt(count)
            End Get
        End Property

        ''' <summary>
        ''' 返回以双精度表示的张量视图；F16/BF16 会在此被提升为双精度。
        ''' </summary>
        Public Function GetTensor() As Tensor
            If m_tensor Is Nothing Then
                Dim expected As Integer = ElementCount * SafeTensorTypes.ElementSize(DType)

                If RawBytes.Length <> expected Then
                    Throw New InvalidDataException(
                        $"张量 '{Name}' 的字节数不符：期望 {expected}，实际 {RawBytes.Length}")
                End If

                Dim values As Double() = PtDataType.Decode(RawBytes, 0, ElementCount, SafeTensorTypes.ToPtType(DType))
                m_tensor = Tensor.Wrap(values, Shape)
            End If

            Return m_tensor
        End Function

        ''' <summary>把当前张量视图重新编码回原始字节。</summary>
        Friend Sub UpdateRawFromTensor()
            If m_tensor Is Nothing Then
                Return
            End If

            RawBytes = PtDataType.Encode(m_tensor.Data, SafeTensorTypes.ToPtType(DType))
        End Sub

        ''' <summary>丢弃缓存的张量视图。</summary>
        Friend Sub ResetTensor()
            m_tensor = Nothing
        End Sub

    End Class

    ''' <summary>
    ''' 模型权重的内存集合：同一份数据同时支持原始字节和框架张量两种访问方式。
    ''' </summary>
    Public Class HuggingFaceWeightSet

        Private ReadOnly m_entries As New Dictionary(Of String, SafeTensorEntry)(StringComparer.Ordinal)

        ''' <summary>张量个数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return m_entries.Count
            End Get
        End Property

        ''' <summary>按序数排序的参数名。</summary>
        Public ReadOnly Property Names As String()
            Get
                Dim keys As String() = m_entries.Keys.ToArray()
                Call Array.Sort(keys, StringComparer.Ordinal)

                Return keys
            End Get
        End Property

        ''' <summary>是否包含指定参数。</summary>
        Public Function Contains(name As String) As Boolean
            Return m_entries.ContainsKey(name)
        End Function

        ''' <summary>尝试取出参数条目。</summary>
        Public Function TryGetEntry(name As String, ByRef entry As SafeTensorEntry) As Boolean
            Return m_entries.TryGetValue(name, entry)
        End Function

        ''' <summary>取出参数条目；不存在时抛 <see cref="KeyNotFoundException"/>。</summary>
        Public Function GetEntry(name As String) As SafeTensorEntry
            Dim entry As SafeTensorEntry = Nothing

            If Not m_entries.TryGetValue(name, entry) Then
                Throw New KeyNotFoundException($"权重文件中不存在参数 '{name}'")
            End If

            Return entry
        End Function

        ''' <summary>取出参数的原始字节。</summary>
        Public Function GetRawBytes(name As String) As Byte()
            Return GetEntry(name).RawBytes
        End Function

        ''' <summary>取出参数的双精度张量视图。</summary>
        Public Function GetTensor(name As String) As Tensor
            Return GetEntry(name).GetTensor()
        End Function

        ''' <summary>登记一个原始字节权重。</summary>
        Public Sub Add(name As String, rawBytes As Byte(), dtype As SafeTensorDType, ParamArray shape As Integer())
            If String.IsNullOrEmpty(name) Then
                Throw New ArgumentException("参数名不能为空", NameOf(name))
            End If

            If name = SafeTensorHeader.MetadataKey Then
                Throw New ArgumentException($"'{SafeTensorHeader.MetadataKey}' 是 safetensors 的保留键", NameOf(name))
            End If

            If rawBytes Is Nothing Then
                Throw New ArgumentNullException(NameOf(rawBytes))
            End If

            Dim entry As New SafeTensorEntry(name, dtype, shape, rawBytes)
            Dim expected As Long = CLng(entry.ElementCount) * SafeTensorTypes.ElementSize(dtype)

            If entry.ByteLength <> expected Then
                Throw New ArgumentException(
                    $"参数 '{name}' 的字节数不符：期望 {expected}，实际 {entry.ByteLength}", NameOf(rawBytes))
            End If

            m_entries(name) = entry
        End Sub

        ''' <summary>从框架张量登记一个权重，按指定 dtype 编码为原始字节。</summary>
        Public Sub Add(name As String, tensor As Tensor, dtype As SafeTensorDType)
            If tensor Is Nothing Then
                Throw New ArgumentNullException(NameOf(tensor))
            End If

            Dim raw As Byte() = PtDataType.Encode(tensor.Data, SafeTensorTypes.ToPtType(dtype))
            Call Add(name, raw, dtype, tensor.Shape)
        End Sub

        ''' <summary>从框架张量登记一个权重，默认按 F32 编码。</summary>
        Public Sub Add(name As String, tensor As Tensor)
            Call Add(name, tensor, SafeTensorDType.F32)
        End Sub

        ''' <summary>
        ''' 把通过 <see cref="GetTensor"/> 修改过的张量数据写回原始字节。
        ''' </summary>
        Public Sub UpdateFromTensor(name As String)
            Call GetEntry(name).UpdateRawFromTensor()
        End Sub

        ''' <summary>删除一个参数。</summary>
        Public Function Remove(name As String) As Boolean
            Return m_entries.Remove(name)
        End Function

        ''' <summary>合并另一个权重集合；同名参数以传入集合为准。</summary>
        Public Sub Merge(other As HuggingFaceWeightSet)
            If other Is Nothing Then
                Throw New ArgumentNullException(NameOf(other))
            End If

            For Each item As KeyValuePair(Of String, SafeTensorEntry) In other.m_entries
                m_entries(item.Key) = item.Value
            Next
        End Sub

        ''' <summary>构造与当前权重集合对应的 safetensors header（偏移连续、按元素大小降序排列）。</summary>
        Public Function ToHeader() As SafeTensorHeader
            Dim header As SafeTensorHeader = SafeTensorHeader.Empty()
            Dim entries As List(Of SafeTensorEntry) = m_entries.Values _
                .OrderByDescending(Function(e) SafeTensorTypes.ElementSize(e.DType)) _
                .ThenBy(Function(e) e.Name, StringComparer.Ordinal) _
                .ToList()
            Dim offset As Long = 0

            For Each entry As SafeTensorEntry In entries
                Dim info As New SafeTensorTensorInfo With {
                    .Name = entry.Name,
                    .DType = entry.DType,
                    .Shape = CType(entry.Shape.Clone(), Integer()),
                    .DataOffsets = New Long() {offset, offset + entry.ByteLength}
                }
                Call info.Validate()
                Call header.Tensors.Add(info.Name, info)
                offset += entry.ByteLength
            Next

            Return header
        End Function

        ''' <summary>按 header 中的顺序枚举条目，供写出器使用。</summary>
        Friend Iterator Function GetOrderedEntries() As IEnumerable(Of SafeTensorEntry)
            For Each entry As SafeTensorEntry In m_entries.Values _
                .OrderByDescending(Function(e) SafeTensorTypes.ElementSize(e.DType)) _
                .ThenBy(Function(e) e.Name, StringComparer.Ordinal)

                Yield entry
            Next
        End Function

    End Class

End Namespace
