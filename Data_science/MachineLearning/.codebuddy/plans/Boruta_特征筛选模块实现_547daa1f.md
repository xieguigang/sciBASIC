---
name: Boruta 特征筛选模块实现
overview: 在 Bootstrapping/Boruta 目录中实现基于随机森林的 Boruta 全相关特征筛选器（含影子特征、Z-score、二项检验、Confirmed/Tentative/Rejected 输出），并接入现有 console 审计测试。
todos:
  - id: verify-apis
    content: 使用 [subagent:code-explorer] 复核随机森林、统计与审计 API
    status: completed
  - id: boruta-types
    content: 实现 Boruta 类型定义与统计辅助函数
    status: completed
    dependencies:
      - verify-apis
  - id: selector-core
    content: 实现 BorutaFeatureSelector 核心迭代与判定
    status: completed
    dependencies:
      - boruta-types
  - id: audit-tests
    content: 新增 BorutaAudit 测试并接入 Program.vb
    status: completed
    dependencies:
      - selector-core
  - id: docs-update
    content: 补充 Boruta/readme.md 使用说明与限制
    status: completed
    dependencies:
      - selector-core
  - id: run-audit
    content: 运行 EnsembleAudit 审计并修复问题
    status: completed
    dependencies:
      - audit-tests
      - docs-update
---

## 产品概述

在指定的 Boruta 目录中提供一套可复用的特征筛选方法，依据现有 readme.md 描述的 Boruta 算法，通过影子特征、多轮随机森林重要性评估与统计检验，区分真正携带预测信息的特征、待定特征和随机噪声特征。该功能无界面展示，作为库接口供其他算法流程调用。

## 核心功能

- 接受样本特征矩阵与响应向量作为输入，自动校验数据维度、有限数值、标签合法性等边界条件。
- 每轮为活跃特征生成随机打乱的影子特征，并将原始特征与影子特征合并用于模型评估。
- 基于多棵随机森林树的特征重要性计算均值与标准差的 Z-score，以影子特征最大 Z-score 作为随机基准。
- 使用二项分布检验累计命中与未命中次数，输出 Confirmed、Tentative、Rejected 三类判定。
- 提供特征布尔掩码、包含待定特征的掩码、特征排名、判定结果、Z-score、命中次数和筛选后的特征矩阵。
- 支持回归任务以及二分类、三分类任务，并提供迭代次数、树数量、显著性水平、随机种子、两阶段校正等参数。
- 配套 console 审计测试，使用现有 DebugAudit 机制记录断言并生成测试报告。

## Tech Stack Selection

- 复用现有 sciBASIC# Bootstrapping 库，目标框架为 net10.0，源码语言为 VB.NET。
- `Bootstrapping.vbproj` 为 SDK 风格项目，默认包含 `**\*.vb`，并排除 `test\**`，因此新增 `Boruta\*.vb` 会自动纳入编译，无需修改项目文件或解决方案文件。
- 复用 `Microsoft.VisualBasic.MachineLearning.RandomForests.RanFog` 作为随机森林基学习器，复用 `RandomForests.Data` 承载训练矩阵。
- 复用 `Microsoft.VisualBasic.MachineLearning.Bootstrapping.Ensemble.LabelEncoder` 完成分类标签编码。
- 复用 `Microsoft.VisualBasic.Math.RandomExtensions.SetSeed` 与 `Shuffle` 完成随机种子设置和影子列洗牌。
- 复用 `VBDebugger.Mute` 在训练期间抑制 RanFog 的控制台输出，并在 `Try/Finally` 中恢复原始状态。
- 测试继续使用 `test\EnsembleAudit.vbproj` 与 `DebugAudit`，不新建测试项目。

## Implementation Approach

### 总体策略

实现一个面向调用方的 `BorutaFeatureSelector`。每次迭代先为当前活跃特征生成影子列，合并为双倍宽度矩阵；随后多次训练 `max_tree = 1` 的 RanFog，每次取 `VI` 作为一棵树的 OOB 排列重要性，从而构造逐树重要性矩阵。基于该矩阵计算每个原始特征与影子特征的 Z-score，再按二项分布阈值更新命中、未命中和三类判定，移除已拒绝特征并迭代至全部判定或达到最大迭代次数。

### 关键决策与权衡

- **不修改 RanFog**：`RanFog.VI` 只提供跨树平均值，无法直接计算标准差。通过多次调用单树 RanFog 获取逐树重要性，可以保持修改范围集中在 Boruta 目录；代价是每棵树都会重新创建数据数组， mitigation 是预分配结果缓冲、设置合理默认树数、训练期间静默日志。
- **不使用现有 Binomial 实现**：`Math.Statistics.SpecialFunctions.Binomial` 当前实现返回累积值加一，不适合直接作为精确阈值。Boruta 内部实现私有二项尾概率阈值函数，使用 p=0.5 的 PMF 递推，避免引入不可靠依赖。
- **分类支持范围**：RanFog 的 Information Gain 损失函数面向二分类，Gini 实现内部仅容纳三个类别索引。因此分类任务支持二类和三类，超过三类时抛出明确异常并提示改用回归编码或外部降维策略。
- **随机性控制**：影子列洗牌使用独立 `Random`；若调用方指定随机种子，则调用 `RandomExtensions.SetSeed` 固定 RanFog 使用的全局 ThreadLocal 随机源，并在 API 文档中说明该副作用。
- **输出语义**：`Support` 仅包含 Confirmed；`SupportWithTentative` 包含 Confirmed 与 Tentative；`Ranking` 中 Confirmed 为 1，Tentative 为 2，Rejected 从 3 开始按重要性降序排列。

### 性能与可靠性

- 单轮迭代成本主要来自随机森林建树和 OOB 重要性评估，量级约为 `T * (maxBranch * mtry * n + k * maxBranch * n)`，其中 `T` 为树数，`k` 为活跃特征数，`n` 为样本数。随着 Rejected 特征被移除，后续迭代宽度下降。
- 默认 `nEstimators = 50`、`maxIter = 100`、`alpha = 0.05`，在准确率和耗时之间取得平衡；首版不引入并行，以避免 RanFog 全局随机源竞争和结果不可复现。
- 输入校验包括：X 非空且矩形、每行宽度一致、y 长度匹配、所有数值有限、featureNames 长度匹配、参数范围合法、样本数足够形成 OOB。
- Z-score 标准差接近零时使用极小 epsilon 稳定化；若整棵树重要性全为零，则该轮不产生命中。
- 不修改输入矩阵；输出数组采用防御性副本，避免调用方意外修改内部状态。

## Implementation Notes

- 每棵树训练时使用 `New RanFog With {.max_tree = 1, .max_branch = ..., .mtry = ..., .LF_c = ...}`，`mtry` 默认按 `Sqrt(2k)` 取整并限制在 1 到 2k 之间。
- 训练前保存 `VBDebugger.Mute` 原值并设为 True，训练后在 `Finally` 中恢复，避免污染调用方日志配置。
- 二项阈值计算采用递推 PMF：从 `0.5^n` 开始逐项递推，找到满足右尾概率不大于 alpha 的最小命中数；不使用 `SpecialFunctions.Binomial`。
- 两阶段校正是可选项：若启用，Tentative 特征再次相对于影子特征平均 Z-score 累计命中，并按同一二项阈值剔除显著偏低者。
- 分类标签先由 `LabelEncoder.Fit` 编码为整数索引，再转换为 `Double()`；二类使用 `Information_Gain`，三类使用 `Gini_Index`，回归使用 `Mean_Squared_Error`。
- 测试使用合成数据：强信号加多个噪声特征，避免依赖严格拒绝全部噪声等易波动断言；重点验证输出长度、排名顺序、Transform 维度、固定种子可复现和异常分支。

## Architecture Design

- **公共 API 层**：`BorutaFeatureSelector`、`BorutaTask`、`BorutaDecision` 以及结果属性集合，负责参数配置、拟合、变换和结果暴露。
- **算法核心层**：影子特征生成、逐树重要性采样、Z-score 统计、二项阈值判定、两阶段校正和早停逻辑。
- **数据适配层**：构造 `RandomForests.Data`，完成分类标签编码、损失函数选择和特征名补全。
- **验证审计层**：在现有 console 审计项目中调用 Boruta 测试，使用 `DebugAudit.Test`、`Mark`、`CheckThrows` 和 `SaveReport` 形成报告。
- 数据流：输入校验与标签编码 → 每轮生成影子列并合并 → 单树 RanFog 采样重要性 → 计算 Z-score 与 MZSA → 二项检验更新状态 → 剔除 Rejected → 输出结果。

## Directory Structure

```text
G:\GCModeller\src\runtime\sciBASIC#\Data_science\MachineLearning\Bootstrapping\Boruta\
├── BorutaTypes.vb
│   # [NEW] 定义 BorutaTask、BorutaDecision、参数常量以及结果相关类型。
│   # 负责公开判定语义、任务类型和输出属性结构，供选择器与测试共同使用。
├── BorutaStatistics.vb
│   # [NEW] 实现 Z-score 计算、标准差稳定化、二项尾概率阈值、影子列洗牌等内部辅助函数。
│   # 使用私有递推 PMF，避免依赖存在缺陷的 SpecialFunctions.Binomial。
├── BorutaFeatureSelector.vb
│   # [NEW] Boruta 主算法。负责输入校验、标签编码、迭代训练、逐树重要性采样、命中统计、
│   # 二项检验判定、两阶段校正、早停、Support、Ranking、Transform 等公共接口。
├── readme.md
│   # [MODIFY] 在现有算法说明后追加 VB API 使用示例、参数说明、输出字段和分类限制。
│   # 保留原有 readme 的算法描述，不覆盖已有内容。
└── ..\test\
    ├── BorutaAudit.vb
    │   # [NEW] console 审计测试模块。使用 DebugAudit 记录 Boruta 回归、二分类、三分类、
    │   # 参数边界、Transform、固定种子复现和异常分支的测试结果。
    └── Program.vb
        # [MODIFY] 在 Main 的审计流程中调用 CheckBoruta，复用现有 DebugAudit.SaveReport 生成报告。
```

## Key Code Structures

```
Public Enum BorutaTask
    Auto
    Classification
    Regression
End Enum

Public Enum BorutaDecision
    Confirmed
    Tentative
    Rejected
End Enum

Public Class BorutaFeatureSelector
    Public Sub New(Optional maxIter As Integer = 100,
                   Optional nEstimators As Integer = 50,
                   Optional alpha As Double = 0.05,
                   Optional randomState As Integer? = Nothing,
                   Optional task As BorutaTask = BorutaTask.Auto,
                   Optional twoStepCorrection As Boolean = True)

    Public Function Fit(x As Double()(), y As Double(), Optional featureNames As String() = Nothing) As BorutaFeatureSelector
    Public Function Transform(x As Double()()) As Double()()
    Public Function FitTransform(x As Double()(), y As Double(), Optional featureNames As String() = Nothing) As Double()()
End Class
```

## Agent Extensions

### SubAgent

- **code-explorer**
- Purpose: 在编码前复核 RanFog、RandomForests.Data、LabelEncoder、DebugAudit 和测试项目的精确 API 与调用位置。
- Expected outcome: 确认新增文件不会遗漏接口依赖、不需要修改 .vbproj，并保持与现有 Bootstrapping 测试模式一致。