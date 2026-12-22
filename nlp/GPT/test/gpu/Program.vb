Imports System.IO
Imports SysIO = System.IO
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Computing.ILCuda.GPUTensor
Imports Microsoft.VisualBasic.Data.NLP.GPT
Imports Microsoft.VisualBasic.Data.NLP.GPT.Corpus
Imports Microsoft.VisualBasic.Data.NLP.GPT.Generation
Imports Microsoft.VisualBasic.Data.NLP.GPT.Gpt2
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer

''' <summary>
''' 可选的 CUDA 审计入口：只在独立 x64 进程内注册 CudaTensor，比较 CPU/GPU
''' 前向、评估、贪心生成与单步训练，并用设备常驻统计确认没有静默回退。
''' </summary>
Module Program

    Private Const ReportName As String = "gpt-gpu-audit-report.json"
    Private Const NumericTolerance As Double = 0.001

    Function Main() As Integer
        Dim report = SysIO.Path.Combine(AppContext.BaseDirectory, ReportName)
        Dim root = SysIO.Path.Combine(AppContext.BaseDirectory, "gpt-gpu-audit-" & Guid.NewGuid().ToString("N"))
        Dim registered As Boolean = False
        Dim oldMinGpu = CudaTensor.MinGpuElements
        Dim oldMinGemm = CudaTensor.MinGemmElements

        Call DebugAudit.Reset()
        DebugAudit.MaxEvents = 4096
        Call DebugAudit.Mark("gpt gpu audit started")

        Try
            Call SysIO.Directory.CreateDirectory(root)
            RunAudit(root, registered)
        Catch ex As Exception
            Call DebugAudit.Test(False, $"GPU 审计不应抛出未处理异常：{ex.Message}")
            Call DebugAudit.Mark("gpu.audit.crash", ex.ToString())
        Finally
            If registered Then
                Try
                    Call CudaTensor.Unregister()
                Catch ex As Exception
                    Call DebugAudit.Mark("gpu.unregister.exception", ex.ToString())
                End Try
            End If

            CudaTensor.MinGpuElements = oldMinGpu
            CudaTensor.MinGemmElements = oldMinGemm

            Try
                If SysIO.Directory.Exists(root) Then
                    Call SysIO.Directory.Delete(root, recursive:=True)
                End If
            Catch
                ' 临时目录清理失败不影响审计结果
            End Try
        End Try

        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"report saved to: {report}")
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Return DebugAudit.FailureCount
    End Function

    Private Sub RunAudit(root As String, ByRef registered As Boolean)
        Dim tokenizer = NewTokenizer(root)
        Dim config = NewConfig(tokenizer.TotalVocabSize)
        Dim ids As Integer() = {1, 2, 3, 4, 5, 6}
        Dim generationOptions As New GptGenerationOptions With {
            .MaxNewTokens = 4,
            .UseCache = True,
            .Sampling = SamplingConfig.GreedySampling(),
            .StopTokenIds = Array.Empty(Of Integer)()
        }
        Dim trainingConfig As New TrainingConfig With {
            .LearningRate = 0.01,
            .WarmupSteps = 1,
            .TotalSteps = 10,
            .UseCosineDecay = False,
            .MaxGradNorm = 1.0
        }

        Dim corpus = GptCorpus.FromTokenIds(New Integer() {1, 2, 3, 4, 5, 6, 1, 2, 3, 4, 5, 6}, eosId:=10)
        Dim batchOptions As New GptBatchOptions With {.SequenceLength = 5, .BatchSize = 2}
        Dim batch = GptBatchBuilder.Build(corpus, batchOptions, config, tokenizer.PadId)(0)

        ' ---- CPU 基线（必须在注册 CUDA 之前完成） ----
        Call DebugAudit.Mark("phase.cpu_baseline")
        Dim cpuModel = GptModel.Create(config, tokenizer)
        Dim weightsPath = SysIO.Path.Combine(root, "baseline.llm")
        cpuModel.Engine.Save(weightsPath)

        Dim cpuLogits = cpuModel.Engine.Forward(ids, 1, ids.Length).Data.ToArray()
        Dim cpuGeneration = cpuModel.Generate("hello world", generationOptions)
        Dim cpuEvalLoss = cpuModel.CreateTrainer().Evaluate(batch)
        Dim cpuStepReport = cpuModel.CreateTrainer(trainingConfig).TrainStep(batch)

        Dim gpt2Config = TestSupport.NewGpt2Config(16)
        Dim gpt2Cpu As New Gpt2Model(gpt2Config, weightDecay:=0.01, seed:=123)
        Dim gpt2Ids(0, 3) As Integer
        gpt2Ids(0, 0) = 1 : gpt2Ids(0, 1) = 2 : gpt2Ids(0, 2) = 3 : gpt2Ids(0, 3) = 4
        Dim gpt2WeightsPath = SysIO.Path.Combine(root, "gpt2-baseline.gpt2")
        Call gpt2Cpu.Save(gpt2WeightsPath)
        Dim gpt2CpuLogits = gpt2Cpu.Forward(gpt2Ids, isTraining:=False).Data.ToArray()

        Call DebugAudit.Mark("cpu.eval_loss", cpuEvalLoss)
        Call DebugAudit.Mark("cpu.step_loss", cpuStepReport.Loss)

        ' ---- 注册 CUDA，并用相同权重构造 GPU 模型 ----
        Call DebugAudit.Mark("phase.register_cuda")
        RegisterCuda(registered)

        If Not registered Then
            Dim reason = If(String.IsNullOrWhiteSpace(CudaTensor.LastError),
                            "CudaTensor.Register 返回 False",
                            CudaTensor.LastError)

            Call DebugAudit.Mark("gpu.exercised", False)
            Call DebugAudit.Mark("gpu.status", "skipped")
            Call DebugAudit.Mark("gpu.reason", reason)
            Call Console.WriteLine($"GPU audit skipped: {reason}")
            Return
        End If

        Call DebugAudit.Mark("gpu.exercised", True)
        Call DebugAudit.Mark("gpu.status", "running")
        Call DebugAudit.Mark("gpu.min_gpu_elements", CudaTensor.MinGpuElements)
        Call DebugAudit.Mark("gpu.min_gemm_elements", CudaTensor.MinGemmElements)

        Dim gpuModel = GptModel.Create(config, tokenizer)
        Dim loaded = gpuModel.Engine.Load(weightsPath)

        Call DebugAudit.AreEqual(gpuModel.Engine.ParameterCount, loaded, "GPU 模型加载与 CPU 基线相同的完整权重")

        Dim gpuLogits = gpuModel.Engine.Forward(ids, 1, ids.Length).Data.ToArray()
        Dim logitsDiff = MaxAbsDiff(cpuLogits, gpuLogits)

        Call DebugAudit.Mark("gpu.logits.max_abs_diff", logitsDiff)
        Call DebugAudit.Test(logitsDiff <= NumericTolerance,
                             $"CPU/GPU 前向 logits 最大绝对误差不超过 {NumericTolerance:G4}")

        Dim gpuEvalLoss = gpuModel.CreateTrainer().Evaluate(batch)
        Dim evalDiff = Math.Abs(cpuEvalLoss - gpuEvalLoss)

        Call DebugAudit.Mark("gpu.eval.loss", gpuEvalLoss)
        Call DebugAudit.Mark("gpu.eval.loss_abs_diff", evalDiff)
        Call DebugAudit.Test(evalDiff <= NumericTolerance,
                             $"CPU/GPU 评估损失绝对误差不超过 {NumericTolerance:G4}")

        Dim gpuGeneration = gpuModel.Generate("hello world", generationOptions)

        Call TestSupport.AssertSequenceEqual(cpuGeneration.GeneratedTokens,
                                             gpuGeneration.GeneratedTokens,
                                             "CPU/GPU 贪心生成 token 序列一致")

        Dim gpuStepReport = gpuModel.CreateTrainer(trainingConfig).TrainStep(batch)
        Dim stepDiff = Math.Abs(cpuStepReport.Loss - gpuStepReport.Loss)

        Call DebugAudit.Mark("gpu.step.loss", gpuStepReport.Loss)
        Call DebugAudit.Mark("gpu.step.loss_abs_diff", stepDiff)
        Call DebugAudit.Test(stepDiff <= NumericTolerance,
                             $"CPU/GPU 单步训练损失绝对误差不超过 {NumericTolerance:G4}")

        Dim pinned = gpuModel.Engine.PinnedDeviceBytes

        Call DebugAudit.Mark("gpu.pinned_device_bytes", pinned)
        Call DebugAudit.Test(pinned > 0, "训练步后存在设备常驻参数，证明路径没有静默回退 CPU")

        Call TestSupport.AssertNear(cpuStepReport.Loss, gpuStepReport.Loss, NumericTolerance,
                                    "单步训练报告损失与 GPU 评估路径一致")

        ' 原版 GPT-2 前向同样启用现有 CUDA 后端（矩阵乘、softmax 等），对比 CPU 基线 logits。
        Dim gpt2Gpu = Gpt2Model.Load(gpt2WeightsPath, seed:=0)
        Dim gpt2GpuLogits = gpt2Gpu.Forward(gpt2Ids, isTraining:=False).Data.ToArray()
        Dim gpt2Diff = MaxAbsDiff(gpt2CpuLogits, gpt2GpuLogits)

        Call DebugAudit.Mark("gpu.gpt2.logits.max_abs_diff", gpt2Diff)
        Call DebugAudit.Test(gpt2Diff <= NumericTolerance,
                             $"GPT-2 CPU/GPU 前向 logits 最大绝对误差不超过 {NumericTolerance:G4}")
    End Sub

    Private Sub RegisterCuda(ByRef registered As Boolean)
        ' 仅测试中降低阈值，让微型审核模型也真正进入 CUDA 内核；不修改生产默认值。
        CudaTensor.MinGpuElements = 1
        CudaTensor.MinGemmElements = 1

        Try
            registered = CudaTensor.Register()
        Catch ex As Exception
            registered = False
            Call DebugAudit.Mark("gpu.register.exception", ex.ToString())
        End Try
    End Sub

    Private Function NewTokenizer(root As String) As GptTokenizer
        Dim fixtures = SysIO.Path.Combine(AppContext.BaseDirectory, "fixtures")
        Dim directory = SysIO.Path.Combine(root, "tokenizer")
        Call SysIO.Directory.CreateDirectory(directory)
        Call SysIO.File.Copy(SysIO.Path.Combine(fixtures, "tokenizer.json"), SysIO.Path.Combine(directory, "tokenizer.json"))
        Call SysIO.File.Copy(SysIO.Path.Combine(fixtures, "tokenizer_config.json"), SysIO.Path.Combine(directory, "tokenizer_config.json"))
        Return GptTokenizer.FromPretrained(directory)
    End Function

    Private Function NewConfig(vocabSize As Integer) As GptConfig
        Return New GptConfig With {
            .VocabSize = vocabSize,
            .ContextLength = 16,
            .EmbeddingSize = 16,
            .NumLayers = 1,
            .NumHeads = 2,
            .NumKvHeads = 1,
            .HeadDim = 8,
            .FeedForwardSize = 64
        }
    End Function

    Private Function MaxAbsDiff(a As Double(), b As Double()) As Double
        If a.Length <> b.Length Then Return Double.PositiveInfinity

        Dim maxDiff As Double = 0.0

        For i As Integer = 0 To a.Length - 1
            Dim d = Math.Abs(a(i) - b(i))
            If d > maxDiff Then maxDiff = d
        Next

        Return maxDiff
    End Function

End Module
