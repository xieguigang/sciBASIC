# Microsoft.VisualBasic.Data.NLP.GPT

`sciBASIC#` 的 GPT 语言模型库，包含两套可训练、可生成的实现：

- **现代 decoder-only 工作流**：复用仓库已有的 `llm` 引擎（RoPE、RMSNorm、SwiGLU、MHA/GQA、KV Cache），补齐配置、HuggingFace 分词桥接、语料批次、训练、生成与检查点。
- **原版 GPT-2**：在 `...GPT.Gpt2` 命名空间中独立实现经典 GPT-2（token + 可学习位置嵌入、Pre-LayerNorm、因果多头自注意力、tanh 近似 GELU 前馈、tied LM head），带手写反向传播，可直接加载 HuggingFace GPT-2 权重。

## 组成

```text
GptModel / GptTrainer / GptGenerator / GptCheckpoint       （现代 decoder-only）
  ├─ llm（LLMModel、LMTrainer、TextGenerator、LLMSampler、KV Cache）
  │    └─ TensorFlow.Tensor → SIMD（默认）或 CudaTensor（宿主注册）
  └─ Tokenization.GptTokenizer → NLP.HuggingFaceTokenizer / ITextCodec

Gpt2Model / Gpt2Trainer / Gpt2Generator / Gpt2KvCache      （原版 GPT-2）
  ├─ TensorFlow.Tensor + TensorOps / TensorOpsEx（手写前向与反向）
  ├─ llm（ParameterSet / AdamW 优化器、LLMTensorOps、采样器）
  ├─ HuggingFace 权重存储（safetensors / pytorch_model.bin）
  └─ Tokenization.GptTokenizer
```

- `GptConfig` 固定关闭 MoE，并校验维度、头数、上下文和词表。
- `Gpt2Config` 描述原版 GPT-2，提供 Small / Medium / Large / XL 预设。
- `GptTokenizer` 将 HuggingFace 分词器适配为 `ITextCodec`；词表大小使用包含 `added_tokens` 的 `TotalVocabSize`。
- 训练批次复用 `LMBatch` 的右移目标与损失掩码规则，短窗口由 PAD 补齐且不参与损失。
- 生成层负责上下文预算：prompt 从左侧截断到 `ContextLength - MaxNewTokens`，避免 KV Cache 越界。

## 依赖

- `nlp/NLP/NLP.NET.vbproj`：HuggingFace 分词器。
- `llm/llm.vbproj`：现代 decoder-only 引擎、优化器、采样器与训练组件。
- `Data_science/MachineLearning/TensorFlow/TensorFlow.vbproj`：张量与计算后端。
- `Data_science/MachineLearning/DeepLearning/DeepLearning.NET6.vbproj`：`TensorOps` / `TensorOpsEx`。
- `Data_science/MachineLearning/HuggingFace/HuggingFace.vbproj`：GPT-2 HuggingFace 权重读取。
- `Microsoft.VisualBasic.Core/src/Core.vbproj`。

库本身保持 `AnyCPU`，不引用 CUDA 工程。

## 现代 decoder-only 用法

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

- `Fit(documents, ...)` 默认在每篇文档后追加 EOS；可用 `addBos`、`addEos` 调整。也可先用 `GptCorpus` / `GptBatchBuilder` 构造批次再调用 `FitBatches`。
- `SequenceLength` 必须不超过模型 `ContextLength`。
- 生成默认在分词器 EOS 处停止；`StopTokenIds` 为空数组时禁用停止标记；空 prompt 优先用 BOS，其次 EOS。
- `GptGenerationOptions.Sampling` 默认贪心，可传入 `SamplingConfig.WithTemperature`、`WithTopK`、`WithTopP`。

## 原版 GPT-2 用法

`Microsoft.VisualBasic.Data.NLP.GPT.Gpt2` 命名空间独立实现了经典 GPT-2：

- 词嵌入 `wte` + 可学习位置嵌入 `wpe`；
- 每层 Pre-LayerNorm、因果多头自注意力（`c_attn` / `c_proj`）；
- `c_fc` + tanh 近似 GELU + `mlp.c_proj`；
- 最终 `ln_f`，输出头与 `wte` 共享权重（tied embedding）；
- 训练支持 dropout、掩码交叉熵、全局梯度裁剪与 AdamW；
- 推理支持逐层 KV Cache，单步解码复杂度为 O(t)；
- 参数名与 HuggingFace GPT-2 state dict 对齐。

```vb
Imports Microsoft.VisualBasic.Data.NLP.GPT.Generation
Imports Microsoft.VisualBasic.Data.NLP.GPT.Gpt2
Imports Microsoft.VisualBasic.Data.NLP.GPT.Training
Imports Microsoft.VisualBasic.Data.NLP.GPT.Tokenization
Imports Microsoft.VisualBasic.DeepLearning.LLM.Sampler
Imports Microsoft.VisualBasic.DeepLearning.LLM.Trainer

Dim tokenizer = GptTokenizer.FromPretrained("models/gpt2")

' 方式一：加载 HuggingFace GPT-2 目录（config.json + safetensors / pytorch_model.bin）。
Dim model = Gpt2Model.LoadHuggingFace("models/gpt2")

' 方式二：从零初始化，可使用 Small/Medium/Large/XL 或 Tiny 预设。
' Dim model = New Gpt2Model(Gpt2Config.Small(tokenizer.TotalVocabSize), weightDecay:=0.01, seed:=42)

Dim generator As New Gpt2Generator(model, tokenizer)
Dim generation = generator.Generate("The capital of France is", New GptGenerationOptions With {
    .MaxNewTokens = 32,
    .UseCache = True,
    .Sampling = SamplingConfig.GreedySampling()
})
Console.WriteLine(generation.GeneratedText)

Dim training As New TrainingConfig With {
    .LearningRate = 0.00025,
    .WarmupSteps = 100,
    .TotalSteps = 1000,
    .UseCosineDecay = True,
    .MaxGradNorm = 1.0
}
Dim trainer As New Gpt2Trainer(model, training)
Dim fitOptions As New GptFitOptions With {
    .Epochs = 1,
    .Batch = New Microsoft.VisualBasic.Data.NLP.GPT.Corpus.GptBatchOptions With {
        .SequenceLength = 128,
        .BatchSize = 4
    }
}
Dim summary = trainer.Fit({"first document", "second document"}, tokenizer, fitOptions)

' 单文件 .gpt2 保存配置与权重；分词器仍由 GptTokenizer 单独加载。
Call model.Save("checkpoints/gpt2-small.gpt2")
Dim restored = Gpt2Model.Load("checkpoints/gpt2-small.gpt2")
```

### GPT-2 预设

| 预设 | 层数 | 头数 | 宽度 | 上下文 | 词表 |
|---|---:|---:|---:|---:|---:|
| `Gpt2Config.Small()` | 12 | 12 | 768 | 1024 | 50257 |
| `Gpt2Config.Medium()` | 24 | 16 | 1024 | 1024 | 50257 |
| `Gpt2Config.Large()` | 36 | 20 | 1280 | 1024 | 50257 |
| `Gpt2Config.XL()` | 48 | 25 | 1600 | 1024 | 50257 |
| `Gpt2Config.Tiny(vocabSize)` | 2 | 4 | 32 | 64 | 指定 |

模型使用双精度参数，并同时持有 AdamW 的梯度、一阶矩与二阶矩缓冲；加载 GPT-2 Small 等完整模型需要数 GB 内存。

### HuggingFace GPT-2 权重导入

- 支持目录内的 `model.safetensors`、分片 safetensors 与 `pytorch_model.bin`（由现有 `ModelWeightStore` 读取）。
- 需要 `config.json`；当前支持 `model_type = "gpt2"`、`tie_word_embeddings = true`（缺省为真）与 tanh 近似 GELU（`gelu_new`、`gelu_pytorch_tanh`、`gelu_fast`）。
- 参数名支持带或不带 `transformer.` 前缀。
- 若权重中含 `lm_head.weight`，其形状与数值必须与 `transformer.wte.weight` 一致；未共享权重的模型会被拒绝，避免静默输出错误结果。
- `Gpt2Config.FromHuggingFaceJson` 与 `ToHuggingFaceJson` 用于配置往返；分词器仍通过 `GptTokenizer.FromPretrained` 单独加载。

### GPT-2 检查点

- `Gpt2Model.Save(path)` 写入单个 `.gpt2` 二进制文件，包含配置与全部参数。
- `Gpt2Model.Load(path)` 恢复配置与参数，并校验文件版本、参数名称、形状与完整性。
- 不保存优化器动量、训练步数或分词器。

## CUDA 加速

CUDA 由**宿主程序**注册，`nlp/GPT` 不直接引用 `ILCudaTensor`：

```vb
Imports Microsoft.VisualBasic.Computing.ILCuda.GPUTensor

If CudaTensor.Register() Then
    ' 在注册后创建/加载模型。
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

当前是**部分加速**：

- 现代 `GptModel` 的 GEMM、softmax、交叉熵、AdamW 等已有内核的热点算子可走 GPU，并可启用参数设备常驻更新。
- `Gpt2Model` 的批量矩阵乘、softmax 等张量算子可走 GPU；由于嵌入查表、LayerNorm、GELU 和反向传播在主机执行，GPT-2 参数不启用设备常驻 AdamW。
- 两者都不是全图设备驻留，也没有新增 GPT 专用 CUDA 内核。

## 边界

- 现代 `GptModel` 是 RoPE / RMSNorm / SwiGLU 结构，**不能加载 GPT-2 原版权重**；需要 GPT-2 时使用 `Gpt2Model`。
- `Gpt2Model` 不支持 untied embedding、非 tanh-GELU 激活或 MoE。
- 不包含 BPE 训练或 chat template；分词器只负责加载已有 `tokenizer.json` 并编解码。
- 现代 `GptModel` 无 dropout；`Gpt2Model` 的 dropout 只作用于训练，推理自动关闭。
- 检查点不保存优化器状态，不支持从优化器动量断点续训。
- `GptConfig` 总是生成稠密配置，不支持 MoE。

## 审计与测试

CPU 审计（任何平台）：

```bash
dotnet run --project nlp/GPT/test/test.vbproj -c Release
```

生成 `gpt-audit-report.json`，覆盖：

- 现代路径：分词器桥接、配置、批次掩码、微型模型训练、KV Cache 一致性、上下文截断、EOS 停止与检查点往返。
- GPT-2：配置与预设、参数计数、因果掩码、13 个参数探针的有限差分梯度检查、微型模型过拟合训练、dropout 训练、KV Cache 与无缓存生成一致性、`.gpt2` 检查点往返，以及 HuggingFace `config.json` + safetensors 权重导入（含带/不带 `transformer.` 前缀、untied head 与缺失参数拒绝）。

可选 GPU 审计（x64 + NVIDIA/CUDA 环境，未检测到 GPU 时自动跳过且退出码为 0）：

```bash
dotnet run --project nlp/GPT/test/gpu/test.gpu.vbproj -c Release -p:Platform=x64
```

生成 `gpt-gpu-audit-report.json`。有 GPU 时会对比现代模型与 GPT-2 的 CPU/GPU 前向 logits、现代模型的评估损失、贪心生成与单步训练损失，并检查现代模型训练后的 `PinnedDeviceBytes > 0`，确认没有静默回退到 CPU。测试中临时把 `CudaTensor.MinGpuElements` / `MinGemmElements` 调为 1 仅用于让微型模型进入内核，不改动生产默认阈值。
