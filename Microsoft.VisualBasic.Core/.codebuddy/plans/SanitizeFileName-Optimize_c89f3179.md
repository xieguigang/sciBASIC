---
name: SanitizeFileName-Optimize
overview: 重写 `PathExtensions.SanitizeFileName` 内部实现：用单次向量化扫描替代 20 余次 `StringBuilder.Replace` 与逐次新建正则，并补齐 Windows 文件名规则（控制字符、尾部空格/点、保留设备名、长度截断），保持公开签名、默认参数与 ExportAPI 名称完全不变。
todos:
  - id: rewrite-core-scan
    content: 重写 SanitizeFileName 核心：预计算非法字符表并用 IndexOfAny 单次扫描替换，含 0x00-0x1F 控制字符
    status: completed
  - id: nicename-and-tail
    content: 实现 niceName 空白折叠与占位符相邻空格清理、尾部空格与点裁剪
    status: completed
    dependencies:
      - rewrite-core-scan
  - id: windows-rules
    content: 实现保留设备名规避与 255 字符截断（保留扩展名、不切断代理对），并修正 XML 注释
    status: completed
    dependencies:
      - rewrite-core-scan
  - id: console-test
    content: 用 [skill:scibasic-cli-framework] 在 test 工程新增 pathSanitizeTest.vb 与 --sanitize 入口，以 DebugAudit 记录断言
    status: completed
    dependencies:
      - nicename-and-tail
      - windows-rules
  - id: equivalence-benchmark
    content: 补充旧实现等价性对比与新旧性能基准，用 DebugAudit.Watch/SaveReport 输出测试报告
    status: completed
    dependencies:
      - console-test
---

## 用户需求

优化 `PathExtensions.SanitizeFileName`（当前第 482–530 行），这是一个把任意字符串（如 FASTA 标题、URL、变量名）转换为合法 Windows 文件名的工具函数。

## 产品概述

保持函数对外行为与调用方式不变，重写其内部实现：由"十余次 `StringBuilder.Replace` + 每次新建正则"改为"一次向量化扫描"，同时补齐 Windows 文件名合法性规则，使输出在任何情况下都能被 Windows 正确接受。

## 核心功能

- **非法字符替换**：`\ / : * ? " < > | &` 以及新增的 `0x00–0x1F` 控制字符，统一替换为指定占位符（默认 `_`，支持多字符串占位符）。
- **alphabetOnly 模式**：额外清理常见标点 `()[]+-~!@#$%^&=;',`，但保留中文等非 ASCII 字符（不破坏 `AsVBIdentifier` 等既有调用）。
- **niceName 模式**：把连续空白压缩为单个空格，并去掉占位符两侧多余空格，使生成的名字更可读。
- **Windows 专属兜底**：去除结尾的空格与点；命中 `CON/PRN/AUX/NUL/CLOCK$/COM1-9/LPT1-9`（含带扩展名形式）时自动加前缀规避；结果超长时截断到 255 字符并保留扩展名。
- **健壮性**：占位符为空时回退 `_`；输入为空返回空串；清理后为空时给出安全兜底值。
- **视觉/使用效果**：函数签名、默认参数、导出名、正常输入的输出结果与现状逐字符一致；仅在原本就会产生非法文件名的场景（控制字符、尾部点/空格、保留名、超长）才产生新的、更安全的结果。

## 技术栈

- 语言/运行时：VB.NET，`net10.0`（`src\Core.vbproj`，`AssemblyName = Microsoft.VisualBasic.Runtime`，`RootNamespace = Microsoft.VisualBasic`）
- 目标文件：`src\Extensions\IO\Extensions\PathExtensions.vb`（Module `PathExtensions`）
- 测试：`test\test.vbproj`（控制台 Exe，`RunCLI` 分发 `<ExportAPI("--xxx")>` 入口），断言与报告使用 `src\ApplicationServices\Debugger\DebugAudit.vb`（`AreEqual` / `Test` / `Watch` / `SaveReport`）
- 不引入新依赖；不使用 `StringReplace`（其内部为 `Regex.Matches` 逐匹配替换，开销高）

## 实现方案

核心思路：把"多次全串扫描"改为"一次扫描 + 零分配快路径"。

1. **预计算非法字符表**（Module 级 `Private ReadOnly`，进程内只构建一次）：

- `INVALID_FILENAME_CHARS` = `0x00–0x1F` + `ILLEGAL_FILENAME_CHARACTERS` 的字符集
- `INVALID_FILENAME_CHARS_ALPHA` = 上者 + `"()[]+-~!@#$%^&=;',"`（构建时去重）
- `RESERVED_DEVICE_NAMES` = `HashSet(Of String)(StringComparer.OrdinalIgnoreCase)`，包含 `CON/PRN/AUX/NUL/CLOCK 与 `COM1..COM9`、`LPT1..LPT9`

2. **单次扫描替换**：用 `str.IndexOfAny(invalidChars, startIndex)`（.NET 8+ 内部走 `SearchValues` 向量化）定位下一个非法字符，仅把"命中片段"写入 `StringBuilder`；`IndexOfAny` 返回 -1 时直接返回**原字符串实例**（无任何分配）。整体 O(n)，仅当确实存在非法字符时才分配一次 `StringBuilder`（容量预置 `str.Length + 16`）。
3. **niceName 收尾**：先折叠空白（一次扫描，`Char.IsWhiteSpace` 判定），再对占位符两侧的空格做一次 `StringBuilder.Replace`（`" " & normAs` / `normAs & " "`），语义上等价于旧实现，但不再触发正则引擎；当 `normAs` 本身是空白时跳过该步避免自噬。
4. **Windows 兜底链**（顺序固定）：`TrimEnd(" ", ".")` → 保留设备名规避（取首个 `.` 之前的主干做大小写不敏感比对，命中则前置 `normAs`）→ 长度截断（≤255，保留最后一个扩展名，避免在代理对中间切断）。
5. **兼容性约束**：两个 `SanitizeFileName` 重载的签名、默认参数（含 `niceName` 默认值不一致这一现状）、`<ExportAPI("NormalizePathString")>` 名称、`ILLEGAL_PATH_CHARACTERS` / `ILLEGAL_FILENAME_CHARACTERS` 两个 `Public Const` 内容全部保持不变；不合并重载。

性能与可靠性：热路径（无非法字符）从"1 次 StringBuilder 分配 + 20 次全串 Replace"降为"1 次向量化 `IndexOfAny`"，字符串长度 n 时复杂度 O(n)，常数显著降低；`HttpGet`/`NetFile`/`SigmaDifference` 等以标题批量命名的调用点直接受益。失败模式可预期：占位符为空/null 时回退 `_`（旧实现会抛 `ArgumentException`，属健壮性修复）。

## 实现要点（执行注意）

- 只改 `PathExtensions.vb` 一个文件即可，其余 6 个内部调用点与 2 个外部工程调用点零改动；不要顺带重构 `Long2Short` / `PathIllegal`。
- VB 中 `Char()` 字段用 `Private ReadOnly` 在 Module 内声明；字符串常量中的双引号写作 `""`；避免在字段初始化里做 IO 或抛异常的操作。
- 语义差异需在 XML 注释中写明：旧实现是"先做占位符相邻空格替换、再折叠 `\s+`"，新实现是"先折叠空白、再去相邻空格"，仅"占位符前有多个连续空格"这一边界情形结果更规整（更正确）。
- 更新 `alphabetOnly` 的 `<param>` 注释（现注释声称只保留 `[A-Za-z0-9_.]`，与实际行为不符），并同步文件头 `Summaries` 中的函数清单。
- 日志：不新增运行时日志；测试用 `DebugAudit` 记录断言与耗时，报告写到 test 输出目录，不污染 `src`。

## 架构设计

单文件内的"薄公共门面 + 私有管道"结构，不新增模块、不改变分层：

```mermaid
graph LR
    A["公共重载 1<br/>SanitizeFileName(str, alphabetOnly, replacement, niceName)"] --> C["SanitizeCore<br/>(私有管道)"]
    B["公共重载 2<br/>SanitizeFileName(str, normAs, alphabetOnly, niceName)"] --> C
    C --> D["单次 IndexOfAny 扫描替换<br/>非法字符/控制字符/标点"]
    D --> E["CollapseNiceName<br/>空白折叠 + 占位符相邻空格清理"]
    E --> F["TrimInvalidTail<br/>去尾部空格与点"]
    F --> G["AvoidReservedName<br/>设备名规避"]
    G --> H["TruncateFileName<br/>255 截断并保留扩展名"]
    D -.快路径无命中.-> H
```

## 关键代码结构

```
Public Const ILLEGAL_PATH_CHARACTERS As String = ":*?""<>|&"
Public Const ILLEGAL_FILENAME_CHARACTERS As String = "\/" & ILLEGAL_PATH_CHARACTERS

' 新增私有成员，公共 API 不变
Private Const MAX_FILENAME_LENGTH As Integer = 255
Private ReadOnly INVALID_FILENAME_CHARS As Char()             ' 0x00-0x1F + ILLEGAL_FILENAME_CHARACTERS
Private ReadOnly INVALID_FILENAME_CHARS_ALPHA As Char()       ' 上者 + 标点集合
Private ReadOnly RESERVED_DEVICE_NAMES As HashSet(Of String)  ' OrdinalIgnoreCase

Private Function SanitizeCore(str As String, normAs As String, alphabetOnly As Boolean, niceName As Boolean) As String
Private Function CollapseNiceName(s As String, normAs As String) As String
Private Function TrimInvalidTail(s As String) As String
Private Function AvoidReservedName(s As String, normAs As String) As String
Private Function TruncateFileName(s As String, maxLength As Integer) As String
Private Function BuildInvalidChars(alphabetOnly As Boolean) As Char()
```

## 目录结构

```
Microsoft.VisualBasic.Core/
├── src/Extensions/IO/Extensions/
│   └── PathExtensions.vb        # [MODIFY] 重写 SanitizeFileName 内部实现：新增 MAX_FILENAME_LENGTH 常量、
│                                #   非法字符/保留名静态表、SanitizeCore 及 5 个私有辅助函数；
│                                #   保留两个公共重载的签名、默认参数、ExportAPI 名称与两个 Public Const；
│                                #   更新 alphabetOnly 的 XML 注释与文件头 Summaries 清单。
└── test/
    ├── Program.vb               # [MODIFY] 新增 <ExportAPI("--sanitize")> 入口，调用 pathSanitizeTest.Run()
    └── test/
        └── pathSanitizeTest.vb  # [NEW] 控制台回归测试：旧算法(LegacySanitize)复制一份用于等价性对比；
                                 #   覆盖快路径同一引用、控制字符、非法字符、多字符占位符、niceName 折叠、
                                 #   尾部空格/点、保留设备名(含 .txt 形式)、255 截断保留扩展名、中文保留、
                                 #   空输入/空占位符兜底；用 DebugAudit.AreEqual/Test 记录断言，
                                 #   DebugAudit.Watch 记录旧/新实现耗时对比，SaveReport 生成测试报告。
```

## Agent Extensions

### Skill

- **scibasic-cli-framework**
- Purpose: 在 `test\Program.vb` 中按 sciBASIC# 约定新增 `<ExportAPI("--sanitize")>` 测试子命令，并确保 `RunCLI` 分发、参数绑定与帮助生成符合框架规范。
- Expected outcome: 可通过 `test.exe --sanitize` 运行 `SanitizeFileName` 的全部回归用例并输出 DebugAudit 报告，且不影响已有 `--jsonl` / `--simd` / `--debugaudit` 等入口。