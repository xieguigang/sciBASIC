' /********************************************************************************/
'  Offline demo: build a sharded safetensors model directory, open it through the
'  HuggingFaceModel facade, read metadata / weights / tensors, then copy it.
'
'  No network access is involved; everything is created under the temp folder.
' /********************************************************************************/

Imports System.IO
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Metadata
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Weights
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

''' <summary>
''' Creates a fixture model (config + sharded safetensors) and exercises the local loading path.
''' </summary>
Public Module LoadModelDemo

    Public Sub Main(args As String())
        Call DebugAudit.Reset()

        Dim root As String = Path.Combine(Path.GetTempPath(), "hf-local-" & Guid.NewGuid().ToString("N"))
        Dim copy As String = root & "-copy"

        Try
            Call Directory.CreateDirectory(root)
            Call BuildFixture(root)

            Dim model As HuggingFaceModel = HuggingFaceModel.FromDirectory(root)

            Call DebugAudit.AreEqual(WeightFormat.SafeTensors, model.Weights.Format, "权重格式应为 safetensors")
            Call DebugAudit.Test(model.Weights.HasIndex, "小分片上限应当产生 index.json")
            Call DebugAudit.AreEqual(3, model.Weights.WeightNames().Length, "参数个数")
            Call DebugAudit.AreEqual("bert", model.Metadata.Config.model_type, "config.json 读取")
            Call DebugAudit.AreEqual(8, model.Metadata.Config.hidden_size, "hidden_size 读取")

            ' 只读取一个参数，避免把整份权重解码进内存
            Dim subset As HuggingFaceWeightSet = model.LoadWeights({"encoder.bias"})
            Dim bias As Double() = subset.GetTensor("encoder.bias").Data

            Call DebugAudit.AreEqual(4, bias.Length, "bias 元素个数")
            Call DebugAudit.AreEqual(0.5R, bias(0), "bias 数值往返")

            ' 缺少 tokenizer.json 时门面给出明确异常
            Call DebugAudit.CheckThrows(Of FileNotFoundException)(
                Sub() model.LoadTokenizer(),
                "缺少 tokenizer.json 时应当抛出 FileNotFoundException")

            ' 复制到新目录：元数据 + 单文件权重（默认 5GB 分片上限）
            Call model.Save(copy, WeightFormat.SafeTensors, saveTokenizer:=False)

            Dim restored As HuggingFaceModel = HuggingFaceModel.FromDirectory(copy)

            Call DebugAudit.Test(Not restored.Weights.HasIndex, "单文件写出不应产生索引")
            Call DebugAudit.AreEqual(3, restored.Weights.WeightNames().Length, "复制后的参数个数")

            For Each name As String In model.Weights.WeightNames()
                Call DebugAudit.Test(
                    BytesEqual(model.LoadWeights({name}).GetRawBytes(name),
                               restored.LoadWeights({name}).GetRawBytes(name)),
                    $"'{name}' 的原始字节应当一致")
            Next

            ' 已知行为：Save 重新序列化强类型 DTO，config.json 中的未知字段会丢失
            Dim rawCopy As Dictionary(Of String, Object) = ModelMetadata.ReadRawConfig(copy)

            Call DebugAudit.Test(Not rawCopy.ContainsKey("future_field"),
                                 "Save 会丢弃 config.json 中 DTO 未覆盖的字段")

            Call DebugAudit.Mark("[local] model",
                                 $"{model.Weights.ShardFiles.Length} shard(s) -> 1 file, {restored.Weights.WeightNames().Length} tensors")
            Call Console.WriteLine("  [ok] local model load / save round-trip")

        Catch ex As Exception
            Call DebugAudit.Test(False, $"local model demo threw {ex.GetType().Name}: {ex.Message}")
            Call Console.WriteLine($"  [fail] {ex.Message}")
        Finally
            Call Delete(root)
            Call Delete(copy)
        End Try

        Dim report As String = Path.Combine(AppContext.BaseDirectory, "load-model-report.json")

        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Environment.ExitCode = If(DebugAudit.FailureCount = 0, 0, 1)
    End Sub

    ''' <summary>写入 config.json + 分片 safetensors（64 字节上限强制多分片）。</summary>
    Private Sub BuildFixture(root As String)
        Dim weights As New HuggingFaceWeightSet()
        Dim bias As Double() = Pattern(4, 2)

        ' bias 的第一个元素固定为 0.5，便于后面断言
        bias(0) = 0.5

        Call weights.Add("encoder.weight", New Tensor(Pattern(32, 1), 4, 8), SafeTensorDType.F32)
        Call weights.Add("encoder.bias", New Tensor(bias, 4), SafeTensorDType.F32)
        Call weights.Add("classifier.weight", New Tensor(Pattern(8, 3), 2, 4), SafeTensorDType.F16)

        Dim index As WeightIndex = WeightIndex.WriteShards(
            weights, root, "model.safetensors", "safetensors", maxShardSize:=64)

        Call DebugAudit.Test(index IsNot Nothing, "64 字节上限应当产生分片索引")
        Call DebugAudit.AreEqual(3, index.WeightMap.Count, "索引应当覆盖全部参数")

        Call File.WriteAllText(Path.Combine(root, "config.json"),
                               "{""model_type"":""bert"",""hidden_size"":8,""num_hidden_layers"":1,""future_field"":123}",
                               New UTF8Encoding(False))
        Call File.WriteAllText(Path.Combine(root, "generation_config.json"),
                               "{""do_sample"":true,""temperature"":0.8}",
                               New UTF8Encoding(False))
    End Sub

    ''' <summary>确定性序列，避免测试受随机数影响。</summary>
    Private Function Pattern(count As Integer, seedValue As Integer) As Double()
        Dim result(count - 1) As Double
        Dim state As Long = seedValue * 1103515245L + 12345L

        For i As Integer = 0 To count - 1
            state = (state * 1103515245L + 12345L) And &H7FFFFFFFL
            result(i) = (state Mod 2000L) / 1000.0 - 1.0
        Next

        Return result
    End Function

    Private Function BytesEqual(a As Byte(), b As Byte()) As Boolean
        If a Is Nothing OrElse b Is Nothing Then
            Return a Is b
        End If

        If a.Length <> b.Length Then
            Return False
        End If

        For i As Integer = 0 To a.Length - 1
            If a(i) <> b(i) Then
                Return False
            End If
        Next

        Return True
    End Function

    Private Sub Delete(folder As String)
        Try
            If Directory.Exists(folder) Then
                Call Directory.Delete(folder, recursive:=True)
            End If
        Catch
            ' 清理失败不影响审计结果
        End Try
    End Sub

End Module
