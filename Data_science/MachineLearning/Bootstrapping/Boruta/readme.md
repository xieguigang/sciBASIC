## Boruta 是什么
**Boruta 是一种基于随机森林的"全相关特征选择"（all-relevant feature selection）算法，其核心机制是通过引入"影子特征"（shadow features）作为随机性基准，在多次迭代中用统计检验判断每个特征的重要性是否显著优于随机噪声。** 该算法由 Miron B. Kursa 提出（R 语言包首发于 2010 年的 Journal of Statistical Software 论文），后来由 Daniel Homola 等人移植为 Python 版本 BorutaPy，并收录于 scikit-learn-contrib 项目。
需要先澄清一个常见误解：Boruta 与传统特征筛选的目标并不相同。大多数方法（如 Lasso、RFE）寻找的是"最小最优"（minimal optimal）子集——即在某个模型下误差最小的最精简特征组合；而 Boruta 寻找的是"所有携带预测信息"的特征，哪怕它们之间存在冗余。因此它的定位更接近于"理解数据生成机制"的探索性分析工具，而不仅是压缩特征数量的手段。
## 核心思想：影子特征
Boruta 的判断标准非常直观：**如果一个特征的重要性显著高于"它的随机打乱版本"，那它才真正携带信息。**
具体做法是：对原始数据集 X 中的每一列特征，随机打乱其取值顺序（permutation），生成一列"影子特征"。由于打乱破坏了特征与目标变量之间的关联，影子特征本质上就是纯随机噪声。将影子特征与原始特征拼接成维度翻倍的新数据集，再训练随机森林并计算所有特征的重要性得分。
这样，影子特征中的最高重要性分数就成了一个"随机性上限"——任何原始特征若想被认定为重要，必须在统计上显著超越这个上限。
不过单次比较可能存在侥幸（比如某次随机打乱恰好效果不佳），因此 Boruta 引入了第二个核心机制：**迭代 + 二项分布检验**。每次迭代都重新生成影子特征并记录每个原始特征是否"命中"（importance 高于影子特征最大值），多次迭代后用二项分布来判定命中次数是否显著偏离 50% 的随机概率。
## 算法流程
```mermaid
flowchart TD
    A[原始特征 X] --> B["对每列特征随机打乱<br/>生成影子特征"]
    B --> C["拼接为 2 倍维度数据集<br/>X_shadow = [X, X_shuffled]"]
    C --> D["训练随机森林<br/>计算所有特征的重要性"]
    D --> E["计算每个特征的 Z-score<br/>并记录影子特征最大 Z-score (MZSA)"]
    E --> F{"原始特征 Z-score<br/>是否显著高于 MZSA？"}
    F -- 显著高于 --> G[标记为 Confirmed 重要]
    F -- 显著低于 --> H[标记为 Rejected 不重要<br/>并从数据集中移除]
    F -- 无法判定 --> I[保持 Tentative 待定]
    G --> J{是否所有特征已判定<br/>或达到最大迭代次数？}
    H --> J
    I --> J
    J -- 否 --> B
    J -- 是 --> K[输出结果：<br/>Confirmed / Tentative / Rejected]
```
### 关于 Z-score 的计算
在随机森林中，特征重要性通常用"精度平均下降"（Mean Decrease Accuracy）衡量——即打乱该特征后模型性能下降的幅度。Boruta 使用的 Z-score 定义为：
$$Z = \frac{\text{重要性得分的均值}}{\text{重要性得分的标准差}}$$
即各树中该特征重要性的均值除以其标准差，衡量的是重要性的稳定性。
### 关于二项分布的判定
每次迭代中，"某个原始特征的 Z-score 高于影子特征最大 Z-score" 记为一次"命中"（hit）。在特征完全不携带信息的零假设下，命中概率应为 0.5。经过 n 次迭代后，命中次数近似服从二项分布 B(n, 0.5)。据此设定三类判决区域：
| 判定结果 | 含义 | 后续处理 |
|---------|------|---------|
| **Confirmed（确认重要）** | 命中次数落入二项分布右侧拒绝域，重要性显著高于随机 | 保留 |
| **Tentative（待定）** | 命中次数处于中间区域，无法拒绝也无法接受零假设 | 建议保留或结合其他方法复核 |
| **Rejected（拒绝）** | 命中次数落入左侧拒绝域，重要性不高于随机噪声 | 剔除 |
DataCamp 的教程中可视化了这一判定：蓝色箱线图为影子特征的 Z-score 分布，绿色为 Confirmed 特征（均高于影子最大值），红色为 Rejected 特征（均低于影子最大值）。
## Python 实现（BorutaPy 示例）
BorutaPy 遵循 scikit-learn 的 API 风格，但**仅接受 numpy 数组而非 pandas DataFrame**，使用 `.values` 转换即可：
```python
import pandas as pd
from sklearn.ensemble import RandomForestClassifier
from boruta import BorutaPy
# 读取数据并转为 numpy 数组
X = pd.read_csv('train_X.csv', index_col=0).values
y = pd.read_csv('train_y.csv', header=None, index_col=0).values.ravel()
# 定义基学习器（随机森林）
rf = RandomForestClassifier(
    n_jobs=-1,
    class_weight='balanced',
    max_depth=5
)
# 定义 Boruta 特征选择器
# n_estimators='auto' 会根据数据规模自动确定树的数量
feat_selector = BorutaPy(
    rf,
    n_estimators='auto',
    verbose=2,
    random_state=1,
    max_iter=100   # 最大迭代次数，默认 100
)
# 拟合并执行特征选择
feat_selector.fit(X, y)
# 查看布尔掩码（Confirmed 特征为 True）
print(feat_selector.support_)
# 查看特征排名（1 为最重要，被拒绝的特征排名靠后）
print(feat_selector.ranking_)
# 直接对 X 做筛选变换
X_filtered = feat_selector.transform(X)
```
关键参数说明：`n_estimators='auto'` 会依据特征数量自动调整森林规模；`max_iter` 控制迭代上限，若所有特征提前被判定则自动停止。对于回归任务，将 `RandomForestClassifier` 替换为 `RandomForestRegressor` 即可。
## 优缺点分析
**优势**：无需假设数据分布，对非线性关系和特征交互天然敏感；自动生成随机性基准，避免了人为设定重要性阈值的主观性；输出三类判定结果（而非简单的保留/剔除二分），信息量更大；适合高维数据（如基因表达谱中动辄数千个基因）的探索性筛选。
**局限与注意点**：
- **计算成本较高**：每轮迭代都要训练一次随机森林，特征数和样本量大时耗时显著。
- **对高相关特征的处理**：多个高度相关的特征之间会"分摊"重要性，导致单个特征的 Z-score 被稀释，可能被误判为 Tentative 或 Rejected。实践中建议先做共线性检查或聚类去冗余。
- **结果依赖随机森林**：作为 wrapper 类方法，基学习器的超参数（如 `max_depth`、`n_estimators`）会影响重要性估计的稳定性。
- **启发式本质**：Boruta 的性能没有理论保证，官方也建议多次运行并观察结果的一致性。
**适用场景与替代方案**：当目标是"找出所有与目标相关的特征"（如生物标志物发现、机理探索）时，Boruta 非常合适；如果只追求"最小充分特征集"以优化模型性能，则 Permutation Importance、递归特征消除（RFE）或 L1 正则化往往更直接、更快。此外，Boruta SHAP 将影子特征思想与 SHAP 值结合，在解释性和稳健性上有所增强，可作为进阶替代。
**一句话总结**：Boruta 通过"影子特征提供随机基准 + 多轮迭代 + 二项分布统计检验"的三段式设计，把特征选择从启发式打分升级为假设检验问题，尤其适合需要严格区分"真信号"与"随机噪声"的高维探索性任务。

## VB.NET API 使用说明

本目录中的 `BorutaFeatureSelector` 是上述算法的 sciBASIC# 实现，位于命名空间 `Microsoft.VisualBasic.MachineLearning.Bootstrapping.Boruta`，随 `Bootstrapping.vbproj` 自动编译。

```vbnet
Imports Microsoft.VisualBasic.MachineLearning.Bootstrapping.Boruta

' x 为 [样本, 特征] 布局的矩阵，y 为响应向量
Dim selector As New BorutaFeatureSelector(
    maxIter:=100,
    nEstimators:=50,
    alpha:=0.05R,
    randomState:=1,
    task:=BorutaTask.Auto,
    twoStepCorrection:=True)

selector.Fit(x, y, New String() {"gene1", "gene2", "gene3"})

Dim support As Boolean() = selector.Support           ' 仅 Confirmed 特征
Dim ranking As Integer() = selector.Ranking           ' 1=Confirmed, 2=Tentative, 3..=Rejected
Dim decisions As BorutaDecision() = selector.Decisions
Dim z As Double() = selector.ZScores
Dim filtered As Double()() = selector.Transform(x)    ' 默认仅保留 Confirmed
```

`FitTransform(x, y)` 可在一次调用中完成拟合并返回筛选后的矩阵；将 `IncludeTentative` 设为 `True` 后，`Transform` 会同时保留 Tentative 特征。结果属性还包括 `SupportWithTentative`、`Importances`、`Hits`、`Iterations`、`ZScoreHistory` 以及 `ShadowMaxZScores` / `ShadowMeanZScores`。

### 参数与行为

| 参数 | 默认值 | 说明 |
|------|--------|------|
| `maxIter` | 100 | 最大迭代次数；全部特征判定后提前停止 |
| `nEstimators` | 50 | 每轮采样的单树森林数量，用于估计重要性均值与标准差 |
| `alpha` | 0.05 | 二项检验显著性水平 |
| `randomState` | 无 | 设置后同时固定影子列洗牌与随机森林的全局随机源 |
| `task` | `Auto` | `Auto` 将不超过三个类别的整数标签识别为分类，其余为回归 |
| `twoStepCorrection` | `True` | 对 Tentative 特征追加"低于影子均值"的第二轮二项检验 |

### 实现限制

- 基学习器复用 `RanFog`：分类最多支持三个类别，超过三个类别会抛出 `NotSupportedException`。RanFog 的信息增益/Gini 损失把特征值当作类别下标，因此仅在所有特征都是 `0/1/2` 离散编码时启用；其他情况（含连续特征）分类任务自动回退到均方误差损失，标签仍按类别索引编码。
- 为获得逐树重要性，每棵树通过一次 `max_tree = 1` 的 `RanFog.Run` 采样，因此计算成本随迭代数 × 树数线性增长；可用 `MaxBranch`、`Mtry` 控制单树规模。
- `randomState` 会调用 `RandomExtensions.SetSeed` 重置全局随机源，请在单线程场景使用以避免相互干扰。
- 高度相关的特征会分摊重要性，可能被判为 Tentative；建议先做共线性检查。