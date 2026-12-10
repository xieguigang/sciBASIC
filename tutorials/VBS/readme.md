# VBS 脚本教程

本文件夹是 **VBS 脚本引擎**（`vs_solutions\VBS\VBS.vbproj`）的示例脚本集合。本文说明如何运行这些 demo，并以此讲解如何编写可被该引擎执行的 `.vb` 脚本。

> 引擎的实现原理与整体设计见 [`vs_solutions\VBS\README.md`](../../vs_solutions/VBS/README.md)，本文在其基础上补充了**实际编写时会遇到的规则、约束与排错方法**。

---

## 目录

- [1. 快速开始](#1-快速开始)
- [2. 引擎是怎么工作的](#2-引擎是怎么工作的)
- [3. 脚本语法](#3-脚本语法)
  - [3.1 顶层代码语句](#31-顶层代码语句)
  - [3.2 获取命令行参数](#32-获取命令行参数)
  - [3.3 引用外部程序集（#include）](#33-引用外部程序集include)
  - [3.4 Imports 与自动导入](#34-imports-与自动导入)
  - [3.5 类型定义块](#35-类型定义块)
  - [3.6 顶层函数与落位规则](#36-顶层函数与落位规则)
  - [3.7 元组分解](#37-元组分解)
- [4. 编写规则与注意事项](#4-编写规则与注意事项)
- [5. 示例脚本导览](#5-示例脚本导览)
- [6. 排错指南](#6-排错指南)

---

## 1. 快速开始

### 1.1 构建引擎

```bat
cd G:\GCModeller\src\runtime\sciBASIC#
dotnet build vs_solutions/VBS/VBS.vbproj -c Release
```

构建产物输出到 `.nuget\net10.0\`，入口程序为 **`vbs.exe`**。

### 1.2 运行脚本

```bat
cd .nuget\net10.0
vbs.exe G:\GCModeller\src\runtime\sciBASIC#\tutorials\VBS\scripts\tuple\tuple.vb
```

命令行格式为：

```bat
vbs.exe <脚本文件路径> [--参数名=参数值 ...] [--verbose]
```

- 第一个参数必须是脚本文件路径；
- 其后的参数会原样传给脚本（脚本内用 `?"--参数名"` 读取，见 [3.2](#32-获取命令行参数)）；
- `--verbose` 是引擎保留参数：打印**预处理之后生成的完整 VB.NET 代码**，写脚本时排错必用；
- 进程退出码就是脚本 `Main` 的返回值（引擎自动补 `Return 0`）。

### 1.3 在 Visual Studio 中调试

`vs_solutions\VBS\My Project\launchSettings.json` 里已经配置好了启动参数，把 `commandLineArgs` 改成你要跑的脚本路径，直接 F5 即可。

### 1.4 试跑全部示例

示例脚本现在只依赖 `stdlib` / `stdio` 两个标准库（见 [`vs_solutions\libs\readme.md`](../../vs_solutions/libs/readme.md)），
每个 demo 目录里都有一份 vbs 版本，以及等价的 njs 版本和 lua 版本：

```bat
cd .nuget\net10.0
vbs.exe <repo>\tutorials\VBS\scripts\linear_regression\linear_regression.vb
vbs.exe <repo>\tutorials\VBS\scripts\kmeans\kmeans.vb
vbs.exe <repo>\tutorials\VBS\scripts\hierarchical_clustering\hierarchical_clustering.vb
vbs.exe <repo>\tutorials\VBS\scripts\tf-idf\tfidf.vb
vbs.exe <repo>\tutorials\VBS\scripts\word2vec\word2vector.vb
vbs.exe <repo>\tutorials\VBS\scripts\hola_layout\hola_layout.vb
vbs.exe <repo>\tutorials\VBS\scripts\cuda\cuda.vb
vbs.exe <repo>\tutorials\VBS\scripts\spiking_nn\spiking_nn.vb
vbs.exe <repo>\tutorials\VBS\scripts\ensemble\ensemble.vb
vbs.exe <repo>\tutorials\VBS\scripts\mnist_umap\mnist_umap.vb --data=<MNIST dir>
vbs.exe <repo>\tutorials\VBS\scripts\mnist_cnn\mnist_cnn.vb --mnist-data=<MNIST dir>
vbs.exe <repo>\tutorials\VBS\scripts\tuple\tuple.vb
vbs.exe <repo>\tutorials\VBS\scripts\dynamic_type\dynamic_type.vb

cd ..\tools
njs.exe <repo>\tutorials\VBS\scripts\linear_regression\linear_regression.js
...

cd ..\net10.0
lua.exe <repo>\tutorials\VBS\scripts\linear_regression\linear_regression.lua
lua.exe <repo>\tutorials\VBS\scripts\ensemble\ensemble.lua
...
```

> * 所有结果图、结果表、报告都写到脚本所在目录（`here("...")` / `path.join(__dirname, ...)`）；
>   lua 宿主没有 `here()` 这个语法糖，脚本自己在头部用 `System.IO.Path` 拼出脚本目录：
>   `local scriptDir = Path.GetDirectoryName(arg[0])`；
> * `kmeans` / `hierarchical_clustering` / `word2vec` / `tf-idf` / `ensemble` 读取 `tutorials\VBS\data\` 下的示例数据；
> * `mnist_umap` / `mnist_cnn` 在没有 MNIST 数据目录时会自动切换到 `ml.syntheticDigits` 生成的
>   合成数据，因此任何机器上都能跑通（`--data=` / `--mnist-data=` 指定真实数据目录即可切换）；
> * `cuda` 在没有 CUDA 环境时会打印探测报告并回退到 CPU 参考实现；lua 版本只演示设备探测与显存
>   数据往返，自定义内核的翻译（IL / JS AST → CUDA）请参见 `cuda.vb` 与 `cuda.js`；
> * `cuda.js` 的 CPU 对拍参考实现是解释执行的 JavaScript，512×512 需要约 2.7 亿次解释运算，
>   因此该版本改用 96×96 矩阵（GPU api 的用法与 `cuda.vb` 完全一致）；
> * 三个宿主加载标准库的方式不同：vbs 用 `#include "stdlib.dll"`，njs / lua 用
>   `import stdlib from '../../../../.nuget/net10.0/stdlib.dll'`（相对脚本所在目录解析，
>   因此从哪里启动 `njs.exe` / `lua.exe` 都能跑）。

---

## 2. 引擎是怎么工作的

VBS 分三步把一个 `.vb` 文件跑起来：

```
脚本源码
  -> [1] 预处理: 解析 #include、展开 ?"--a" 与元组分解、扫描代码块结构
  -> [2] 组装: 生成固定容器 Namespace DynamicDll / Module Program / Main
  -> [3] Roslyn 内存编译 + 反射调用 Main，全程不落盘
```

固定容器长这样（这三点在引擎里是常量，不要与脚本中的符号重名）：

| 固定项 | 值 |
| --- | --- |
| 命名空间 | `DynamicDll` |
| 模块 | `Program` |
| 入口函数 | `Public Function Main(args As CommandLine) As Integer` |

### 一个完整的 before / after

脚本源码：

```vbnet
#include "abc.dll"

' vbs ./run.vb --a=123 --flag
Dim A As Integer = ?"--a"
Dim B As Boolean = ?"--flag"

Public Class Test
    Public A As Integer

    Public Function ToString() As String
       ' 从外部dll模块 "abc.dll" 文件中导入
       Return ABC.Internal.Seed(A) 
    End Function
End Class

Call console.writeLine(new Test With {.A = A})

' 顶层函数
Public Function HelloWorld As String
    Return "hello world!"
End Function

If B Then
  Call Console.writeLine(HelloWorld())
End If
```

经引擎预处理后（`--verbose` 的实际输出）：

```vbnet
Option Strict Off
Option Explicit On
Option Infer On

Imports Microsoft.VisualBasic.CommandLine
Imports Microsoft.VisualBasic
Imports System.Linq
Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.Data
Imports System.Diagnostics
Imports System.Threading.Tasks
Imports System.Xml.Linq
Namespace DynamicDll
    Module Program

        Public Function Main(args As CommandLine) As Integer
            Dim HelloWorld = Function() As String
                Return "hello world!"
            End Function

            Dim A As Integer = args("--a")
            Dim B As Boolean = args("--flag")
            Call console.writeLine(new Test With {.A = A})
            If B Then
              Call Console.writeLine(HelloWorld())
            End If

            Return 0
        End Function

        Public Class Test
            Public A As Integer

            Public Function ToString() As String
               ' 从外部dll模块 "abc.dll" 文件中导入
               Return ABC.Internal.Seed(A)
            End Function
        End Class
    End Module
End Namespace
```

可以读出三条关键变换：

1. **顶层语句**被搬进 `Main` 的方法体；
2. **顶层函数**被重写成匿名函数（`Dim HelloWorld = Function() ...`）；
3. **类型定义块**原样保留，作为 `Module Program` 的嵌套类型。

---

## 3. 脚本语法

脚本语法与正常 VB.NET 基本一致，差别集中在下面几点。**引擎把你的代码整体塞进一个 `Main` 函数里**，因此凡是"不能写在函数体里"的东西，脚本里也写不了。

### 3.1 顶层代码语句

正规的 VB.NET 要求语句、函数、表达式必须位于某个类型容器（Class / Module / Structure）之内；而 VBS 脚本允许它们**直接写在最顶层**：

```vbnet
' 顶层语句
Dim A As Integer = 123

' 顶层控制流块
For i As Integer = 1 To 10
    Call Console.WriteLine(i)
Next

' 顶层 Using 块（标准库的绘图不需要 Using，这里只是演示语法）
Using plt As New System.IO.StringWriter()
    Call plt.Write("demo")
End Using
```

支持的顶层块结构：`Class` / `Structure` / `Interface` / `Enum`、`Function` / `Sub`、多行 lambda 赋值、`If...End If`、`Select Case`、`Try`、`Using`、`SyncLock`、`With`、`Do...Loop`、`While`、`For...Next`。

### 3.2 获取命令行参数

```vbnet
' 运行: vbs ./run.vb --a=123 --flag
Dim A As Integer = ?"--a"
Dim B As Boolean = ?"--flag"
```

`?"--a"` 在预处理阶段会被替换成 `args("--a")`，也就是引擎生成的 `Main(args As CommandLine)` 中的那个 `args`。因此：

- 参数名要和命令行里写的完全一致（含 `--` 前缀）；
- **顶层变量不能命名为 `args`**，否则会与 `Main` 的参数重名（报 `BC30734`）。

### 3.3 引用外部程序集（#include）

```vbnet
#include "stdlib.dll"
#include "stdio.dll"
#include "D:\libs\MyLib.dll"
```

- 路径可以是**绝对路径**，也可以是**相对路径**；
- 相对路径按下面顺序依次探测，第一个命中的生效：
  1. 脚本文件所在目录
  2. `App.HOME`（即 `vbs.exe` 所在目录）
  3. `App.HOME/libs`
  4. `App.HOME` 的上一级目录下的 `libs`
- 引擎会把命中的路径统一解析为绝对路径，再交给 Roslyn 作为编译引用；
- 被引用的程序集不存在时，`#include` 那一行只是**解析不到**（不会立刻报错），真正使用到其中类型时才会编译失败。

> 本仓库里 `.nuget\net10.0\` 是 `vbs.exe` 的所在目录，示例脚本 `#include` 的那些 `Microsoft.VisualBasic.*.dll` 都放在那里。

### 3.4 Imports 与自动导入

脚本顶层的 `Imports` 语句会被原样保留，并在其后追加引擎的固定导入：

```
Imports Microsoft.VisualBasic.CommandLine
Imports Microsoft.VisualBasic
Imports System.Linq
Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.Data
Imports System.Diagnostics
Imports System.Threading.Tasks
Imports System.Xml.Linq
```

**这张表里没有的命名空间，需要自己在脚本里写 `imports`**。常用但需要显式声明的有：

```vbnet
imports System.Reflection       ' cuda.vb 里反射 MethodInfo 用到了
imports System.Text             ' StringBuilder
imports System.Text.RegularExpressions
imports System.IO
```

脚本里写 `imports` 时大小写随意，引擎按 `Imports`/`Option` 前缀识别（不区分大小写）。

### 3.5 类型定义块

`Class` / `Structure` / `Interface` / `Enum` 会**原样**成为 `Module Program` 的嵌套类型，可以正常实例化、也可以反射：

```vbnet
Public Class PearsonMetrics
    Public Shared Function RowSum(x As Single(), cols As Integer, i As Integer) As Single
        Dim sum As Single = 0.0F

        For k As Integer = 0 To cols - 1
            sum += x(i * cols + k)
        Next

        Return sum
    End Function
End Class

' 顶层语句里可以直接反射它
Dim m As MethodInfo = GetType(PearsonMetrics).GetMethod("RowSum")
```

这一点很有用：脚本里的 `Public Shared` 方法是**真正的静态方法**，能拿到 `MethodInfo`；而顶层函数只能拿到匿名函数（见下节）。`cuda.vb` 正是靠类型定义块 + 反射，把脚本里的 VB.NET 函数交给 IL→CUDA 流水线去反编译的。

### 3.6 顶层函数与落位规则

顶层 `Function` / `Sub` 会被重写为 `Main` 里的**局部匿名函数**：

```vbnet
' 脚本里写
public function rndPos() as FDGVector2
    return New FDGVector2(rnd.NextDouble() * 1000.0, rnd.NextDouble() * 1000.0)
End function

' 生成的代码
Dim rndPos = Function() as FDGVector2
    return New FDGVector2(rnd.NextDouble() * 1000.0, rnd.NextDouble() * 1000.0)
End function
```

既然是局部变量 + 闭包，就受 VB 的"先声明后使用"约束。引擎会**按依赖关系自动决定它们放在 `Main` 的哪个位置**：

| 函数情况 | 落位 |
| --- | --- |
| 不引用任何顶层变量、也不调用别的顶层函数 | 放在 `Main` 最前面（可以写在脚本任意位置，包括最后） |
| 引用了顶层变量 `x` | 放在声明 `x` 的那条语句**之后** |
| 调用了另一个顶层函数 `f` | 放在 `f` **之后** |

所以下面这样写是合法的（`hola_layout.vb` 就是这么写的）：

```vbnet
Dim g As New NetworkGraph
Dim rnd As New Random(12345)

' rndPos 捕获 rnd -> 自动排到 Dim rnd 之后
public function rndPos() as FDGVector2
    return New FDGVector2(rnd.NextDouble() * 1000.0, rnd.NextDouble() * 1000.0)
End function

' addNode 捕获 g、调用 rndPos -> 自动排到 rndPos 之后
public sub addNode(label As String)
    Call g.AddNode(New inode With {.label = label})
End Sub
```

**注意**：如果函数捕获的变量在脚本里声明得比调用点还晚，VB 语义下无解，仍会报 `BC32000`。把变量声明放在前面即可。

### 3.7 元组分解

引擎额外支持一行声明多个变量的元组分解语法（由 `TupleDestructuring` 预处理展开）：

```vbnet
Dim (a, b as double) = (1,2)

console.writeLine(a)
console.writeLine(b)
console.writeLine(a+b)
```

会被展开为临时元组变量 + 逐项赋值（每个 `Dim (...)` 使用互不冲突的临时变量名），所以同一个脚本里可以写多个元组声明。参见 `tuple.vb`。

---

## 4. 编写规则与注意事项

| # | 规则 | 说明 |
| --- | --- | --- |
| 1 | 顶层变量不要叫 `args` | 与生成的 `Main(args As CommandLine)` 参数重名，报 `BC30734` |
| 2 | 顶层函数**参数列表里不要出现带括号的类型** | 例如 `Public Function Sum(x As Single()) As Single` 不会被重写成 lambda，会原样留在 `Main` 里导致编译失败。**需要数组参数时，请把函数放进 `Public Class` 里写成 `Shared` 方法**（见 3.5） |
| 3 | 顶层函数要写在它捕获的顶层变量之后 | 见 3.6；违反时报 `BC32000` |
| 4 | 控制流块必须正确闭合 | `For...Next`、`Do...Loop`、`If...End If` 等；未闭合时引擎会把残留代码兜底输出，但生成的代码位置可能不符合预期 |
| 5 | 需要的命名空间自己 `imports` | 引擎只自动导入 [3.4](#34-imports-与自动导入) 列出的那几个 |
| 6 | 只支持能写进函数体的语法 | 例如不能在顶层再写 `Namespace`、`Module`、属性/字段声明等 |
| 7 | 行尾注释用 `'` | 引擎用 `'` 识别注释；字符串字面量里**不要出现** `'`（例如 `"the 'rapunzel' text"`），否则会被当成注释起点并触发 `BC30004: Character constant must contain exactly one character` |
| 8 | 不需要写 `Return 0` | 引擎会在 `Main` 末尾自动补 `Return 0`；想返回其它退出码就自己写 `Return <n>` |
| 9 | 交错数组字面量要显式声明类型 | `{{1,2},{3,4}}` 会被 VB 解析成**二维数组** `Double(,)`，传给 `Double()()` 参数会报 `BC30414`；请写成 `New Double()() {New Double() {1,2}, New Double() {3,4}}` |
| 10 | 循环变量不要与库函数同名 | 例如 `for each line in ...` 里的 `line` 与标准库的 `plot.line` 冲突，会报 `BC30455: Argument not specified for parameter 'x'`；换名（`op_line` 等）即可 |

上表是 **VB 脚本**的坑；写 **JavaScript 脚本（njs）** 时另外注意：

| # | 注意点 | 说明 |
| --- | --- | --- |
| 1 | 用内置 `here()`，不要自己实现 | `here("a.csv")` / `scriptDir()` / `scriptFile()` / `scriptName()` / `scriptText()` / `scriptLines()` 都是解释器内置全局（与 VBS 的 `Here` 同源），不要再写 `const here = (n) => path.join(__dirname, n)` |
| 2 | CLR 导入必须写全命名空间 | `import Microsoft.VisualBasic.Computing.JSCuda as jscuda from '....dll'` —— 省略 `as` 时别名取命名空间最后一段，等于去导入一个叫 `jscuda` 的命名空间（会报 `has no public types`） |
| 3 | CLR 成员名**大小写敏感** | 脚本里必须写 `k.Name` / `JsCudaHost.translate(...)`；写错大小写会得到 `undefined is not a function` |
| 4 | CLR 返回的数组不是 JS 数组 | `diagnostics()` 之类的 `String()` 返回代理对象，没有 `.join()`；用 `for (const x of result)` 遍历，或自己 push 到 JS 数组 |

---

## 5. 示例脚本导览

每个 demo 目录里都有一份 **vbs** 脚本，以及**等价**的 **njs** 与 **lua** 脚本：三者只使用
`stdlib` / `stdio` 两个标准库的 api，输出与产物一一对应（`stdout.txt` 是 vbs 版本的运行记录，
另外两个版本的数值与之一致）。按"由浅入深"的顺序阅读效果最好：

| demo | vbs / js / lua | 演示内容 | 主要标准库 api |
| --- | --- | --- | --- |
| `tuple` | `tuple.vb` / `.js` / `.lua` | 元组分解后打印，再把元组数据做成表 | `table.fromColumns`、`stats.sum`、`write.csv` |
| `dynamic_type` | `dynamic_type.vb` / `.js` / `.lua` | `Dim` 强类型与 `let` 动态类型，把动态值交给标准库 | `table.fromColumns`、`stats.mean`、`write.csv` |
| `linear_regression` | `linear_regression.vb` / `.js` / `.lua` | 合成数据 → 线性/二次回归 → 预测与残差写回 → 散点+拟合线 → 六种格式报告 | `fit.linear/poly/setPrediction`、`plot.scatter/save`、`report.*` |
| `kmeans` | `kmeans.vb` / `.js` / `.lua` | 读 CSV → kmeans 聚类 → PCA → 散点图 → 导出 CSV | `read.csv`、`cluster.kmeans`、`dimreduce.pcaScore`、`write.csv` |
| `hierarchical_clustering` | `hierarchical_clustering.vb` / `.js` / `.lua` | 读 CSV → 距离矩阵 → `hca`/`hcut` → 与真实物种交叉表 → PCA 散点图 | `table.uniqueRowNames`、`cluster.distanceMatrix/hcut/crossTable` |
| `tf-idf` | `tfidf.vb` / `.js` / `.lua` | TF-IDF 文档距离矩阵 + 热力图 | `nlp.tfidfTable`、`plot.heatmap` |
| `word2vec` | `word2vector.vb` / `.js` / `.lua` | 文本 → word2vec → UMAP → kmeans → 散点图 | `nlp.word2vec`、`dimreduce.umap`、`cluster.kmeans` |
| `hola_layout` | `hola_layout.vb` / `.js` / `.lua` | HOLA 正交布局，45 节点 / 61 边，出图 + 坐标导出 | `net.create/addNode/addEdge/hola/draw` |
| `cuda` | `cuda.vb` / `.js` / `.lua` | **→ AST → CUDA**：脚本内写数学内核（VB 版走 IL 反编译，JS 版走 JS AST 翻译），GPU 上算相关/距离矩阵并与 CPU 对拍；lua 版演示设备探测与显存往返 | `cuda.compile/launch1D/launch2D/read`、`JsCudaHost.translate/launch*` |
| `spiking_nn` | `spiking_nn.vb` / `.js` / `.lua` | LIF 脉冲网络训练 3 类高斯团簇，栅格/火花线可视化 + 报告 | `ml.snnTrain`、`ml.sparkline`、`report.*` |
| `ensemble` | `ensemble.vb` / `.js` / `.lua` | bezdek-Iris（versicolor vs virginica）→ Voting / Bagging / Stacking 三个集成器 → Boruta 特征筛选 → 模型包保存与重载 → 报告 | `ensemble.voting/bagging/stacking/accuracy/boruta/save/load`、`report.*` |
| `mnist_umap` | `mnist_umap.vb` / `.js` / `.lua` | MNIST（或合成数字）→ UMAP 降维可视化 | `read.mnist`、`ml.syntheticDigits`、`dimreduce.umap` |
| `mnist_cnn` | `mnist_cnn.vb` / `.js` / `.lua` | CNN 训练 + CUDA 后端对比 + 逐算子后端表 | `ml.cnnTrainTable/useCuda/cnnOperatorTable` |

> **关于 `ensemble` demo**：数据来自 `tutorials\VBS\data\bezdekIris.csv`。脚本把物种名从行名转成
> `species` 标签列，并按"每 5 个样本留 1 个"切出训练 / 测试集；三个集成器各训练一次后打印训练集与
> 测试集准确率，再用 Boruta 判断四个测量指标里哪些真正有用，最后把投票模型保存成"清单 + CSV"的
> 模型包并重新加载验证。两点提示：`logistic` 与 `xgboost` 只支持**二分类**，`bayes` 需要**离散**特征，
> 因此二分类用 `logistic` + `svm`，多分类用 `svm`（`ensemble.classifiers()` 可以随时查看可用名称）。

> **关于 `cuda` demo**：数学内核写在**脚本自己**里，标准库只提供与业务无关的管线。
> * `cuda.vb`：脚本内 `Public Class PearsonMetrics` 写普通 VB.NET 函数，`cuda.compile(GetType(...).GetMethod("RowSum"))`
>   把方法反编译成 `.cu`；CPU 参考实现在 `Public Class CudaReference`。
> * `cuda.js`：脚本内用**普通 JavaScript 函数**写同一组内核，`jscuda.JsCudaHost.translate(fn)` 把 JS AST
>   翻译成 `.cu`（见 `cuda\JsCuda\README.md`）；其中 `distanceCell` 演示了 `ctx` 写法。
>
> vbs / njs 两个版本都完整演示「翻译 → `.cu` 源码 → NVRTC → GPU 计算 → 与 CPU 对拍」，各自的 CPU 参考实现
> 就是脚本里的同一个函数（JS 直接在宿主上调用它，VB 用 `CudaReference` 的双精度版本）。
>
> **VB 内核的形状约束**：IL 反编译器要求设备函数**单一出口**，并且不支持
> `if ... then 局部变量 = 值` 这种"半截 if"（phi 无法落位）。`cuda.vb` 里的 `DistanceCell`
> 就是为此写成完整 if/else、两条分支都赋值的形式；`CorrelationCell` 则采用"if 里直接 return"的形态。
> JS 侧没有这个限制（JS AST 直接发射，不经过 SSA）。

---

## 6. 排错指南

### 6.1 先看生成的代码

任何"脚本行为不符合预期"的问题，**第一步都是加 `--verbose`**：

```bat
vbs.exe G:\...\hola_layout.vb --verbose
```

它会打印预处理后交给 Roslyn 的完整源码。对照 [第 2 节](#2-引擎是怎么工作的) 的容器结构，就能判断是"我的写法被引擎理解错了"还是"代码本身有错"。

### 6.2 编译失败

编译失败时引擎抛出 `InvalidOperationException: 脚本代码编译失败!`，并附上 Roslyn 的诊断（含生成代码的行号）。常见错误：

| 报错 | 原因 | 处理 |
| --- | --- | --- |
| `BC32000: Local variable 'x' cannot be referred to before it is declared` | 顶层函数捕获了声明在它之后的顶层变量 | 把变量声明移到函数之前（[3.6](#36-顶层函数与落位规则)） |
| `BC30734: 'args' is already declared as a parameter` | 顶层变量命名为 `args` | 改名 |
| `BC30027 / BC30289: 'End Function' expected / Statement cannot appear within a method body` | 顶层函数没被重写成匿名函数（通常是参数列表里出现了数组类型） | 把函数移进 `Public Class` 写成 `Shared` 方法（[规则 2](#4-编写规则与注意事项)） |
| `BC30451: 'Xxx' is not declared` | 缺少 `imports`，或 `#include` 的程序集没找到 | 补 `imports`；确认程序集在 [3.3](#33-引用外部程序集include) 的探测路径里 |
| `BC30414: Value of type 'Double(*,*)' cannot be converted to 'Double()()'` | 交错数组写成了 `{{...},{...}}` 字面量 | 见 [规则 9](#4-编写规则与注意事项) |
| `BC30455: Argument not specified for parameter ...` | 循环变量/局部变量与标准库函数同名（`line`、`image` …） | 见 [规则 10](#4-编写规则与注意事项) |
| `BC30035 / 语法错误` | 顶层出现了不能写进函数体的语法 | 见 [规则 6](#4-编写规则与注意事项) |

### 6.3 代码莫名"消失"

如果脚本跑起来什么都没发生、退出码却是 0，先 `--verbose` 看生成代码里你的语句在不在。通常是某个块没有正确闭合（例如少了 `Next` / `End Function`），导致后续代码被当成了那个块的内容。

---

## 附：一个最小模板

```vbnet
#include "stdlib.dll"
#include "stdio.dll"

imports stdlib
imports stdio

' 读取命令行参数: vbs demo.vb --n=10
Dim n As Integer = ?"--n"

' 生成 n 个样本的合成数据并写成表
Dim values(n - 1) As Double

For i As Integer = 1 To n
    values(i - 1) = i
Next

Dim dataset = table.fromColumns(New String() {"x"}, New Double()() {values}, table.names("sample", n))

Call Console.WriteLine($"n = {dataset.nsamples}, mean = {stats.mean(values)}, sd = {stats.sd(values)}")

' 画图 + 导出
Dim figure = plot.scatter(values, values, title:=Describe(n), xLabel:="x", yLabel:="x")

Call Console.WriteLine(plot.save(figure, here("demo.png")))
Call Console.WriteLine(write.csv(dataset, here("demo.csv")))

' 顶层函数（不捕获任何顶层变量，可以写在任何位置）
Public Function Describe(count As Integer) As String
    Return $"count = {count}"
End Function
```
