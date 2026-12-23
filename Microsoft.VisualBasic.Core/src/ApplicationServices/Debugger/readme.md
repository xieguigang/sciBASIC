# 文档中使用的调试相关自定义属性详解
这篇 `DebugAudit.vb` 源码（VB.NET 模块）里，真正用到的**自定义属性**（Attribute）共 5 个。它们可以分为两类：
- **编译控制类**：`Conditional`（决定方法调用在 Release 版是否被编译器删除）
- **调用方信息类**：`CallerArgumentExpression`、`CallerFilePath`、`CallerLineNumber`、`CallerMemberName`（由编译器在调用处自动注入诊断信息）
> 顺带说明：文档注释里的 `<see cref="..."/>`、`<param>`、`<remarks>` 等是 **XML 文档标签**，不是自定义属性，下文不展开。
---
## 1. `<Conditional("DEBUG")>` — 条件编译属性
`System.Diagnostics.ConditionalAttribute`，在 VB 中写作 `<Conditional("DEBUG")>`。
**作用**：只有当**调用方项目**定义了 `DEBUG` 条件常量（即 Debug 配置）时，对该方法的调用才会被编译进程序；Release 编译时，编译器会把**所有调用点直接删除**（方法本身还在，但没人调用它，参数表达式也不会被求值）。
**文档中的使用位置**：
| 方法 | 说明 |
|---|---|
| `Capture(value, <CallerArgumentExpression> name)` | 变量快照 |
| `Snapshot(ParamArray vars)` | 整体替换变量快照 |
| `Check(condition, msg, expr, ...)` | 条件检查 |
**文档中特别注明的一个要点**（代码注释原文）：`<Conditional("DEBUG")>` 标记的函数在 Release 模式下**永远不会被调用**，因此它虽然适合普通 VB.NET 程序内部做调试，但**无法作为公开 API 提供给脚本解释器之类的宿主**（脚本里调用它不会生效）。所以模块额外定义了一个**同名但不带** `Conditional` 的公开重载：
```vb
Public Sub Capture(name As String, val As Object)
```
专门给脚本解释器使用，参数顺序（`name` 在前）也与调试重载不同，二者构成合法重载。
**配合的约束**：`Conditional` 只能用于 `Sub`（无返回值）方法，这也是为什么 `Test`、`Require`、`AreEqual` 这些返回 `Boolean` 的函数**没有**打这个标记 —— 它们的文档注释明确说明“在发布版本中不会被编译器消除，可用于运行时（包括 Release）动态决定后续逻辑”。
---
## 2. `<CallerArgumentExpression("value")>` — 表达式原文捕获
`System.Runtime.CompilerServices.CallerArgumentExpressionAttribute`，只能加在 `Optional` 的 `String` 参数上。
**作用**：编译器把**实参表达式的源代码原文**（以字符串形式）自动填入该参数。典型例子（文档中的 `<example>`）：
```vb
DebugAudit.Capture(Someone.Talk)
' 编译器等价于传入 name = "Someone.Talk", value = Someone.Talk 的值
' captures("Someone.Talk") = "blablabla"
```
**文档中的使用位置**（每个方法对应的“表达式”参数）：
| 方法 | 标注的参数 | 捕获内容 |
|---|---|---|
| `Capture` | `name`（对应 `value`） | 变量名/表达式原文 |
| `Check` / `Test` / `Require` | `expr`（对应 `condition`） | 被检查的条件表达式原文 |
| `AreEqual` | `expr`（对应 `actual`） | 实际值表达式原文 |
| `CheckThrows` | `expr`（对应 `code`） | 代码段表达式原文 |
| `V` | `name`（对应 `value`） | 用于 `Snapshot` 参数的元组名 |
**配合的防御式写法**：通过反射、委托或其他语言调用时编译器可能不注入值（得到 `Nothing`），所以源码里做了兜底：
```vb
If String.IsNullOrEmpty(name) Then Return          ' Capture 里忽略空名字
Return (If(name, "<unknown>"), value)               ' V 里用 <unknown> 兜底
Dim expression As String = If(String.IsNullOrEmpty(expr), "<unknown>", expr)  ' FailureOf 里
```
`FailureOf` 用它拼出 `Assertion failed: {expression}` 这样的失败消息。
---
## 3. `<CallerFilePath>` — 源文件路径
`CallerFilePathAttribute`，编译器自动传入**调用点所在源文件的完整路径**。在文档中统一作为 `Optional sourceFile As String = Nothing` 参数，被 `Check`、`Test`、`Require`、`AreEqual`、`CheckThrows`、`Watch`、`Mark` 七个方法使用，最终写入 `DebugAuditEvent.SourceFile` 或传给 `DebugAuditScope`。
---
## 4. `<CallerLineNumber>` — 调用行号
`CallerLineNumberAttribute`，编译器自动传入**调用点的源代码行号**。文档中统一声明为 `Optional line As Integer = -1`（`-1` 是未注入时的兜底值），与 `CallerFilePath` 配套使用于相同的七个方法，写入 `DebugAuditEvent.Line`。
---
## 5. `<CallerMemberName>` — 调用方成员名
`CallerMemberNameAttribute`，编译器自动传入**调用点所在的成员名**：在方法体内是方法名，在属性/事件访问器里是属性/事件名，在构造函数里是 `.ctor`/`.cctor`。文档中声明为 `Optional callee As String = Nothing`，用于相同的七个方法，写入 `DebugAuditEvent.Member`（或 `DebugAuditScope.Caller`）。
---
## 三个调用方信息属性的共同注意事项
1. **必须是 `Optional` 参数且带默认值** —— 否则编译器无法静默注入（文中所有调用点都只显式传 `condition`/`msg` 等，不传这些诊断参数）。
2. **注入发生在“调用点”**，所以诊断信息反映的是**谁调用了 DebugAudit**，而不是 DebugAudit 内部。
3. **被编译期替换**：只有在源码直接调用时才注入；经反射/委托调用则拿到默认值，代码中已有 `IsNullOrEmpty` 等兜底判断。
---
## 五个属性如何协同工作（以断言失败为例）
```vb
<Conditional("DEBUG")>
Public Sub Check(condition As Boolean, Optional msg As String = Nothing,
                 <CallerArgumentExpression("condition")> Optional expr As String = Nothing,
                 <CallerFilePath> Optional sourceFile As String = Nothing,
                 <CallerLineNumber> Optional line As Integer = -1,
                 <CallerMemberName> Optional callee As String = Nothing)
```
调用 `DebugAudit.Check(orders.Count > 0, "订单不能为空")` 且失败时，`FailureOf` 利用这些自动注入的信息构造一条完整的 `DebugAuditEvent`：
- `Expression = "orders.Count > 0"`（来自 `CallerArgumentExpression`）
- `Message = "订单不能为空 (orders.Count > 0)"`
- `SourceFile` / `Line` / `Member`（来自三个 Caller 属性）→ 事件表格里以 `ShortLocation` 显示
- `Kind = Assertion`、`Level = WRN`、`Succeeded = False`
而在 Release 编译时，由于 `<Conditional("DEBUG")>`，这行 `Check` 调用会被整体移除 —— 正如模块 `<remarks>` 所说：“条件成立的成功路径上面不会分配内存、不会加锁，也不会产生任何日志输出，因此在调试版本的程序之中可以放心地在热路径上面使用”。