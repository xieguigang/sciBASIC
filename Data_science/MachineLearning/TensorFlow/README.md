# 纯 VB.NET 张量库（NumPy 风格 API 与可插拔计算后端）

## 引言

**首先要澄清一件事**：本包的名字虽然叫 `TensorFlow`，但它**不是** Google TensorFlow 的绑定，而是一个**自包含的托管数值引擎**。

它解决的是 .NET 生态的一个真实缺口：需要多维数组与高性能数值计算，但不想引入几百 MB 的原生运行时。

## 设计目标

- **零原生依赖**：纯托管实现，可单文件部署；
- **NumPy 风格 API**：降低从 Python 数值生态迁移的成本；
- **可插拔计算后端**：默认 SIMD 加速的 CPU 实现，注册一次即可整体切到 CUDA GPU。

## 核心能力

| 命名空间 | 能力 |
|---|---|
| `...MachineLearning.TensorFlow`（根） | `Tensor`：托管多维数组，支持切片、广播与算术运算 |
| `....TensorFlow.NumPy` | NumPy 风格 API（`np` 式的数组操作惯例） |
| `....TensorFlow.Compute` | 张量计算引擎（`ITensorCompute` 后端契约，默认 `SIMDTensor`） |
| `....TensorFlow.Math` / `nn` | 数值运算、激活函数与损失函数 |
| `....TensorFlow.Keras` | Keras 风格高层 API：`Layer` / `Model`、`compile` / `fit` / `predict`、`.keras` 存档 |

## 快速上手

```vbnet
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

' 1. 创建张量（NumPy 风格）
Dim a As Tensor = np.RandomNormal(shape:={100, 50})
Dim b As Tensor = np.Ones(shape:={50, 20})

' 2. 常规运算（广播、切片、矩阵乘）
Dim c As Tensor = a.MatMul(b)
Dim column = a(All, 0)

' 3. 神经网络常用构件
Dim activated = nn.Relu(c)
Dim l = nn.MeanSquaredError(c, target)

' 4. 切换计算后端（例如注册 CUDA 实现后整体走 GPU）
' Tensor.computeKernel = CudaTensor.Default
```

## Keras 风格高层 API

`Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras` 在张量引擎之上复刻了 Keras 的建模方式：
`Variable` + `GradientTape` 提供反向自动微分，层只需实现前向 `Call`，梯度自动得到。

### 顺序模型

```vbnet
Imports Keras = Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras

Dim model = New Keras.Sequential({
    New Keras.layers.Conv2D(32, 3, 1, "same", "relu"),
    New Keras.layers.MaxPooling2D(2),
    New Keras.layers.Flatten(),
    New Keras.layers.Dense(10, "softmax")
})

Call model.Compile("adam", "sparse_categorical_crossentropy", {"accuracy"})
Dim history = model.Fit(trainX, trainY, epochs:=10, batchSize:=32, validationSplit:=0.2)
Dim prediction = model.Predict(testX)
Call model.Summary()
Call model.Save("mnist.keras")
```

### 函数式 API

```vbnet
Dim inputs = Keras.models.Input({784})
Dim hidden = New Keras.layers.Dense(128, "relu").Invoke(inputs)
Dim outputs = New Keras.layers.Dense(10, "softmax").Invoke(hidden)
Dim model = New Keras.FunctionalModel({inputs}, {outputs})
```

多输入合并同样可用（`Add` / `Concatenate` / `Multiply` ...），同一层实例复用即为共享层。

### 子类化模型与自定义层

```vbnet
Public Class MyBlock
    Inherits Keras.layers.Layer

    Private ReadOnly _kernel As Keras.Weight

    Public Sub New(units As Integer)
        _kernel = AddWeight("kernel", {units, units}, New Keras.initializers.GlorotUniform())
    End Sub

    Public Overrides Function Call(x As Keras.Variable) As Keras.Variable
        Return Keras.ops.relu(Keras.ops.matmul(x, _kernel))
    End Function

    Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
        Return inputShape
    End Function
End Class
```

> 子类化模型必须用 `RegisterLayer("name", layer)` 显式注册子层——VB 没有 Python 的属性拦截。
> 与 PyTorch 的 `nn.Module` 写法一致。

### 已覆盖的组件

| 类别 | 内容 |
|---|---|
| 层 | `Dense`、`Activation`、`Dropout`、`Flatten`、`Reshape`、`Identity`、`Lambda`、`Conv2D`、`MaxPooling2D`、`AveragePooling2D`、`GlobalAveragePooling2D`、`GlobalMaxPooling2D`、`BatchNormalization`、`LayerNormalization`、`Embedding`、`SimpleRNN`、`LSTM`、`GRU`、`Add` / `Subtract` / `Multiply` / `Average` / `Maximum` / `Minimum` / `Concatenate` |
| 损失 | `MeanSquaredError`、`MeanAbsoluteError`、`Huber`、`BinaryCrossentropy`、`CategoricalCrossentropy`、`SparseCategoricalCrossentropy`（均支持 `from_logits`） |
| 指标 | `Accuracy`、`CategoricalAccuracy`、`BinaryAccuracy`、`MeanSquaredErrorMetric`、`MeanAbsoluteErrorMetric`、`MeanMetric` |
| 优化器 | `SGD`（动量 / Nesterov）、`Adam`、`AdamW`、`RMSprop` |
| 回调 | `History`、`EarlyStopping`、`ModelCheckpoint`、`LambdaCallback` |
| 初始化 / 正则 | `GlorotUniform`、`GlorotNormal`、`HeNormal`、`HeUniform`、`RandomNormal`、`RandomUniform`、`Zeros`、`Ones`、`Constant` / `L1`、`L2`、`L1L2` |

### 精度（FP64 / FP32）

默认双精度；单精度通过 `backend.set_floatx("float32")` 或显式 `DType.Float32` 启用：

```vbnet
Keras.backend.set_floatx(Keras.DType.Float32)   ' 之后构造的模型默认 FP32

Dim model = New Keras.Sequential(Keras.DType.Float32, {
    New Keras.layers.Dense(128, "relu"),
    New Keras.layers.Dense(10, "softmax")
})

Dim inputs = Keras.models.Input({784}, dtype:=Keras.DType.Float32)
```

- 权重存放为 `TensorF`；矩阵乘、卷积、池化、softmax 直接走 `ITensorComputeF`（`SIMDTensorF`），
  后端缺失的算子（LeakyReLU / ELU / GELU / Swish / Pow / Slice / Concat）用 `Single()` 主机循环补齐。
- `Fit` / `Predict` 自动把输入与标签转换到模型精度；指标仍以双精度统计。
- `.keras` 的 `config.json` 记录每层 `dtype`，权重统一按双精度数值落盘，加载时再舍入回单精度。
- 同一个模型内不支持双精度与单精度张量混算。

### 存档格式

`Save("model.keras")` 生成一个 **zip 容器**，内含 `config.json`（层结构、编译配置）与
`weights.bin`（双精度小端权重）。格式名 `keras-vb`，与官方 Keras 的 `.keras`（HDF5 权重）**不二进制兼容**，
只保持同样的「容器 + 配置 + 权重」结构。子类化模型请用 `SaveWeights` / `LoadWeights` 只保存权重。

### 边界

- 精度默认双精度，可用 `keras.backend.set_floatx("float32")` 或显式 `dtype` 切换到单精度；半精度 `TensorH` 尚未接入。
- 卷积只支持整数 `strides`、`valid` / `same` 补边、`groups=1`，不支持 dilation。
- 循环层不支持 `stateful` / `Bidirectional`；`LSTM` / `GRU` 固定使用 Keras 默认门激活。
- 样本权重、学习率调度器、`tf.data` 式数据集适配器尚未提供。

### 测试

```bash
dotnet run --project TensorFlow/test/TensorFlowKerasTests.vbproj -c Debug
```

测试覆盖梯度校验（中心差分）、XOR 收敛、函数式/共享层、卷积分类、BatchNorm/LayerNorm、
Embedding、SimpleRNN/LSTM/GRU 序列任务、`.keras` 往返，以及 FP32 的 dtype 分派、XOR、
卷积、LSTM、函数式与存档往返；报告写入 `tensorflow-keras-test-report.json`。

## 实现要点

- **数值算子与反向传播分离**：`ITensorCompute` 只提供纯数值算子（含为 ReLU 系反向传播准备的 `Heaviside` 掩码算子），因此下游的深度学习模块既可以把算子整体下放到 GPU，也可以在这些算子的最底层之上手写反向传播。
- **托管实现的取舍**：缺少原生框架级别的 kernel 融合与显存管理优化，因此超大模型训练性能不及原生框架；但作为**可调试、可嵌入、零部署成本**的数值引擎，它对教学、小模型与嵌入式场景非常合适。
- **与 `ILCudaTensor` 的关系**：`ILCudaTensor` 实现了本包定义的 `ITensorCompute` 接口，并继承 `TensorComputeBase` 作为 CPU 兜底——因此在本包之上注册一次 CUDA 后端，所有 Tensor / Math / nn 运算即可透明地切到 GPU。

## 包信息

- Assembly：`Microsoft.VisualBasic.MachineLearning.TensorFlow`
- TargetFramework：`net10.0`
- Tags：`scibasic;tensor;numpy;numerical;computation-engine;activation-functions;simd`
- 许可：GPL-3.0-or-later
