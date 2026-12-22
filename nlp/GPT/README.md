# Microsoft.VisualBasic.Data.NLP.GPT

`sciBASIC#` 的 GPT decoder-only 语言模型工作流库。它不重复实现 Transformer 内核，而是把仓库已有的通用 LLM 引擎接到 `nlp` 的文本分词器与训练/生成工作流上。

## 组成

```text
GptModel / GptTrainer / GptGenerator / GptCheckpoint
  ├─ llm（LLMModel、LMTrainer、TextGenerator、LLMSampler、KV Cache）
  │    └─ TensorFlow.Tensor → SIMD（默认）或 CudaTensor（宿主注册）
  └─ Tokenization.GptTokenizer → NLP.HuggingFaceTokenizer / ITextCodec
```

- 模型是稠密 decoder-only：RoPE、RMSNorm、SwiGLU、MHA/GQA、KV Cache。
- `GptConfig` 固定关闭 MoE，并校验维度、头数、上下文和词表。
- `GptTokenizer` 将 HuggingFace 分词器适配为 `ITextCodec`；词表大小使用包含 `added_tokens` 的 `TotalVocabSize`。
- 训练批次复用 `LMBatch` 的右移目标与损失掩码规则，短窗口由 PAD 补齐且不参与损失。
- 生成层负责上下文预算：prompt 从左侧截断到 `ContextLength - MaxNewTokens`，避免 KV Cache 越界。

## 依赖

- `nlp/NLP/NLP.NET.vbproj`：HuggingFace 分词器。
- `llm/llm.vbproj`：模型、训练、采样与 KV Cache。
- `Microsoft.VisualBasic.Core/src/Core.vbproj`。

库本身保持 `AnyCPU`，不引用 CUDA 工程。

## 最小用法

在项目中引用本库，并准备一个 HuggingFace `tokenizer.json`（可选 `tokenizer_config.json`）。

```vb
Imports Microsoft.VisualBasic.Data.NLP.GPT
Imports Microsoft.VisualBasic.Data.NLP.GPT.Corpus
Imports Microsoft.VisualBasic.Data.NLP.GPT.Generation
Imports Microsoft.VisualBasic.Data.NLP.GPT.Training
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer

Dim tokenizer = GptTokenizer.FromPretrained("path/to/tokenizer")

' VocabSize 必须覆盖分词器的基础词表与 added_tokens。
Dim config = GptConfig.Small(tokenizer.TotalVocabSize)
Dim model = GptModel.Create(config, tokenizer)

Dim training As New TrainingConfig With {
    .LearningRate = 0.0003,
    .WarmupSteps = 10,
    .TotalSteps = 1000,
    .UseCosineDecay = True
}

Dim trainer = New GptTrainer(model, training)
Dim fitOptions As New GptFitOptions With {
    .Epochs = 1,
    .Batch = New GptBatchOptions With {
        .SequenceLength = 128,
        .BatchSize = 4,
        .Shuffle = True,
        .Seed = 42
    }
}

Dim summary = trainer.Fit({"first document", "second document"}, fitOptions)
Console.WriteLine(summary.ToString())

Dim result = model.Generate("hello", New GptGenerationOptions With {
    .MaxNewTokens = 32,
    .Sampling = SamplingConfig.GreedySampling()
})
Console.WriteLine(result.GeneratedText)

Call model.Save("checkpoints/run1", includeTokenizer:=True)
Dim restored = GptModel.Load("checkpoints/run1")
```

要点：

- `Fit(documents, ...)` 默认在每篇文档后追加 EOS；可用 `addBos`、`addEos` 调整。也可先用 `GptCorpus` / `GptBatchBuilder` 构造批次再调用 `FitBatches`。
- `SequenceLength` 必须不超过模型 `ContextLength`。
- `GptGenerationOptions.Sampling` 默认贪心；可传入 `SamplingConfig.WithTemperature`、`WithTopK`、`WithTopP` 等复用现有采样器。
- 生成默认在分词器 EOS 处停止；`StopTokenIds` 为空数组时禁用停止标记。
- 空 prompt 优先用 BOS 作为起始 token，其次 EOS。
- `GptGenerationResult.Text` 是保留 prompt + 新 token 的完整解码文本，`GeneratedText` 只是续写部分。

## CUDA 加速

CUDA 由**宿主程序**注册，`nlp/GPT` 不直接引用 `ILCudaTensor`：

```vb
Imports Microsoft.VisualBasic.Computing.ILCuda.GPUTensor

If CudaTensor.Register() Then
    ' 在注册后创建/加载 GPT 模型，使训练参数有机会进入设备常驻路径。
    Dim model = GptModel.Create(config, tokenizer)
    ' ... 训练与生成 ...
    CudaTensor.Unregister()
Else
    Console.WriteLine(CudaTensor.LastError)
End If
```

宿主需要：

- 引用 `cuda/ILCudaTensor/ILCudaTensor.vbproj`；
- 使用 `x64` 目标平台；
- 在创建模型前注册 `CudaTensor`（f32 Tensor 栈对应 `CudaTensorF`）。

当前是**部分加速**：GEMM、softmax、交叉熵、AdamW 等已有内核的热点算子可走 GPU；注意力循环、RoPE、RMSNorm、KV Cache 切片等仍有主机路径。它不是全图设备驻留，也没有新增 GPT 专用 CUDA 内核。

## 检查点

`GptModel.Save(directory, includeTokenizer)` 写入：

- `gpt-config.json`：格式版本、模型配置、分词器词表容量与特殊 token 编号、导出状态；
- `model.llm`：`LLMModel` 的权重文件；
- `tokenizer/tokenizer.json`、`tokenizer/tokenizer_config.json`：仅当 `includeTokenizer=True` 且分词器来自文件时复制。

`GptModel.Load(directory, optionalTokenizer)` 会校验格式、配置、权重数量和分词器特殊 token 是否一致。检查点不保存优化器动量、训练步数或 dropout 状态。

- 内存构造的分词器（`GptTokenizer.FromTokenizer` 包装 `HuggingFaceTokenizer.FromJson` 等）没有文件来源，不能自动导出；保存时必须 `includeTokenizer:=False`，加载时显式传入同一个分词器。
- 文件型分词器可用 `GptTokenizer.FromPretrained` / `FromFile` 构造，能够随检查点导出。

## 边界

- **不兼容 GPT-2 原版权重**。本库是 RoPE / RMSNorm / SwiGLU 的现代 decoder-only。
- 不包含预训练权重导入、BPE 训练或 chat template；分词器只负责加载已有 `tokenizer.json` 并编解码。
- 不保存优化器状态，不支持从优化器动量断点续训。
- 无 dropout。
- 明确不支持 MoE；`GptConfig` 总是生成稠密配置。

## 审计与测试

CPU 审计（任何平台）：

```bash
dotnet run --project nlp/GPT/test/test.vbproj -c Release
```

生成 `gpt-audit-report.json`，覆盖分词器桥接、配置、批次掩码、微型模型训练、KV Cache 一致性、上下文截断、EOS 停止与检查点往返。

可选 GPU 审计（x64 + NVIDIA/CUDA 环境，未检测到 GPU 时自动跳过且退出码为 0）：

```bash
dotnet run --project nlp/GPT/test/gpu/test.gpu.vbproj -c Release -p:Platform=x64
```

生成 `gpt-gpu-audit-report.json`。有 GPU 时会对比 CPU/GPU 前向 logits、评估损失、贪心生成与单步训练损失，并检查 `PinnedDeviceBytes > 0`，确认没有静默回退到 CPU。测试中临时把 `CudaTensor.MinGpuElements` / `MinGemmElements` 调为 1 仅用于让微型模型进入内核，不改动生产默认阈值。
