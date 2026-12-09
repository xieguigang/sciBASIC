## 一句话概括
Hugging Face 上的“一个模型”**不是单个文件**，而是一个 **Git 仓库形式的文件夹**：权重、配置、分词器、预处理、模型卡各司其职。其中最核心的权重文件，现在默认是 **`.safetensors`**（安全、可零拷贝），历史遗留的是 **`pytorch_model.bin`**（pickle，不安全），此外还常见 ONNX、GGUF、TF/Flax 等并行格式。
---
## 一、先建立一个心智模型：仓库 = 配置 + 权重 + 分词器 + 附件
一个典型的 Transformers 模型仓库长这样：
```
meta-llama/Llama-2-7b-hf/
├── config.json                        ← 架构超参（层数、隐藏维度、词表大小…）
├── generation_config.json             ← 解码默认参数（top_p、temperature…）
├── model-00001-of-00002.safetensors   ← 权重分片 1
├── model-00002-of-00002.safetensors   ← 权重分片 2
├── model.safetensors.index.json       ← 分片索引：参数名 → 所在文件
├── tokenizer.model                    ← SentencePiece 模型（BPE 词表本体）
├── tokenizer.json                     ← tokenizers 库的完整序列化（含归一化、后处理）
├── tokenizer_config.json              ← 分词器的行为配置（特殊 token、截断…）
├── special_tokens_map.json            ← 特殊 token 的别名映射
└── README.md                          ← 模型卡（顶部是 YAML 元数据）
```
**关键分工**：`config.json` 决定“建什么形状的网络”，权重文件决定“填什么数值”，`tokenizer*.json` 决定“文本怎么变成 id”。三者缺一，`from_pretrained` 通常就无法工作。
---
## 二、权重文件：四种格式并存
### 1. Safetensors（当前默认，优先使用）
`.safetensors` 是 Hugging Face 主推的格式，`from_pretrained()` **在有 safetensors 时会优先加载它**，官方文档明确说明它比 pickle 更安全、加载更快。
它的文件结构极其简单：
```
[8 字节]  header 长度 N（小端无符号 64 位整数）
[N 字节]  JSON header
[剩余]    原始张量字节流
```
header 是一个 JSON 对象，每个 key 是参数名，value 描述 dtype、shape 和在数据区的字节偏移：
```json
{
  "__metadata__": { "format": "pt" },
  "h.10.ln_1.weight": {
    "dtype": "F32",
    "shape": [768],
    "data_offsets": [223154176, 223157248]
  }
}
```
支持的 dtype 包括 `F64/F32/F16/BF16/I64/I32/I16/I8/U8/BOOL`。这个设计带来几个很实用的性质：
- **不执行代码**：文件里只有“名字 + 形状 + 原始字节”，没有可执行逻辑；
- **零拷贝 / mmap**：张量数据是连续存放的裸字节，可以直接映射进内存，不必反序列化整个对象图；
- **可远程读元数据**：只需 HTTP Range 请求前 8 字节拿到 header 长度，再请求 header 那一段，就能知道整个模型有哪些参数、什么精度、多大，**完全不用下载权重**。Hub 网页上显示的参数量、dtype 分布，就是这么来的；
```python
from huggingface_hub import get_safetensors_metadata
meta = get_safetensors_metadata("bigscience/bloomz-560m")
print(meta.weight_map)          # 参数名 -> 文件名
print(meta.files_metadata["model.safetensors"].metadata)  # {'format': 'pt'}
```
### 2. 分片与索引文件
模型大了以后会切成多个文件，命名形如 `model-0000X-of-0000Y.safetensors`，并配一个索引：
```json
{
  "metadata": { "total_size": 28966928384 },
  "weight_map": {
    "lm_head.weight": "model-00006-of-00006.safetensors",
    "model.embed_tokens.weight": "model-00001-of-00006.safetensors",
    "model.layers.0.mlp.down_proj.weight": "model-00001-of-00006.safetensors"
  }
}
```
`metadata.total_size` 是总字节数，`weight_map` 是“参数名 → 分片文件”的映射，加载器据此只打开需要的分片。`save_pretrained()` 默认在单个 checkpoint 超过 **50GB** 时自动分片，可用 `max_shard_size` 调整。
### 3. 遗留的 pickle 格式
`pytorch_model.bin`（以及分片 `pytorch_model-00001-of-00002.bin` + `pytorch_model.bin.index.json`）是老模型的标准格式。问题在于它用 Python `pickle` 序列化，而 **pickle 反序列化本质上是在执行指令**：文件里可以写“导入某个模块并调用某个函数”，因此加载不可信来源的 `.bin` 存在任意代码执行风险。Hub 会扫描并展示这些 pickle 文件里的 import 列表以降低风险，但根本上还是建议优先用 safetensors。
实践中不少经典老模型（如 OPT、CodeGen、XGLM 的部分尺寸）至今只提供 `pytorch_model.bin`，这时要么接受风险从可信来源加载，要么自行转换成 safetensors。
### 4. 其他并行格式
同一个仓库里经常同时放多套权重，供不同运行时使用：
| 文件 | 用途 | 典型加载方 |
|---|---|---|
| `model.safetensors` / `model-*.safetensors` | PyTorch 主权重 | transformers、PyTorch |
| `pytorch_model.bin` | 遗留 PyTorch 权重 | transformers（兼容） |
| `model.onnx`、`model_fp16.onnx`、`model_q8.onnx`、`model_q4.onnx`、`model_fp16_quantized.onnx` | ONNX 及其量化版 | onnxruntime、transformers.js |
| `model.ort` | ORT 优化格式 | optimum |
| `tf_model.h5` | TensorFlow | transformers `from_tf=True` |
| `model.safetensors` + `adapter_config.json` / `adapter_model.safetensors` | PEFT / LoRA 适配器 | peft |
| `ggml-model-*.gguf` | llama.cpp 量化格式 | llama.cpp、部分推理框架 |
---
## 三、配置文件：`config.json`
这是 `PretrainedConfig` 的序列化结果，描述“怎么搭网络”，例如 `hidden_size`、`num_hidden_layers`、`num_attention_heads`、`vocab_size`、`intermediate_size`、`torch_dtype`、`architectures`、`model_type` 等。`AutoModel` 就靠它判断该实例化哪个类。
一个细节：新版 transformers 用 `dtype` 字段（旧的 `torch_dtype` 仍兼容）决定加载精度；如果 `config.json` 里两者都没有，就回退到 checkpoint 中第一个浮点权重的 dtype。
```python
from transformers import AutoConfig
cfg = AutoConfig.from_pretrained("google/gemma-7b")
print(cfg.model_type, cfg.num_hidden_layers, cfg.hidden_size)
```
---
## 四、分词器文件：经常被忽略但最容易出错
| 文件 | 作用 |
|---|---|
| `tokenizer.json` | `tokenizers` 库的**完整**序列化：归一化器、预分词器、BPE/WordPiece 模型、后处理器、词表、合并规则，全部自包含 |
| `tokenizer_config.json` | 行为配置：`model_max_length`、`padding_side`、`truncation_side`、特殊 token 的字符串值 |
| `special_tokens_map.json` | 特殊 token 的别名 → 字符串（`"cls_token": "[CLS]"`），较新的模型常把内容并入 `tokenizer_config.json` |
| `vocab.txt` / `vocab.json` | 原始词表（BERT 系用 `vocab.txt`，GPT-2 系用 `vocab.json`） |
| `merges.txt` | BPE 合并规则（GPT-2/RoBERTa 系） |
| `spiece.model` / `tokenizer.model` | SentencePiece 的二进制模型（T5、Llama、Mistral 系） |
| `added_tokens.json` | 训练时额外添加的 token（新模型多已合并进 `tokenizer.json`） |
| `chat_template.jinja` | 对话模板（新版独立文件，也可写在 `tokenizer_config.json` 的 `chat_template` 字段里） |
实践建议：**只要有 `tokenizer.json`，就可以不依赖 `vocab.txt`/`merges.txt`/`spiece.model`**。它是自包含的，也是 transformers.js、各种非 Python 运行时的事实标准。
---
## 五、模型卡：`README.md` + YAML 元数据
仓库根目录的 `README.md` 会被渲染成模型页，顶部 YAML 区块是结构化元数据，直接决定可发现性和 Hub 组件行为：
```yaml
---
license: apache-2.0
library_name: transformers
pipeline_tag: text-generation
base_model: meta-llama/Llama-2-7b-hf
base_model_relation: adapter
tags:
  - biology
  - enzyme
datasets:
  - xxx/yyy
model-index:
  - name: CataPro
    results:
      - task: { type: regression }
        metrics:
          - { type: pearson, value: 0.497 }
---
```
字段里最值得检查的几个：`license`（能否商用）、`library_name` / `pipeline_tag`（决定哪个 widget 和运行时）、`base_model`（血缘，微调/合并/量化都靠它追溯）、`model-index`（榜单里的数字到底来自哪）。
---
## 六、加载与保存：文件格式在代码里怎么体现
### 保存
```python
model.save_pretrained("./out", safe_serialization=True, max_shard_size="5GB")
tokenizer.save_pretrained("./out")
```
`safe_serialization=True` 现在是默认值，会生成 `.safetensors`；分片时自动写出 `model.safetensors.index.json`。上传则用 `push_to_hub`，或 `huggingface-cli upload`，仓库本身就是 Git，支持版本、分支（如 `main`、`gh-pages`）。
### 下载
```python
from huggingface_hub import hf_hub_download, snapshot_download
# 只拿一个文件，进本地缓存，返回缓存路径
p = hf_hub_download("lysandre/arxiv-nlp", "config.json")
# 拿整个仓库（可按模式过滤）
snapshot_download("meta-llama/Llama-2-7b-hf",
                  allow_patterns=["*.json", "*.safetensors", "tokenizer*"])
```
`hf_hub_download` 是“版本感知”的缓存，返回的是指向缓存的路径，**不要直接修改它**，否则缓存会损坏。`snapshot_download` 则把整个仓库拉成正常的目录结构。
### 加载
```python
from transformers import AutoModelForCausalLM, AutoTokenizer
model = AutoModelForCausalLM.from_pretrained("meta-llama/Llama-2-7b-hf", device_map="auto")
tok = AutoTokenizer.from_pretrained("meta-llama/Llama-2-7b-hf")
```
加载顺序大致是：读 `config.json` → 在 meta device 上建骨架（避免同时存在两份权重）→ 按 index 找到分片 → 逐个填入权重 → 按 `device_map` 分发到 GPU/CPU/磁盘。
---
## 七、几个容易踩的坑
**1. 只下权重不下分词器。** `allow_patterns=["*.safetensors"]` 会让 `from_pretrained` 报缺 tokenizer。至少要把 `*.json`、`tokenizer*`、`*.model` 一起带上。
**2. 老模型只有 `pytorch_model.bin`。** 加载前先看仓库文件列表，或直接查 `get_safetensors_metadata`——它对非 safetensors 仓库会抛 `NotASafetensorsRepoError`，这本身就是一个快速判断手段。
**3. `trust_remote_code=True` 是另一类风险。** 如果仓库里有 `modeling.py` / `configuration.py`，说明模型代码不在 transformers 里，需要联网下载并**执行仓库中的 Python 代码**。务必配合固定 `revision=<commit hash>` 使用，避免代码被替换。
**4. 权重格式 ≠ 精度。** `.safetensors` 只是容器，里面可以是 F32、F16、BF16，甚至是量化的 U8。要确认精度，读 header 的 `dtype` 字段，别看文件扩展名。
**5. 同一仓库多套权重会互相干扰。** 比如同时存在 `model.safetensors` 和 `pytorch_model.bin`，加载器优先前者；但如果你手动用 `torch.load("pytorch_model.bin")`，就绕过了这层保护。
---
## 八、小结：一张表看懂
| 类别 | 文件 | 是否必需 | 说明 |
|---|---|---|---|
| 架构 | `config.json` | ✅ | 决定网络形状，`AutoModel` 的依据 |
| 权重 | `model.safetensors` / 分片 + `index.json` | ✅ | 首选格式，8 字节长度 + JSON header + 裸张量 |
| 权重（遗留） | `pytorch_model.bin` | 二选一 | pickle，有任意代码执行风险 |
| 分词 | `tokenizer.json` + `tokenizer_config.json` | ✅（文本模型） | `tokenizer.json` 自包含，最省事 |
| 生成 | `generation_config.json` | 可选 | 缺失则用模型默认 |
| 预处理 | `preprocessor_config.json` 等 | 视模态 | 图像/音频模型需要 |
| 文档 | `README.md` | 强烈建议 | YAML 元数据驱动 Hub 展示与检索 |
| 自定义代码 | `modeling.py` / `configuration.py` | 可选 | 需 `trust_remote_code`，有安全含义 |
**一句话记住：权重看 `.safetensors`（分片配 `index.json`），结构看 `config.json`，文本看 `tokenizer.json`，血缘和许看 `README.md` 顶部的 YAML。**