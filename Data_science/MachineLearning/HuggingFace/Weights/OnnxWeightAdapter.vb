' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\Weights\OnnxWeightAdapter.vb
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.ONNX
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.ONNX.Proto
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT

Namespace Weights

    ''' <summary>
    ''' ONNX 模型 initializer 与本模块统一权重集合之间的适配器。
    ''' </summary>
    ''' <remarks>
    ''' 直接使用 <see cref="TensorProto"/> 而不是 <c>OnnxTensor</c>：后者会把所有 dtype 提升为双精度，
    ''' 且不支持 F16/BF16 的 raw 解码。这里保留原始字节与 dtype，写回时不改变精度语义。
    ''' 外部数据（<see cref="DataLocation.External"/>）暂不支持，会抛出明确异常。
    ''' </remarks>
    Public Module OnnxWeightAdapter

        ''' <summary>读取 <c>.onnx</c> 文件中的全部 initializer。</summary>
        Public Function Load(path As String) As HuggingFaceWeightSet
            Return FromModel(OnnxModel.Load(path))
        End Function

        ''' <summary>从流读取 ONNX 模型权重。</summary>
        Public Function Load(stream As Stream, Optional leaveOpen As Boolean = True) As HuggingFaceWeightSet
            Return FromModel(OnnxModel.FromStream(stream, leaveOpen))
        End Function

        ''' <summary>从已加载的 ONNX 模型提取 initializer。</summary>
        Public Function FromModel(model As OnnxModel) As HuggingFaceWeightSet
            If model Is Nothing Then
                Throw New ArgumentNullException(NameOf(model))
            End If

            Dim weights As New HuggingFaceWeightSet()

            If model.Graph Is Nothing OrElse model.Graph.Initializer Is Nothing Then
                Return weights
            End If

            For Each proto As TensorProto In model.Graph.Initializer
                If proto Is Nothing OrElse String.IsNullOrEmpty(proto.Name) Then
                    Continue For
                End If

                If proto.DataLocation = DataLocation.External Then
                    Throw New NotSupportedException(
                        $"ONNX 初始化器 '{proto.Name}' 使用外部数据，当前适配器不支持 ExternalData")
                End If

                Dim dtype As SafeTensorDType = SafeTensorTypes.FromOnnxType(proto.DataType)
                Dim shape As Integer() = proto.GetShape()
                Dim count As Long = proto.ElementCount

                If count < 0 Then
                    Throw New InvalidDataException($"ONNX 初始化器 '{proto.Name}' 的形状包含未知维度")
                End If

                Dim raw As Byte()

                If proto.RawData IsNot Nothing AndAlso proto.RawData.Length > 0 Then
                    raw = proto.RawData
                Else
                    Dim values As Double() = DecodeTyped(proto, count)
                    raw = PtDataType.Encode(values, SafeTensorTypes.ToPtType(dtype))
                End If

                Call weights.Add(proto.Name, raw, dtype, shape)
            Next

            Return weights
        End Function

        ''' <summary>
        ''' 把权重写回已有的 ONNX 模型；文件不存在时创建一个仅含 initializer 的最小模型。
        ''' </summary>
        Public Sub Save(path As String, weights As HuggingFaceWeightSet)
            If String.IsNullOrEmpty(path) Then
                Throw New ArgumentException("ONNX 文件路径不能为空", NameOf(path))
            End If

            If weights Is Nothing Then
                Throw New ArgumentNullException(NameOf(weights))
            End If

            Dim model As OnnxModel

            If File.Exists(path) Then
                model = OnnxModel.Load(path)
            Else
                Dim proto As New ModelProto With {
                    .IrVersion = 8,
                    .Graph = New GraphProto With {.Name = "huggingface"}
                }
                Call proto.OpsetImport.Add(New OperatorSetIdProto With {.Domain = "", .Version = 13})
                model = New OnnxModel(proto)
            End If

            If model.Graph Is Nothing Then
                model.Proto.Graph = New GraphProto With {.Name = "huggingface"}
            End If

            For Each name As String In weights.Names
                Dim entry As SafeTensorEntry = weights.GetEntry(name)
                Dim existing As TensorProto = model.Graph.GetInitializer(name)

                If existing IsNot Nothing Then
                    Call model.Graph.Initializer.Remove(existing)
                End If

                Call model.Graph.Initializer.Add(New TensorProto With {
                    .Name = name,
                    .DataType = SafeTensorTypes.ToOnnxType(entry.DType),
                    .Dims = entry.Shape.Select(Function(s) CLng(s)).ToList(),
                    .RawData = entry.RawBytes,
                    .DataLocation = DataLocation.Embedded
                })
            Next

            Call model.Save(path)
        End Sub

        Private Function DecodeTyped(proto As TensorProto, count As Long) As Double()
            If count > Integer.MaxValue Then
                Throw New InvalidDataException($"ONNX 初始化器 '{proto.Name}' 超出数组上限：{count}")
            End If

            Dim n As Integer = CInt(count)

            If proto.FloatData IsNot Nothing AndAlso proto.FloatData.Count > 0 Then
                Return proto.FloatData.Select(Function(v) CDbl(v)).ToArray()
            End If

            If proto.DoubleData IsNot Nothing AndAlso proto.DoubleData.Count > 0 Then
                Return proto.DoubleData.ToArray()
            End If

            If proto.Int32Data IsNot Nothing AndAlso proto.Int32Data.Count > 0 Then
                Return proto.Int32Data.Select(Function(v) CDbl(v)).ToArray()
            End If

            If proto.Int64Data IsNot Nothing AndAlso proto.Int64Data.Count > 0 Then
                Return proto.Int64Data.Select(Function(v) CDbl(v)).ToArray()
            End If

            If proto.UInt64Data IsNot Nothing AndAlso proto.UInt64Data.Count > 0 Then
                Return proto.UInt64Data.Select(Function(v) CDbl(v)).ToArray()
            End If

            If n = 0 Then
                Return New Double() {}
            End If

            Throw New InvalidDataException(
                $"ONNX 初始化器 '{proto.Name}' 既没有 RawData，也没有任何 typed data 字段")
        End Function

    End Module

End Namespace
