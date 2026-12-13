' /********************************************************************************/
'  Format conversion demo: in-memory weights -> legacy .bin -> sharded safetensors
'  -> sharded .bin -> ONNX initializers, verifying every hop byte-for-byte.
'
'  Offline only; all files are created under the temp folder and deleted afterwards.
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Weights
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

''' <summary>
''' Converts the same weight set through every writer the project supports.
''' </summary>
Public Module ConvertWeightsDemo

    Public Sub Main(args As String())
        Call DebugAudit.Reset()

        Dim root As String = Path.Combine(Path.GetTempPath(), "hf-convert-" & Guid.NewGuid().ToString("N"))

        Try
            Call Directory.CreateDirectory(root)

            Dim weights As New HuggingFaceWeightSet()

            Call weights.Add("linear.weight", New Tensor(Pattern(8, 1), 2, 4), SafeTensorDType.F32)
            Call weights.Add("linear.bias", New Tensor(Pattern(2, 2), 2), SafeTensorDType.F32)
            Call weights.Add("norm.gain", New Tensor(Pattern(3, 3), 3), SafeTensorDType.F32)

            ' 1) 单文件 legacy .bin
            Dim binFile As String = Path.Combine(root, "pytorch_model.bin")

            Call PytorchWeightAdapter.Save(binFile, weights)

            Dim fromBin As HuggingFaceWeightSet = PytorchWeightAdapter.Load(binFile)

            Call DebugAudit.AreEqual(weights.Count, fromBin.Count, ".bin 往返参数个数")
            Call CheckAllBytes(weights, fromBin, ".bin")

            ' 2) 转成多分片 safetensors（32 字节上限强制分片）
            Dim safeDir As String = Path.Combine(root, "safetensors")

            Call ModelWeightStore.SaveWeights(fromBin, safeDir, WeightFormat.SafeTensors, maxShardSize:=32)

            Dim safeStore As ModelWeightStore = ModelWeightStore.Open(safeDir)

            Call DebugAudit.AreEqual(WeightFormat.SafeTensors, safeStore.Format, "写出后识别为 safetensors")
            Call DebugAudit.Test(safeStore.HasIndex, "小分片上限应当写出 index.json")
            Call DebugAudit.AreEqual(3, safeStore.WeightNames().Length, "分片索引覆盖全部参数")

            Dim fromSafe As HuggingFaceWeightSet = safeStore.LoadWeights()

            Call CheckAllBytes(weights, fromSafe, "safetensors")

            ' 3) 再转成多分片 .bin
            Dim binDir As String = Path.Combine(root, "pytorch")

            Call ModelWeightStore.SaveWeights(fromSafe, binDir, WeightFormat.PyTorch, maxShardSize:=32)

            Dim binStore As ModelWeightStore = ModelWeightStore.Open(binDir)

            Call DebugAudit.AreEqual(WeightFormat.PyTorch, binStore.Format, "写出后识别为 pytorch_model.bin")
            Call DebugAudit.Test(binStore.HasIndex, ".bin 分片应当写出索引")
            Call CheckAllBytes(weights, binStore.LoadWeights(), ".bin 分片")

            ' 4) 导出为 ONNX initializer（文件不存在时创建最小模型）
            Dim onnxFile As String = Path.Combine(root, "model.onnx")

            Call OnnxWeightAdapter.Save(onnxFile, weights)

            Dim fromOnnx As HuggingFaceWeightSet = OnnxWeightAdapter.Load(onnxFile)

            Call DebugAudit.AreEqual(weights.Count, fromOnnx.Count, "ONNX initializer 个数")
            Call CheckAllBytes(weights, fromOnnx, "onnx")

            Call DebugAudit.Mark("[convert] formats",
                                 $"{safeStore.ShardFiles.Length} safetensors shard(s), {binStore.ShardFiles.Length} bin shard(s)")
            Call Console.WriteLine("  [ok] bin -> safetensors -> bin -> onnx")

        Catch ex As Exception
            Call DebugAudit.Test(False, $"conversion demo threw {ex.GetType().Name}: {ex.Message}")
            Call Console.WriteLine($"  [fail] {ex.Message}")
        Finally
            Try
                If Directory.Exists(root) Then
                    Call Directory.Delete(root, recursive:=True)
                End If
            Catch
                ' 清理失败不影响审计结果
            End Try
        End Try

        Dim report As String = Path.Combine(AppContext.BaseDirectory, "convert-weights-report.json")

        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Environment.ExitCode = If(DebugAudit.FailureCount = 0, 0, 1)
    End Sub

    Private Sub CheckAllBytes(expected As HuggingFaceWeightSet, actual As HuggingFaceWeightSet, label As String)
        Call DebugAudit.AreEqual(expected.Count, actual.Count, $"{label} 参数个数")

        For Each name As String In expected.Names
            Call DebugAudit.Test(BytesEqual(expected.GetRawBytes(name), actual.GetRawBytes(name)),
                                 $"{label}: '{name}' 原始字节一致")
        Next
    End Sub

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

    Private Function Pattern(count As Integer, seedValue As Integer) As Double()
        Dim result(count - 1) As Double
        Dim state As Long = seedValue * 1103515245L + 12345L

        For i As Integer = 0 To count - 1
            state = (state * 1103515245L + 12345L) And &H7FFFFFFFL
            result(i) = (state Mod 2000L) / 1000.0 - 1.0
        Next

        Return result
    End Function

End Module
