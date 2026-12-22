Imports System.IO
Imports SysIO = System.IO
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.NLP.GPT.Gpt2
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.Weights
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Module Gpt2HuggingFaceAudit

    Public Sub Run(root As String)
        Call DebugAudit.Mark("gpt2 HuggingFace safetensors/config import")

        Dim config = TestSupport.NewGpt2Config(16)
        Dim model As New Gpt2Model(config, weightDecay:=0.01, seed:=41)
        Dim ids(0, 3) As Integer
        ids(0, 0) = 1 : ids(0, 1) = 2 : ids(0, 2) = 3 : ids(0, 3) = 4

        Dim expectedLogits = model.Forward(ids, isTraining:=False).Data.ToArray()

        Dim hfDir = SysIO.Path.Combine(root, "gpt2-hf-" & Guid.NewGuid().ToString("N"))
        Call SysIO.Directory.CreateDirectory(hfDir)
        Call SysIO.File.WriteAllText(SysIO.Path.Combine(hfDir, "config.json"), config.ToHuggingFaceJson())

        Dim weights As New HuggingFaceWeightSet()

        For Each entry In model.Parameters.Entries
            weights.Add(entry.Name, entry.Value)
        Next

        Dim wte = model.Parameters.Find("transformer.wte.weight").Value
        weights.Add("lm_head.weight", wte)

        Call ModelWeightStore.SaveWeights(weights, hfDir)

        Call DebugAudit.Test(SysIO.Directory.GetFiles(hfDir, "*.safetensors").Length > 0, "写出 safetensors 权重文件")

        Dim loaded = Gpt2Model.LoadHuggingFace(hfDir, seed:=0)
        Dim loadedLogits = loaded.Forward(ids, isTraining:=False).Data.ToArray()
        Dim logitsDiff = MaxAbsDiff(expectedLogits, loadedLogits)

        Call DebugAudit.AreEqual(config.VocabSize, loaded.Config.VocabSize, "HF config 恢复 VocabSize")
        Call DebugAudit.AreEqual(config.EmbeddingSize, loaded.Config.EmbeddingSize, "HF config 恢复 EmbeddingSize")
        Call DebugAudit.AreEqual(config.NumLayers, loaded.Config.NumLayers, "HF config 恢复 NumLayers")
        Call DebugAudit.AreEqual(config.NumHeads, loaded.Config.NumHeads, "HF config 恢复 NumHeads")
        Call DebugAudit.AreEqual(config.EffectiveFeedForwardSize, loaded.Config.EffectiveFeedForwardSize, "HF config 恢复 FFN 宽度")
        Call DebugAudit.AreEqual(model.TotalParameters, loaded.TotalParameters, "HF 权重导入后参数量一致")
        Call DebugAudit.Mark("gpt2.hf.max_abs_logit_diff", logitsDiff)
        Call DebugAudit.Test(logitsDiff <= 0.0001, $"HF safetensors 权重导入后 logits 与原始双精度模型一致（max diff={logitsDiff:G3}）")

        ' 不带 transformer. 前缀的参数名也应被接受。
        Dim prefixlessDir = SysIO.Path.Combine(root, "gpt2-hf-prefixless-" & Guid.NewGuid().ToString("N"))
        Call SysIO.Directory.CreateDirectory(prefixlessDir)
        Call SysIO.File.WriteAllText(SysIO.Path.Combine(prefixlessDir, "config.json"), config.ToHuggingFaceJson())

        Dim prefixless As New HuggingFaceWeightSet()

        For Each entry In model.Parameters.Entries
            Dim name = entry.Name

            If name.StartsWith("transformer.", StringComparison.Ordinal) Then
                name = name.Substring("transformer.".Length)
            End If

            prefixless.Add(name, entry.Value)
        Next

        prefixless.Add("lm_head.weight", wte)
        Call ModelWeightStore.SaveWeights(prefixless, prefixlessDir)

        Dim loadedPrefixless = Gpt2Model.LoadHuggingFace(prefixlessDir, seed:=0)
        Dim prefixlessLogits = loadedPrefixless.Forward(ids, isTraining:=False).Data.ToArray()
        Dim prefixlessDiff = MaxAbsDiff(expectedLogits, prefixlessLogits)

        Call DebugAudit.Test(prefixlessDiff <= 0.0001, $"不带 transformer. 前缀的 HF 权重同样可以导入（max diff={prefixlessDiff:G3}）")

        ' lm_head 与 wte 不共享权重时必须拒绝，避免静默输出错误结果。
        weights.Add("lm_head.weight", New Tensor(16, 16))
        Dim untiedModel As New Gpt2Model(config, weightDecay:=0.01, seed:=0)
        Call TestSupport.ExpectThrows(Of NotSupportedException)(
            Sub() untiedModel.LoadHuggingFaceWeights(weights),
            "未共享权重的 lm_head.weight 被拒绝"
        )

        ' 缺少任一模型参数都必须拒绝。
        Dim modified As New HuggingFaceWeightSet()

        For Each name As String In weights.Names
            If name <> "transformer.h.1.mlp.c_proj.bias" Then
                modified.Add(name, weights.GetTensor(name))
            End If
        Next

        Dim missingModel As New Gpt2Model(config, weightDecay:=0.01, seed:=0)
        Call TestSupport.ExpectThrows(Of InvalidDataException)(
            Sub() missingModel.LoadHuggingFaceWeights(modified),
            "缺少模型参数的 HF 权重集合被拒绝"
        )

        Dim missingDir = SysIO.Path.Combine(root, "gpt2-hf-missing-" & Guid.NewGuid().ToString("N"))
        Call SysIO.Directory.CreateDirectory(missingDir)
        Call TestSupport.ExpectThrows(Of FileNotFoundException)(
            Sub() Gpt2Model.LoadHuggingFace(missingDir),
            "缺少 config.json 的 GPT-2 目录被拒绝"
        )
    End Sub

    Private Function MaxAbsDiff(a As Double(), b As Double()) As Double
        If a.Length <> b.Length Then Return Double.PositiveInfinity

        Dim result As Double = 0.0

        For i As Integer = 0 To a.Length - 1
            result = std.Max(result, std.Abs(a(i) - b(i)))
        Next

        Return result
    End Function

End Module
