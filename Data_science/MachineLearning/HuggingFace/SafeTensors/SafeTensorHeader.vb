' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\SafeTensors\SafeTensorHeader.vb
' /********************************************************************************/

Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.ONNX.Proto
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports SafeTensorType = Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors.SafeTensorDType

Namespace SafeTensors

    ''' <summary>
    ''' safetensors 文件所支持的张量元素类型；数值取自 safetensors 规范 DType 枚举中本模块支持的子集。
    ''' </summary>
    Public Enum SafeTensorDType
        BOOL = 0
        U8 = 1
        I8 = 2
        I16 = 3
        F16 = 5
        BF16 = 6
        I32 = 7
        F32 = 9
        F64 = 10
        I64 = 11
    End Enum

    ''' <summary>
    ''' safetensors dtype 与框架内既有 dtype 表示之间的转换。
    ''' </summary>
    ''' <remarks>
    ''' PyTorch 侧的 <see cref="PtDataType"/> 已经实现了 F16/BF16 与双精度之间的所有转换，
    ''' 这里只负责枚举映射与元素大小，避免重复实现数值编解码。
    ''' </remarks>
    Public Module SafeTensorTypes

        ''' <summary>解析 safetensors header 中的 dtype 字符串（大小写敏感）。</summary>
        Public Function Parse(name As String) As SafeTensorDType
            Select Case name
                Case "BOOL" : Return SafeTensorDType.BOOL
                Case "U8" : Return SafeTensorDType.U8
                Case "I8" : Return SafeTensorDType.I8
                Case "I16" : Return SafeTensorDType.I16
                Case "I32" : Return SafeTensorDType.I32
                Case "I64" : Return SafeTensorDType.I64
                Case "F16" : Return SafeTensorDType.F16
                Case "F32" : Return SafeTensorDType.F32
                Case "F64" : Return SafeTensorDType.F64
                Case "BF16" : Return SafeTensorDType.BF16
                Case Else
                    Throw New InvalidDataException($"不支持的 safetensors dtype：'{name}'")
            End Select
        End Function

        ''' <summary>返回 header 中使用的 dtype 名称。</summary>
        Public Function Name(dtype As SafeTensorDType) As String
            Select Case dtype
                Case SafeTensorDType.BOOL : Return "BOOL"
                Case SafeTensorDType.U8 : Return "U8"
                Case SafeTensorDType.I8 : Return "I8"
                Case SafeTensorDType.I16 : Return "I16"
                Case SafeTensorDType.I32 : Return "I32"
                Case SafeTensorDType.I64 : Return "I64"
                Case SafeTensorDType.F16 : Return "F16"
                Case SafeTensorDType.F32 : Return "F32"
                Case SafeTensorDType.F64 : Return "F64"
                Case SafeTensorDType.BF16 : Return "BF16"
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(dtype), dtype, "未知的 safetensors dtype")
            End Select
        End Function

        ''' <summary>单个元素的字节数。</summary>
        Public Function ElementSize(dtype As SafeTensorDType) As Integer
            Select Case dtype
                Case SafeTensorDType.BOOL, SafeTensorDType.U8, SafeTensorDType.I8
                    Return 1
                Case SafeTensorDType.I16, SafeTensorDType.F16, SafeTensorDType.BF16
                    Return 2
                Case SafeTensorDType.I32, SafeTensorDType.F32
                    Return 4
                Case SafeTensorDType.I64, SafeTensorDType.F64
                    Return 8
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(dtype), dtype, "未知的 safetensors dtype")
            End Select
        End Function

        ''' <summary>映射到 PyTorch dtype（复用其 Decode/Encode 实现）。</summary>
        Public Function ToPtType(dtype As SafeTensorDType) As PtElementType
            Select Case dtype
                Case SafeTensorDType.BOOL : Return PtElementType.[Bool]
                Case SafeTensorDType.U8 : Return PtElementType.UInt8
                Case SafeTensorDType.I8 : Return PtElementType.Int8
                Case SafeTensorDType.I16 : Return PtElementType.Int16
                Case SafeTensorDType.I32 : Return PtElementType.Int32
                Case SafeTensorDType.I64 : Return PtElementType.Int64
                Case SafeTensorDType.F16 : Return PtElementType.Float16
                Case SafeTensorDType.F32 : Return PtElementType.Float32
                Case SafeTensorDType.F64 : Return PtElementType.Float64
                Case SafeTensorDType.BF16 : Return PtElementType.BFloat16
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(dtype), dtype, "未知的 safetensors dtype")
            End Select
        End Function

        ''' <summary>从 PyTorch dtype 反向映射；不在 safetensors 中的类型抛异常。</summary>
        Public Function FromPtType(type As PtElementType) As SafeTensorDType
            Select Case type
                Case PtElementType.[Bool] : Return SafeTensorDType.BOOL
                Case PtElementType.UInt8 : Return SafeTensorDType.U8
                Case PtElementType.Int8 : Return SafeTensorDType.I8
                Case PtElementType.Int16 : Return SafeTensorDType.I16
                Case PtElementType.Int32 : Return SafeTensorDType.I32
                Case PtElementType.Int64 : Return SafeTensorDType.I64
                Case PtElementType.Float16 : Return SafeTensorDType.F16
                Case PtElementType.Float32 : Return SafeTensorDType.F32
                Case PtElementType.Float64 : Return SafeTensorDType.F64
                Case PtElementType.BFloat16 : Return SafeTensorDType.BF16
                Case Else
                    Throw New NotSupportedException($"该 PyTorch 元素类型没有对应的 safetensors dtype：{type}")
            End Select
        End Function

        ''' <summary>映射到 ONNX TensorProto 的 dtype。</summary>
        Public Function ToOnnxType(dtype As SafeTensorDType) As TensorDataType
            Select Case dtype
                Case SafeTensorDType.BOOL : Return TensorDataType.Bool
                Case SafeTensorDType.U8 : Return TensorDataType.UInt8
                Case SafeTensorDType.I8 : Return TensorDataType.Int8
                Case SafeTensorDType.I16 : Return TensorDataType.Int16
                Case SafeTensorDType.I32 : Return TensorDataType.Int32
                Case SafeTensorDType.I64 : Return TensorDataType.Int64
                Case SafeTensorDType.F16 : Return TensorDataType.Float16
                Case SafeTensorDType.F32 : Return TensorDataType.Float
                Case SafeTensorDType.F64 : Return TensorDataType.Float64
                Case SafeTensorDType.BF16 : Return TensorDataType.BFloat16
                Case Else
                    Throw New ArgumentOutOfRangeException(NameOf(dtype), dtype, "未知的 safetensors dtype")
            End Select
        End Function

        ''' <summary>从 ONNX dtype 反向映射；UInt16/Complex 等 safetensors 不支持的类型抛异常。</summary>
        Public Function FromOnnxType(type As TensorDataType) As SafeTensorDType
            Select Case type
                Case TensorDataType.Bool : Return SafeTensorDType.BOOL
                Case TensorDataType.UInt8 : Return SafeTensorDType.U8
                Case TensorDataType.Int8 : Return SafeTensorDType.I8
                Case TensorDataType.Int16 : Return SafeTensorDType.I16
                Case TensorDataType.Int32 : Return SafeTensorDType.I32
                Case TensorDataType.Int64 : Return SafeTensorDType.I64
                Case TensorDataType.Float16 : Return SafeTensorDType.F16
                Case TensorDataType.Float : Return SafeTensorDType.F32
                Case TensorDataType.Float64 : Return SafeTensorDType.F64
                Case TensorDataType.BFloat16 : Return SafeTensorDType.BF16
                Case Else
                    Throw New NotSupportedException($"该 ONNX 元素类型没有对应的 safetensors dtype：{type}")
            End Select
        End Function

    End Module

    ''' <summary>
    ''' safetensors header 中一个张量的元信息。
    ''' </summary>
    Public NotInheritable Class SafeTensorTensorInfo

        ''' <summary>参数名（对应权重字典的 key）。</summary>
        Public Property Name As String

        ''' <summary>元素类型。</summary>
        Public Property DType As SafeTensorType

        ''' <summary>张量形状；空数组表示标量。</summary>
        Public Property Shape As Integer()

        ''' <summary>相对数据区起始位置的 [开始, 结束) 字节偏移。</summary>
        Public Property DataOffsets As Long()

        ''' <summary>按形状计算的元素个数（标量按 1 个计算）。</summary>
        Public ReadOnly Property ElementCount As Long
            Get
                If Shape Is Nothing OrElse Shape.Length = 0 Then
                    Return 1
                End If

                Dim count As Long = 1

                For Each size As Integer In Shape
                    If size < 0 Then
                        Throw New InvalidDataException($"张量 '{Name}' 的形状包含负数：{size}")
                    End If

                    count *= size
                Next

                Return count
            End Get
        End Property

        ''' <summary>元素的字节数。</summary>
        Public ReadOnly Property ElementSize As Integer
            Get
                Return SafeTensorTypes.ElementSize(DType)
            End Get
        End Property

        ''' <summary>按 dtype 和形状推导出的字节数。</summary>
        Public ReadOnly Property ByteLength As Long
            Get
                Return ElementCount * CLng(ElementSize)
            End Get
        End Property

        ''' <summary>执行自洽性校验。</summary>
        Public Sub Validate()
            If String.IsNullOrEmpty(Name) Then
                Throw New InvalidDataException("safetensors header 中存在空的参数名")
            End If

            If Shape Is Nothing Then
                Throw New InvalidDataException($"张量 '{Name}' 缺少 shape 字段")
            End If

            If DataOffsets Is Nothing OrElse DataOffsets.Length <> 2 Then
                Throw New InvalidDataException($"张量 '{Name}' 的 data_offsets 必须是两个整数")
            End If

            Dim start As Long = DataOffsets(0)
            Dim finish As Long = DataOffsets(1)

            If start < 0 OrElse finish < start Then
                Throw New InvalidDataException($"张量 '{Name}' 的 data_offsets 非法：[{start}, {finish}]")
            End If

            Dim alignment As Integer = ElementSize

            If start Mod alignment <> 0 OrElse finish Mod alignment <> 0 Then
                Throw New InvalidDataException(
                    $"张量 '{Name}' 的 data_offsets 未按元素大小（{alignment} 字节）对齐：[{start}, {finish}]")
            End If

            If finish - start <> ByteLength Then
                Throw New InvalidDataException(
                    $"张量 '{Name}' 的字节数与 dtype/shape 不符：data_offsets 声明 {finish - start} 字节，" &
                    $"实际应为 {ByteLength} 字节（dtype={SafeTensorTypes.Name(DType)}, shape=[{String.Join(", ", Shape)}])")
            End If
        End Sub

    End Class

    ''' <summary>
    ''' safetensors 文件的 JSON header 对象视图。
    ''' </summary>
    Public NotInheritable Class SafeTensorHeader

        ''' <summary>header 中的特殊键，用于存放格式标记等元数据。</summary>
        Public Const MetadataKey As String = "__metadata__"

        ''' <summary>生成器的元信息（例如 <c>format = pt</c>）。</summary>
        Public ReadOnly Property Metadata As New Dictionary(Of String, String)(StringComparer.Ordinal)

        ''' <summary>参数名到张量元信息的映射。</summary>
        Public ReadOnly Property Tensors As New Dictionary(Of String, SafeTensorTensorInfo)(StringComparer.Ordinal)

        ''' <summary>创建一个空 header。</summary>
        Public Shared Function Empty() As SafeTensorHeader
            Return New SafeTensorHeader()
        End Function

        ''' <summary>
        ''' 解析 header JSON 文本；结构非法时抛 <see cref="InvalidDataException"/>。
        ''' </summary>
        Public Shared Function Parse(json As String) As SafeTensorHeader
            If String.IsNullOrWhiteSpace(json) Then
                Throw New InvalidDataException("safetensors header 为空")
            End If

            Dim header As New SafeTensorHeader()
            Dim document As JsonDocument

            Try
                document = JsonDocument.Parse(json)
            Catch ex As JsonException
                Throw New InvalidDataException($"safetensors header 不是合法的 JSON：{ex.Message}", ex)
            End Try

            Using document
                If document.RootElement.ValueKind <> JsonValueKind.Object Then
                    Throw New InvalidDataException("safetensors header 的根节点必须是 JSON 对象")
                End If

                For Each prop As JsonProperty In document.RootElement.EnumerateObject()
                    Dim name As String = prop.Name

                    If name = MetadataKey Then
                        Call ReadMetadata(prop.Value, header.Metadata)
                    Else
                        Call header.Tensors.Add(name, ReadTensor(name, prop.Value))
                    End If
                Next
            End Using

            Return header
        End Function

        Private Shared Sub ReadMetadata(element As JsonElement, target As Dictionary(Of String, String))
            If element.ValueKind <> JsonValueKind.Object Then
                Throw New InvalidDataException($"'{MetadataKey}' 必须是 JSON 对象")
            End If

            For Each prop As JsonProperty In element.EnumerateObject()
                If prop.Value.ValueKind <> JsonValueKind.String Then
                    Throw New InvalidDataException($"元数据 '{prop.Name}' 的值必须是字符串")
                End If

                target(prop.Name) = prop.Value.GetString()
            Next
        End Sub

        Private Shared Function ReadTensor(name As String, element As JsonElement) As SafeTensorTensorInfo
            If element.ValueKind <> JsonValueKind.Object Then
                Throw New InvalidDataException($"张量 '{name}' 的描述必须是 JSON 对象")
            End If

            Dim dtypeElement As JsonElement
            Dim shapeElement As JsonElement
            Dim offsetsElement As JsonElement

            If Not element.TryGetProperty("dtype", dtypeElement) OrElse dtypeElement.ValueKind <> JsonValueKind.String Then
                Throw New InvalidDataException($"张量 '{name}' 缺少合法的 dtype 字段")
            End If

            If Not element.TryGetProperty("shape", shapeElement) OrElse shapeElement.ValueKind <> JsonValueKind.Array Then
                Throw New InvalidDataException($"张量 '{name}' 缺少合法的 shape 字段")
            End If

            If Not element.TryGetProperty("data_offsets", offsetsElement) OrElse offsetsElement.ValueKind <> JsonValueKind.Array Then
                Throw New InvalidDataException($"张量 '{name}' 缺少合法的 data_offsets 字段")
            End If

            Dim shape As New List(Of Integer)()

            For Each size As JsonElement In shapeElement.EnumerateArray()
                Dim dimension As Integer

                If size.ValueKind <> JsonValueKind.Number OrElse Not size.TryGetInt32(dimension) Then
                    Throw New InvalidDataException($"张量 '{name}' 的 shape 包含非法数值")
                End If

                shape.Add(dimension)
            Next

            Dim offsets As New List(Of Long)()

            For Each offset As JsonElement In offsetsElement.EnumerateArray()
                Dim value As Long

                If offset.ValueKind <> JsonValueKind.Number OrElse Not offset.TryGetInt64(value) Then
                    Throw New InvalidDataException($"张量 '{name}' 的 data_offsets 包含非法数值")
                End If

                offsets.Add(value)
            Next

            Dim info As New SafeTensorTensorInfo With {
                .Name = name,
                .DType = SafeTensorTypes.Parse(dtypeElement.GetString()),
                .Shape = shape.ToArray(),
                .DataOffsets = offsets.ToArray()
            }
            Call info.Validate()

            Return info
        End Function

        ''' <summary>序列化为 header JSON 文本。</summary>
        Public Function ToJson() As String
            Dim sb As New StringBuilder()

            Call sb.Append("{")

            If Metadata.Count > 0 Then
                Call sb.Append(JsonSerializer.Serialize(MetadataKey)).Append(":{")

                Dim first As Boolean = True

                For Each item As KeyValuePair(Of String, String) In Metadata
                    If Not first Then
                        Call sb.Append(",")
                    End If

                    first = False
                    Call sb.Append(JsonSerializer.Serialize(item.Key)).Append(":").Append(JsonSerializer.Serialize(If(item.Value, "")))
                Next

                Call sb.Append("},")
            End If

            Dim names As String() = Tensors.Keys.ToArray()
            Array.Sort(names, StringComparer.Ordinal)

            For i As Integer = 0 To names.Length - 1
                Dim info As SafeTensorTensorInfo = Tensors(names(i))

                If i > 0 Then
                    Call sb.Append(",")
                End If

                Call sb.Append(JsonSerializer.Serialize(info.Name)).Append(":{")
                Call sb.Append("""dtype"":").Append(JsonSerializer.Serialize(SafeTensorTypes.Name(info.DType))).Append(",")
                Call sb.Append("""shape"":[")

                For j As Integer = 0 To info.Shape.Length - 1
                    If j > 0 Then
                        Call sb.Append(",")
                    End If

                    Call sb.Append(info.Shape(j).ToString(Globalization.CultureInfo.InvariantCulture))
                Next

                Call sb.Append("],""data_offsets"":[")
                Call sb.Append(info.DataOffsets(0).ToString(Globalization.CultureInfo.InvariantCulture)).Append(",")
                Call sb.Append(info.DataOffsets(1).ToString(Globalization.CultureInfo.InvariantCulture)).Append("]}")
            Next

            Call sb.Append("}")

            Return sb.ToString()
        End Function

        ''' <summary>校验所有张量的偏移都在数据区范围内且不互相重叠。</summary>
        Public Sub ValidateDataLength(dataLength As Long)
            If dataLength < 0 Then
                Throw New InvalidDataException("safetensors 文件长度小于 header 声明的长度")
            End If

            Dim infos As List(Of SafeTensorTensorInfo) = Tensors.Values.OrderBy(Function(t) t.DataOffsets(0)).ToList()
            Dim previousEnd As Long = 0

            For Each info As SafeTensorTensorInfo In infos
                If info.DataOffsets(0) <> previousEnd Then
                    Throw New InvalidDataException(
                        $"张量 '{info.Name}' 的数据区未紧邻前一张量（期望偏移 {previousEnd}，实际 {info.DataOffsets(0)}）；" &
                        "safetensors 数据区不允许空洞")
                End If

                If info.DataOffsets(1) > dataLength Then
                    Throw New InvalidDataException(
                        $"张量 '{info.Name}' 的数据超出文件范围：结束偏移 {info.DataOffsets(1)}，数据区长度 {dataLength}")
                End If

                previousEnd = info.DataOffsets(1)
            Next
        End Sub

    End Class

End Namespace
