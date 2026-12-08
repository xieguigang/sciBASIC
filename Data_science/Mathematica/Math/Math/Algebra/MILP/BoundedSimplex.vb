#Region "Microsoft.VisualBasic::f81e060e3c1742dd833fbff6282f6c8d, Data_science\Mathematica\Math\Math\Algebra\MILP\BoundedSimplex.vb"

    ' Author:
    ' 
    '       asuka (amethyst.asuka@gcmodeller.org)
    '       xie (genetics@smrucc.org)
    '       xieguigang (xie.guigang@live.com)
    ' 
    ' Copyright (c) 2018 GPL3 Licensed
    ' 
    ' 
    ' GNU GENERAL PUBLIC LICENSE (GPL3)
    ' 
    ' 
    ' This program is free software: you can redistribute it and/or modify
    ' it under the terms of the GNU General Public License as published by
    ' the Free Software Foundation, either version 3 of the License, or
    ' (at your option) any later version.
    ' 
    ' This program is distributed in the hope that it will be useful,
    ' but WITHOUT ANY WARRANTY; without even the implied warranty of
    ' MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    ' GNU General Public License for more details.
    ' 
    ' You should have received a copy of the GNU General Public License
    ' along with this program. If not, see <http://www.gnu.org/licenses/>.



    ' /********************************************************************************/

    ' Summaries:


    ' Code Statistics:

    '   Total Lines: 1067
    '    Code Lines: 636 (59.61%)
    ' Comment Lines: 196 (18.37%)
    '    - Xml Docs: 58.16%
    ' 
    '   Blank Lines: 235 (22.02%)
    '     File Size: 42.64 KB


    '     Enum BsStatus
    ' 
    ' 
    '  
    ' 
    ' 
    ' 
    '     Class BsResult
    ' 
    '         Properties: AtUpper, Basis, IsOptimal, Iters, Objective
    '                     ReducedCosts, Status, StatusText, X, Y
    ' 
    '     Class BoundedSimplex
    ' 
    '         Properties: Factorization, Updater
    ' 
    '         Constructor: (+1 Overloads) Sub New
    ' 
    '         Function: ArtCost, BasicLower, BasicUpper, BasisColumn, BasisRows
    '                   CurrentX, EnsureFactorization, LoadWarmStart, MakeResult, NonbasicBoundValue
    '                   NonbasicValue, ObjectiveValue, Phase1, RefactorNow, Refresh
    '                   RunDual, RunPrimal, Solve, SolveBasis, SolveBasisT
    '                   SolveWithBasis, StatusMessage, UnitVector, WorkCost
    ' 
    '         Sub: ApplyBasisChange, BasicBounds, InitializeArtificialSigns, ResetState, SetBounds
    '         Class DualCandidate
    ' 
    '             Properties: dist, g, j, ratio, sigma
    ' 
    ' 
    ' 
    ' 
    ' /********************************************************************************/

#End Region

' ============================================================================
' BoundedSimplex.vb — 有界变量修订单纯形（MILP 节点 LP 引擎）
' ----------------------------------------------------------------------------
' 工作形式：min cᵀx,  A x = b,  l ≤ x ≤ u   （界原生表达，不做下界平移）
'
' 三大职责：
'   1. Phase 1：以"符号人工列"构造可行基
'         artSign(i) = sign(b_i − A_i·v)，v 为非基本变量在其（有限）界上的取值；
'         人工列 = artSign(i)·e_i（无需翻转约束行，矩阵 A/b 保持原样）。
'         人工基目标 = Σ a_i；最优 > tol ⇒ 不可行证书。
'         随后把基本人工逐个换出（"冗余行"的人工留在基中并固定为 0，
'         其行内所有工作列系数为 0，因此永远不会阻塞主元）。
'   2. Phase 2 原始单纯形：Dantzig 定价 + 双侧比值检验（同时看 x→l 与 x→u），
'         进入变量先到对侧界 ⇒ 翻界（bound flip）；否则主元换基。
'         停滞 20 轮切 Bland 防循环（与既有 SimplexSolver 约定一致）。
'   3. 对偶单纯形（长步 + 翻界）：分支改界 / 加割后的热启动重优化。
'         选最大违反的基本变量出基，用 B⁻ᵀe_i 得到 tableau 行 α = wᵀA，
'         按 |d_j| / |α_j| 升序做比率检验；变量到对侧界的距离不足时先翻界。
'
' 基表示：basis(k) ≥ 0 → 工作列；basis(k) < 0 → 人工列 (−1−i)。人工列与工作
' 列索引空间分离，因此追加工作列（割平面松弛列）不会移动人工列下标，
' 热启动基可以跨"加行/加列"复用。
'
' 线性代数全部复用 LinAlg（LU 分解 / 前后代 / 转置求解），不引入新范式。
'
' Copyright (c) 2018 GPL3 Licensed — sciBASIC.NET Foundation
' ============================================================================

Imports Microsoft.VisualBasic.Math.LinearAlgebra.LinearProgramming.IPMCrossover
Imports std = System.Math

Namespace LinearAlgebra.LinearProgramming.MILP

    ''' <summary>有界单纯形状态。</summary>
    Public Enum BsStatus

        Optimal = 0
        Infeasible = 1
        Unbounded = 2
        MaxIter = 3
        NumericFail = 4

    End Enum

    ''' <summary>有界单纯形结果。</summary>
    Public Class BsResult

        Public Property Status As BsStatus
        Public Property StatusText As String
        ''' <summary>工作列取值（长度 = 工作列数）</summary>
        Public Property X As Double()
        ''' <summary>对偶值（长度 = 行数）</summary>
        Public Property Y As Double()
        ''' <summary>约简成本（长度 = 工作列数）</summary>
        Public Property ReducedCosts As Double()
        ''' <summary>基（≥0 工作列，&lt;0 人工列）</summary>
        Public Property Basis As Integer()
        ''' <summary>非基本工作列是否处于上界</summary>
        Public Property AtUpper As Boolean()
        Public Property Iters As Integer
        ''' <summary>内部 min 方向目标值</summary>
        Public Property Objective As Double

        Public ReadOnly Property IsOptimal As Boolean
            Get
                Return Status = BsStatus.Optimal
            End Get
        End Property

    End Class

    ''' <summary>
    ''' 有界变量修订单纯形。实例与一个问题矩阵 (A, b, c, l, u) 绑定；
    ''' 分支只修改 l/u，割平面通过重建实例（行/列追加）+ 热启动基复用。
    ''' </summary>
    Public Class BoundedSimplex

        Private ReadOnly m As Integer
        Private ReadOnly n As Integer
        ''' <summary>行主序缓存（每行连续，行点积 / 矩阵-向量乘 SIMD 友好）</summary>
        Private ReadOnly Arows As Double()()
        ''' <summary>列主序缓存（第 j 行 = A 第 j 列；列提取与 wᵀA_j 点积变为连续访存）</summary>
        Private ReadOnly Acols As Double()()
        ''' <summary>全 1 向量（长度 m），把 "xB += 常数" 形式的更新统一走 AXPY 内核</summary>
        Private ReadOnly xOnes As Double()
        Private ReadOnly b As Double()
        Private ReadOnly c As Double()
        ''' <summary>界数组可被 <see cref="SetBounds"/> 替换（并行 worker 复用同一实例）</summary>
        Private l As Double()
        Private u As Double()

        Private ReadOnly tolP As Double
        Private ReadOnly tolD As Double
        Private ReadOnly pivotEps As Double
        Private ReadOnly rangeEps As Double

        ''' <summary>人工列符号（sign_i·e_i），构造时确定</summary>
        Private ReadOnly artSign As Double()

        ' ---------- 可变状态 ----------
        Private basis As Integer()
        Private inBasis As Boolean()
        Private atUpper As Boolean()
        Private xB As Double()
        Private d As Double()
        Private y As Double()
        Private phaseOne As Boolean
        Private iters As Integer
        Private diagnostic As String = ""

        ' ---------- LU 增量更新状态 ----------
        ''' <summary>
        ''' 基矩阵的产品形式更新器。Refresh 不再每次迭代做 O(m³) 全量分解，
        ''' 而是「换基时 O(m²) 秩 1 修正 + 达到上限/闸门触发时完整重构」。
        ''' </summary>
        Private ReadOnly _lu As LuUpdater
        ''' <summary>建立当前基分解时的基快照；为空表示必须完整重构。</summary>
        Private _factorBasis As Integer()
        ''' <summary>
        ''' 自上次完整重构以来的换基次数。与 <c>_lu.PendingUpdates</c> 比对即可
        ''' 防御式地发现「漏掉某个换基点」：一旦不等就强制完整重构，
        ''' 最坏情况退化为优化前的行为，而不会静默算错。
        ''' </summary>
        Private _basisEdits As Integer = 0

        Public Sub New(A As Double(,), b As Double(), c As Double(), l As Double(), u As Double(),
                       Optional tolP As Double = 0.0000001,
                       Optional tolD As Double = 0.0000001,
                       Optional pivotEps As Double = 0.000000001,
                       Optional rangeEps As Double = 0.000000001,
                       Optional luOptions As LuUpdateOptions = Nothing)

            Me._lu = New LuUpdater(luOptions)

            Me.Arows = MilpKernels.ToRows(A)
            Me.Acols = MilpKernels.TransposeRows(A)
            Me.b = b
            Me.c = c
            Me.l = l
            Me.u = u
            Me.m = A.GetLength(0)
            Me.n = A.GetLength(1)
            Me.tolP = tolP
            Me.tolD = tolD
            Me.pivotEps = pivotEps
            Me.rangeEps = rangeEps

            Me.xOnes = New Double(m - 1) {}

            For i As Integer = 0 To m - 1
                xOnes(i) = 1.0
            Next

            Me.artSign = New Double(Me.m - 1) {}
            InitializeArtificialSigns()
            ResetState()
        End Sub

        Private Sub ResetState()
            basis = New Integer(m - 1) {}
            inBasis = New Boolean(n - 1) {}
            atUpper = New Boolean(n - 1) {}
            xB = New Double(m - 1) {}
            d = New Double(n - 1) {}
            y = New Double(m - 1) {}

            For j As Integer = 0 To n - 1
                ' 非基本初值：优先下界；下界 −∞ 时用上界
                atUpper(j) = Double.IsNegativeInfinity(l(j))
            Next
        End Sub

        ''' <summary>
        ''' 替换界数组并重置可变状态（A/b/c 与行/列缓存不变）。
        ''' 供并行 worker 在同一 <see cref="BoundedSimplex"/> 实例上跨节点复用，
        ''' 避免每节点重新做 O(m·n) 的行/列缓存与人工列符号构造。
        ''' 与串行路径一致：artSign 等派生量保持构造时的语义（界数组以引用方式读取）。
        ''' </summary>
        Friend Sub SetBounds(newL As Double(), newU As Double())
            l = newL
            u = newU
            Call ResetState()

            ' 界数组被替换：跨节点复用同一实例，热启动基来自别的节点，
            ' LU 增量状态必须整体作废（下一次求解前完整重构）
            _lu.Invalidate()
            _factorBasis = Nothing
            _basisEdits = 0
        End Sub

        ''' <summary>
        ''' 计算人工列符号：artSign(i) = sign(b_i − A_i·v)，v 取非基本变量的界值。
        ''' 保证初始人工变量 a_i = artSign(i)·(b_i − A_i·v) ≥ 0，从而人工基原始可行。
        ''' </summary>
        Private Sub InitializeArtificialSigns()
            ' artSign(i) = sign(b_i − (A·v)_i)，v 为非基本变量的初始界值
            ' （行主序矩阵-向量乘，SIMD/缓存友好，替代原来的逐元素列扫描）
            Dim v(n - 1) As Double
            Dim av(m - 1) As Double

            For j As Integer = 0 To n - 1
                v(j) = NonbasicBoundValue(j)
            Next

            Call MilpKernels.MatVecRows(Arows, v, av)

            For i As Integer = 0 To m - 1
                artSign(i) = If(b(i) - av(i) < -tolP, -1.0, 1.0)
            Next
        End Sub

        ''' <summary>非基本变量的初始界值。</summary>
        Private Function NonbasicBoundValue(j As Integer) As Double
            If Double.IsNegativeInfinity(l(j)) Then Return u(j)
            Return l(j)
        End Function

        ''' <summary>非基本工作列的当前取值。</summary>
        Private Function NonbasicValue(j As Integer) As Double
            If atUpper(j) Then Return u(j)
            Return l(j)
        End Function

        ''' <summary>基本变量的界（人工列：Phase1 为 [0,+∞)，Phase2 固定为 [0,0]）。</summary>
        Private Sub BasicBounds(bj As Integer, ByRef lo As Double, ByRef hi As Double)
            If bj >= 0 Then
                lo = l(bj)
                hi = u(bj)
            Else
                lo = 0.0
                hi = If(phaseOne, Double.PositiveInfinity, 0.0)
            End If
        End Sub

        Private Function BasicLower(bj As Integer) As Double
            If bj >= 0 Then Return l(bj)
            Return 0.0
        End Function

        Private Function BasicUpper(bj As Integer) As Double
            If bj >= 0 Then Return u(bj)
            Return If(phaseOne, Double.PositiveInfinity, 0.0)
        End Function

        ''' <summary>人工列成本（Phase1 = 1，Phase2 = 0）。</summary>
        Private Function ArtCost(bj As Integer) As Double
            Return If(phaseOne, 1.0, 0.0)
        End Function

        ''' <summary>
        ''' 工作列在当前阶段的目标系数：Phase 1 的目标是 Σ 人工变量，故工作列成本为 0；
        ''' Phase 2 使用真实目标系数。
        ''' </summary>
        Private Function WorkCost(j As Integer) As Double
            Return If(phaseOne, 0.0, c(j))
        End Function

        Private Function BasisColumn(bj As Integer) As Double()
            Dim col(m - 1) As Double

            If bj >= 0 Then
                ' 列主序缓存下第 bj 列是连续行，直接块拷贝
                Call Array.Copy(Acols(bj), col, m)
            Else
                Dim art As Integer = -1 - bj
                col(art) = artSign(art)
            End If

            Return col
        End Function

        Private Function UnitVector(i As Integer) As Double()
            Dim e(m - 1) As Double
            e(i) = 1.0
            Return e
        End Function

        ''' <summary>当前解的完整工作列取值。</summary>
        Public Function CurrentX() As Double()
            Dim x(n - 1) As Double

            For j As Integer = 0 To n - 1
                x(j) = NonbasicValue(j)
            Next

            For k As Integer = 0 To m - 1
                If basis(k) >= 0 Then x(basis(k)) = xB(k)
            Next

            Return x
        End Function

        ''' <summary>
        ''' 当前基的 LU 分解（在 <see cref="Solve"/> 返回后有效）。
        ''' 割平面推导需要 B⁻ᵀe_i（tableau 行），直接复用该分解，避免重复计算。
        ''' </summary>
        ''' <remarks>
        ''' 引入 LU 增量更新后，内部因子 = 完整分解 + 若干 η 修正，
        ''' 无法用单个 <see cref="LuFactorization"/> 精确表达。因此本属性在
        ''' 存在待应用 η 时<b>强制做一次完整重构</b>，保证返回值恒为当前基的精确分解。
        ''' 内部代码请改用 <see cref="SolveBasisT"/> / <see cref="SolveBasis"/>（纯读），
        ''' 本属性仅保留给外部既有调用方，兼容旧的并行只读语义。
        ''' </remarks>
        Public ReadOnly Property Factorization As LuFactorization
            Get
                If _lu.BaseFactorization Is Nothing OrElse _lu.PendingUpdates > 0 Then
                    If Not RefactorNow() Then Return Nothing
                End If

                Return _lu.BaseFactorization
            End Get
        End Property

        ''' <summary>LU 增量更新器（统计与诊断用；求解路径请勿直接改写其状态）。</summary>
        Friend ReadOnly Property Updater As LuUpdater
            Get
                Return _lu
            End Get
        End Property

        ''' <summary>
        ''' B⁻ᵀ·rhs（tableau 行推导，w = B⁻ᵀe_i）。纯读，可并发调用。
        ''' 语义与优化前的 <c>LinAlg.LuSolveT(fac, rhs)</c> 完全一致。
        ''' </summary>
        Friend Function SolveBasisT(rhs As Double()) As Double()
            Return _lu.SolveT(rhs)
        End Function

        ''' <summary>
        ''' B⁻¹·rhs。纯读，可并发调用。
        ''' 语义与优化前的 <c>LinAlg.LuSolve(fac, rhs)</c> 完全一致。
        ''' </summary>
        Friend Function SolveBasis(rhs As Double()) As Double()
            Return _lu.Solve(rhs)
        End Function

        ''' <summary>内部 min 方向目标值。</summary>
        Private Function ObjectiveValue() As Double
            Dim v As Double = 0.0

            For k As Integer = 0 To m - 1
                Dim bj As Integer = basis(k)

                v += If(bj >= 0, WorkCost(bj), ArtCost(bj)) * xB(k)
            Next

            Return v
        End Function

        ' ====================================================================
        ' 主入口
        ' ====================================================================

        ''' <summary>
        ''' 求解。传入热启动基（可为 Nothing）时复用该基做对偶/原始重优化。
        ''' </summary>
        Public Function Solve(Optional warmBasis As Integer() = Nothing,
                              Optional warmAtUpper As Boolean() = Nothing,
                              Optional maxIter As Integer = 20000) As BsResult

            iters = 0
            phaseOne = False

            If warmBasis IsNot Nothing AndAlso warmBasis.Length = m Then
                If Not LoadWarmStart(warmBasis, warmAtUpper) Then
                    Return MakeResult(BsStatus.NumericFail, "热启动基非法（长度/索引/奇异性校验失败）。")
                End If

                Dim st = RunDual(maxIter)
                If st = BsStatus.Infeasible Then Return MakeResult(st, "LP 不可行（对偶单纯形比值检验无可行换代）。")
                If st = BsStatus.MaxIter Then Return MakeResult(st, "对偶单纯形迭代数超限。")
                If st = BsStatus.NumericFail Then Return MakeResult(st, "对偶单纯形矩阵分解奇异。")

                st = RunPrimal(maxIter)
                Return MakeResult(st, StatusMessage(st))
            End If

            ' ---------- 冷启动：Phase 1 ----------
            Dim p1 = Phase1(maxIter)

            If p1 <> BsStatus.Optimal Then
                Return MakeResult(p1, StatusMessage(p1))
            End If

            Dim st2 = RunPrimal(maxIter)

            If st2 = BsStatus.MaxIter Then
                diagnostic = $"Phase2 原始单纯形迭代超限（{iters} 次），基规模 {m}×{n}"
            End If

            Return MakeResult(st2, StatusMessage(st2))
        End Function

        Private Function StatusMessage(st As BsStatus) As String
            Dim detail As String = If(diagnostic.StringEmpty, "", $"（{diagnostic}）")

            Select Case st
                Case BsStatus.Optimal : Return "最优"
                Case BsStatus.Infeasible : Return "LP 不可行" & detail
                Case BsStatus.Unbounded : Return "LP 无界（存在无阻挡下降射线）" & detail
                Case BsStatus.MaxIter : Return "迭代数超限未收敛" & detail
                Case Else : Return "数值失败（基矩阵奇异）" & detail
            End Select
        End Function

        Private Function MakeResult(st As BsStatus, text As String) As BsResult
            Return New BsResult With {
                .Status = st,
                .StatusText = text,
                .X = CurrentX(),
                .Y = CType(y.Clone(), Double()),
                .ReducedCosts = CType(d.Clone(), Double()),
                .Basis = CType(basis.Clone(), Integer()),
                .AtUpper = CType(atUpper.Clone(), Boolean()),
                .Iters = iters,
                .Objective = ObjectiveValue()
            }
        End Function

        ''' <summary>校验并载入热启动基。</summary>
        Private Function LoadWarmStart(warmBasis As Integer(), warmAtUpper As Boolean()) As Boolean
            Dim hasArtificial As Boolean = False
            Dim seen As New HashSet(Of Integer)()

            basis = CType(warmBasis.Clone(), Integer())
            inBasis = New Boolean(n - 1) {}

            For k As Integer = 0 To m - 1
                Dim bj As Integer = basis(k)

                If bj >= 0 Then
                    If bj >= n Then Return False
                    If Not seen.Add(bj) Then Return False
                    inBasis(bj) = True
                Else
                    Dim art As Integer = -1 - bj

                    If art < 0 OrElse art >= m Then Return False
                    hasArtificial = True
                End If
            Next

            If warmAtUpper IsNot Nothing AndAlso warmAtUpper.Length = n Then
                For j As Integer = 0 To n - 1
                    atUpper(j) = warmAtUpper(j)
                Next
            Else
                For j As Integer = 0 To n - 1
                    If inBasis(j) Then Continue For
                    atUpper(j) = Double.IsNegativeInfinity(l(j))
                Next
            End If

            ' 基本变量的 atUpper 无意义，统一清为 False
            For j As Integer = 0 To n - 1
                If inBasis(j) Then atUpper(j) = False
            Next

            ' 基矩阵必须非奇异。这里的分解结果不再丢弃，而是直接播种 LU 更新器：
            ' 原实现为探测奇异性白做一次 O(m³) 后立刻在 Refresh 里再做一次。
            '
            ' 若热启动基与当前 LU 对应的基逐列相同，且 η 序列没有漂移，
            ' 则基分解完全可复用：基矩阵只依赖 basis 与 A，与 l/u 无关。
            ' 子节点通常携带父节点的当前基，这一步可省掉每节点一次 O(m³) 重构。
            Dim reusable As Boolean =
                _factorBasis IsNot Nothing AndAlso
                _factorBasis.Length = m AndAlso
                SameBasis(basis, _factorBasis) AndAlso
                _basisEdits = _lu.PendingUpdates AndAlso
                Not _lu.NeedsRefactor

            If reusable Then Return True

            Dim fresh As LuFactorization = MilpKernels.LuFactorRows(BasisRows())

            If fresh Is Nothing Then Return False

            If Not _lu.SetBase(fresh) Then Return False

            _factorBasis = CType(basis.Clone(), Integer())
            _basisEdits = 0

            Return True
        End Function

        ''' <summary>逐列比较两个基向量（顺序也必须一致）。</summary>
        Private Shared Function SameBasis(a As Integer(), b As Integer()) As Boolean
            If a Is Nothing OrElse b Is Nothing Then Return False
            If a.Length <> b.Length Then Return False

            For k As Integer = 0 To a.Length - 1
                If a(k) <> b(k) Then Return False
            Next

            Return True
        End Function

        ''' <summary>
        ''' 当前基矩阵（jagged 行形式，供 <see cref="MilpKernels.LuFactorRows"/> 就地消元）。
        ''' 工作列直接从 Arows 行连续取元素，人工列为符号单位列。
        ''' </summary>
        Private Function BasisRows() As Double()()
            Dim rows As Double()() = New Double(m - 1)() {}

            For i As Integer = 0 To m - 1
                rows(i) = New Double(m - 1) {}
            Next

            For k As Integer = 0 To m - 1
                Dim bj As Integer = basis(k)

                If bj >= 0 Then
                    For i As Integer = 0 To m - 1
                        rows(i)(k) = Arows(i)(bj)
                    Next
                Else
                    Dim art As Integer = -1 - bj
                    rows(art)(k) = artSign(art)
                End If
            Next

            Return rows
        End Function

        ''' <summary>
        ''' 刷新分解、基本解、对偶值与约简成本。返回 False 表示数值失败。
        ''' </summary>
        ''' <remarks>
        ''' 三个 O(m·n) 数值段全部改为行主序连续访存 + SIMD：
        '''   1. rhs 修正：rhs = b − A·v（v 为非基本变量的界值，基本列置 0）；
        '''   2. 对偶值 y = B⁻ᵀc_B（LU 转置求解，保持 LinAlg 语义）；
        '''   3. 约简成本 d = c_work − Aᵀy（列主序缓存的行批量点积）。
        ''' 基分解本身由 <see cref="EnsureFactorization"/> 按需提供：
        ''' 换基时 O(m²) 秩 1 修正，翻界/常规迭代直接复用，不再每次 O(m³)。
        ''' </remarks>
        Private Function Refresh() As Boolean
            If Not EnsureFactorization() Then Return False

            ' ---- xB = B⁻¹(b − A·v_nonbasic) ----
            Dim v(n - 1) As Double
            Dim rhs(m - 1) As Double
            Dim av(m - 1) As Double

            For j As Integer = 0 To n - 1
                v(j) = If(inBasis(j), 0.0, NonbasicValue(j))
            Next

            Call MilpKernels.MatVecRows(Arows, v, av)

            For i As Integer = 0 To m - 1
                rhs(i) = b(i) - av(i)
            Next

            xB = _lu.Solve(rhs)

            If xB Is Nothing Then Return False

            ' ---- y = B⁻ᵀ c_B ----
            Dim cB(m - 1) As Double

            For k As Integer = 0 To m - 1
                Dim bj As Integer = basis(k)
                cB(k) = If(bj >= 0, WorkCost(bj), ArtCost(bj))
            Next

            y = _lu.SolveT(cB)

            If y Is Nothing Then Return False

            ' ---- d = c_work − Aᵀy ----
            Dim ay(n - 1) As Double

            Call MilpKernels.MatVecRows(Acols, y, ay)

            For j As Integer = 0 To n - 1
                d(j) = WorkCost(j) - ay(j)
            Next

            Return True
        End Function

        ''' <summary>
        ''' 保证 <see cref="_lu"/> 精确对应于当前 <c>basis</c>。
        ''' </summary>
        ''' <remarks>
        ''' 基分解只依赖 <c>basis</c> 与 A，与 l/u 无关，因此：
        '''   · 翻界（bound flip）不换基 → 完全复用，无需任何 O(m) 工作；
        '''   · 换基 → 换基点已通过 <see cref="ApplyBasisChange"/> 追加 η（O(m²)）；
        '''   · 出现以下任一情况则完整重构（O(m³)）：
        '''       - 尚无基分解（冷启动 / SetBounds 后 / 割平面追加行列）；
        '''       - 闸门拒绝（主元分母过小、η 范数过大、条数达上限）；
        '''       - 换基计数与 η 条数不一致 —— 防御式兜底，说明有换基点绕过了
        '''         <see cref="ApplyBasisChange"/>，此时宁可退化成优化前行为也不算错。
        ''' </remarks>
        Private Function EnsureFactorization() As Boolean
            Dim stale As Boolean =
                _factorBasis Is Nothing OrElse
                _factorBasis.Length <> m OrElse
                _basisEdits <> _lu.PendingUpdates OrElse
                _lu.NeedsRefactor

            If Not stale Then Return True

            Dim fresh As LuFactorization = MilpKernels.LuFactorRows(BasisRows())

            If fresh Is Nothing Then Return False

            If Not _lu.SetBase(fresh) Then Return False

            _factorBasis = CType(basis.Clone(), Integer())
            _basisEdits = 0

            Return True
        End Function

        ''' <summary>
        ''' 做一次强制完整重构并同步内部状态（<see cref="Factorization"/> getter 与诊断用）。
        ''' </summary>
        Friend Function RefactorNow() As Boolean
            Dim fresh As LuFactorization = MilpKernels.LuFactorRows(BasisRows())

            If fresh Is Nothing Then Return False

            If Not _lu.SetBase(fresh) Then Return False

            _factorBasis = CType(basis.Clone(), Integer())
            _basisEdits = 0

            Return True
        End Function

        ''' <summary>
        ''' 换基点统一入口：登记换基计数并尝试 O(m²) 秩 1 修正。
        ''' 修正被闸门拒绝（返回 False）时不必处理 —— <see cref="EnsureFactorization"/>
        ''' 会通过「计数不一致」检测到并自动完整重构。
        ''' </summary>
        ''' <param name="leavePos">离开列在基中的位置。</param>
        ''' <param name="enteringCol">进入列向量（A 的第 enter 列，长度 = m）。</param>
        Private Sub ApplyBasisChange(leavePos As Integer, enteringCol As Double())
            _basisEdits += 1
            Call _lu.ApplyUpdate(leavePos, enteringCol)
        End Sub

        ''' <summary>B⁻¹·col。</summary>
        Private Function SolveWithBasis(col As Double()) As Double()
            Return _lu.Solve(col)
        End Function

        ' ====================================================================
        ' Phase 1
        ' ====================================================================

        Private Function Phase1(maxIter As Integer) As BsStatus
            phaseOne = True

            ' 初始基 = 全部人工列；非基本工作列在界上
            For k As Integer = 0 To m - 1
                basis(k) = -1 - k
            Next

            For j As Integer = 0 To n - 1
                inBasis(j) = False
                atUpper(j) = Double.IsNegativeInfinity(l(j))
            Next

            ' 冷启动：基被整体替换，此前的任何增量状态都失效
            _lu.Invalidate()
            _factorBasis = Nothing
            _basisEdits = 0

            Dim st = RunPrimal(maxIter)

            If st = BsStatus.MaxIter Then
                diagnostic = $"Phase1 原始单纯形迭代超限（{iters} 次）"
                Return BsStatus.MaxIter
            End If

            If st = BsStatus.NumericFail Then
                diagnostic = "Phase1 基矩阵分解奇异"
                Return BsStatus.NumericFail
            End If

            If st = BsStatus.Unbounded Then
                diagnostic = $"Phase1 目标意外无界（{iters} 次迭代）"
                Return BsStatus.MaxIter
            End If

            If Not Refresh() Then Return BsStatus.NumericFail

            ' ---- 不可行判定：人工变量之和 ----
            Dim artSum As Double = 0.0

            For k As Integer = 0 To m - 1
                If basis(k) < 0 Then artSum += std.Max(0.0, xB(k))
            Next

            Dim bNorm As Double = 1.0
            For i As Integer = 0 To m - 1
                bNorm += std.Abs(b(i))
            Next

            If artSum > tolP * bNorm Then
                Dim posCount As Integer = 0

                For k As Integer = 0 To m - 1
                    If basis(k) < 0 AndAlso xB(k) > tolP Then posCount += 1
                Next

                diagnostic = $"Phase1 人工残量 {artSum:G6}，正人工基变量 {posCount}/{m}，迭代 {iters}"
                Return BsStatus.Infeasible
            End If

            ' ---- 把人工变量逐个换出（冗余行的人工留在基中并固定为 0）----
            Dim moved As Boolean = True
            Dim guard As Integer = 0

            While moved AndAlso guard < 4 * m + 16
                moved = False
                guard += 1

                If Not Refresh() Then Return BsStatus.NumericFail

                For k As Integer = 0 To m - 1
                    If basis(k) >= 0 Then Continue For
                    If std.Abs(xB(k)) > tolP * bNorm Then Continue For

                    ' tableau 行：w = B⁻ᵀ e_k ⇒ α = Aᵀw（列主序行批量点积，一次算全行）
                    Dim w = _lu.SolveT(UnitVector(k))

                    If w Is Nothing Then Return BsStatus.NumericFail

                    Dim alphaAll(n - 1) As Double

                    Call MilpKernels.MatVecRows(Acols, w, alphaAll)

                    Dim bestJ As Integer = -1
                    Dim bestAlpha As Double = pivotEps

                    For j As Integer = 0 To n - 1
                        If inBasis(j) Then Continue For
                        If u(j) - l(j) <= rangeEps Then Continue For

                        Dim alpha As Double = alphaAll(j)

                        If std.Abs(alpha) > bestAlpha Then
                            bestAlpha = std.Abs(alpha)
                            bestJ = j
                        End If
                    Next

                    If bestJ >= 0 Then
                        basis(k) = bestJ
                        inBasis(bestJ) = True
                        atUpper(bestJ) = False
                        moved = True

                        ' 换基：第 k 列被换为 A 的第 bestJ 列
                        Call ApplyBasisChange(k, Acols(bestJ))

                        Exit For
                    End If
                    ' 否则：该行为冗余行，人工变量留在基中（固定为 0，永不阻塞）
                Next
            End While

            ' ---- 切换到 Phase 2 ----
            phaseOne = False

            ' 人工变量固定为 0（非基本人工取值 0）
            Return BsStatus.Optimal
        End Function

        ' ====================================================================
        ' Phase 2 原始单纯形（有界变量，翻界 + 主元）
        ' ====================================================================

        Private Function RunPrimal(maxIter As Integer) As BsStatus
            Dim stall As Integer = 0
            Dim bland As Boolean = False
            Dim prevObj As Double? = Nothing

            For it As Integer = 1 To maxIter
                iters += 1

                If Not Refresh() Then Return BsStatus.NumericFail

                ' ---------- 定价 ----------
                Dim enter As Integer = -1
                Dim best As Double = 0.0

                For j As Integer = 0 To n - 1
                    If inBasis(j) Then Continue For

                    Dim range As Double = u(j) - l(j)

                    If range <= rangeEps Then Continue For

                    Dim sigmaJ As Double = If(atUpper(j), -1.0, 1.0)
                    Dim rc As Double = d(j) * sigmaJ
                    Dim thr As Double = -tolD * (1.0 + std.Abs(WorkCost(j)))

                    If rc < thr Then
                        If bland Then
                            enter = j
                            Exit For
                        ElseIf rc < best - 1.0E-15 Then
                            best = rc
                            enter = j
                        End If
                    End If
                Next

                If enter < 0 Then Return BsStatus.Optimal

                ' ---------- 方向 α = B⁻¹A_enter ----------
                Dim colEnter(m - 1) As Double

                Call Array.Copy(Acols(enter), colEnter, m)

                Dim alpha = SolveWithBasis(colEnter)

                If alpha Is Nothing Then Return BsStatus.NumericFail

                Dim sigma As Double = If(atUpper(enter), -1.0, 1.0)
                Dim thetaEnter As Double = u(enter) - l(enter)
                Dim thetaBlock As Double = Double.PositiveInfinity
                Dim leave As Integer = -1

                For i As Integer = 0 To m - 1
                    Dim beta As Double = -sigma * alpha(i)

                    If beta > pivotEps Then
                        Dim hiB As Double = BasicUpper(basis(i))

                        If Not Double.IsPositiveInfinity(hiB) Then
                            Dim t As Double = (hiB - xB(i)) / beta

                            If t < thetaBlock - 1.0E-12 Then
                                thetaBlock = t
                                leave = i
                            ElseIf std.Abs(t - thetaBlock) <= 1.0E-12 AndAlso leave >= 0 AndAlso
                                   std.Abs(alpha(i)) > std.Abs(alpha(leave)) Then

                                leave = i
                            End If
                        End If
                    ElseIf beta < -pivotEps Then
                        Dim loB As Double = BasicLower(basis(i))

                        If Not Double.IsNegativeInfinity(loB) Then
                            Dim t As Double = (xB(i) - loB) / (-beta)

                            If t < thetaBlock - 1.0E-12 Then
                                thetaBlock = t
                                leave = i
                            ElseIf std.Abs(t - thetaBlock) <= 1.0E-12 AndAlso leave >= 0 AndAlso
                                   std.Abs(alpha(i)) > std.Abs(alpha(leave)) Then

                                leave = i
                            End If
                        End If
                    End If
                Next

                If Double.IsPositiveInfinity(thetaBlock) AndAlso Double.IsPositiveInfinity(thetaEnter) Then
                    Return BsStatus.Unbounded
                End If

                Dim pivot As Boolean = thetaBlock < thetaEnter
                Dim theta As Double = If(pivot, thetaBlock, thetaEnter)

                If theta < 0.0 Then theta = 0.0

                ' ---------- 更新基本解（xB += (−sigma·theta)·alpha，FMA AXPY） ----------
                Call MilpKernels.AxpyInPlace(xB, -sigma * theta, alpha)

                If pivot Then
                    Dim leavingVar As Integer = basis(leave)
                    Dim betaLeave As Double = -sigma * alpha(leave)

                    If leavingVar >= 0 Then
                        atUpper(leavingVar) = betaLeave > 0.0
                        inBasis(leavingVar) = False
                    End If

                    Dim newVal As Double = NonbasicValue(enter) + sigma * theta

                    inBasis(enter) = True
                    atUpper(enter) = False
                    basis(leave) = enter
                    xB(leave) = newVal

                    ' 换基：第 leave 列被换为 A 的第 enter 列
                    ' （alpha 已是 B⁻¹a_enter，可与后续修正共用，但为保持 updater
                    '  内部语义单一仍走标准 ApplyUpdate 入口）
                    Call ApplyBasisChange(leave, Acols(enter))
                Else
                    ' 翻界不换基：无需任何 LU 工作
                    atUpper(enter) = Not atUpper(enter)
                End If

                ' ---------- 停滞检测（切 Bland） ----------
                Dim obj As Double = ObjectiveValue()

                If prevObj.HasValue AndAlso std.Abs(prevObj.Value - obj) < 1.0E-14 Then
                    stall += 1

                    If stall >= 20 Then bland = True
                Else
                    stall = 0
                End If

                prevObj = obj
            Next

            Return BsStatus.MaxIter
        End Function

        ' ====================================================================
        ' 对偶单纯形（长步 + 翻界）：分支改界 / 加割后的热启动
        ' ====================================================================

        ''' <summary>
        ''' 返回 <see cref="BsStatus.Optimal"/> 表示"已原始可行"（无需对偶迭代，
        ''' 交由原始单纯形收尾）；返回 Infeasible / NumericFail / MaxIter 表示对应失败。
        ''' </summary>
        Private Function RunDual(maxIter As Integer) As BsStatus
            Dim bland As Boolean = False
            Dim stall As Integer = 0
            Dim prevViol As Double = Double.PositiveInfinity

            For it As Integer = 1 To maxIter
                iters += 1

                If Not Refresh() Then Return BsStatus.NumericFail

                ' ---------- 选最大违反的基本变量 ----------
                Dim leave As Integer = -1
                Dim maxViol As Double = tolP * 0.5

                For i As Integer = 0 To m - 1
                    Dim loB As Double
                    Dim hiB As Double

                    BasicBounds(basis(i), loB, hiB)

                    Dim v As Double = 0.0

                    If xB(i) < loB - tolP Then
                        v = loB - xB(i)
                    ElseIf xB(i) > hiB + tolP Then
                        v = xB(i) - hiB
                    End If

                    If v > maxViol Then
                        maxViol = v
                        leave = i
                    End If
                Next

                If leave < 0 Then Return BsStatus.Optimal     ' 已原始可行

                If basis(leave) < 0 Then
                    ' 人工变量被固定为 0，理论上不会违反；防御性返回
                    Return BsStatus.NumericFail
                End If

                Dim loL As Double
                Dim hiL As Double

                BasicBounds(basis(leave), loL, hiL)

                Dim tooLow As Boolean = xB(leave) < loL - tolP
                Dim need As Double = If(tooLow, 1.0, -1.0)
                Dim delta As Double = If(tooLow, loL - xB(leave), xB(leave) - hiL)

                ' ---------- tableau 行：w = B⁻ᵀ e_leave ⇒ α = Aᵀw（一次批量点积） ----------
                Dim w = _lu.SolveT(UnitVector(leave))

                If w Is Nothing Then Return BsStatus.NumericFail

                Dim alphaAll(n - 1) As Double

                Call MilpKernels.MatVecRows(Acols, w, alphaAll)

                Dim cand As New List(Of DualCandidate)()

                For j As Integer = 0 To n - 1
                    If inBasis(j) Then Continue For

                    Dim dist As Double = u(j) - l(j)

                    If dist <= rangeEps Then Continue For

                    Dim alpha As Double = alphaAll(j)

                    If std.Abs(alpha) <= pivotEps Then Continue For

                    Dim sigmaJ As Double = If(atUpper(j), -1.0, 1.0)
                    Dim g As Double = -sigmaJ * alpha

                    ' g 与 need 必须同号才能修复该违反
                    If g * need <= 0.0 Then Continue For

                    ' 对偶比值：|d_j| / |g|；Bland 模式下退化为按索引
                    Dim ratio As Double = If(bland, CDbl(j), std.Abs(d(j)) / std.Abs(g))

                    cand.Add(New DualCandidate With {
                        .j = j,
                        .ratio = ratio,
                        .g = g,
                        .dist = dist,
                        .sigma = sigmaJ
                    })
                Next

                If cand.Count = 0 Then
                    ' 无法修复 → 不可行证书
                    Return BsStatus.Infeasible
                End If

                cand.Sort(Function(p, q) p.ratio.CompareTo(q.ratio))

                ' ---------- 长步：先翻界，再主元 ----------
                Dim pivoted As Boolean = False

                For Each cd In cand
                    Dim contribution As Double = std.Abs(cd.g) * cd.dist

                    If contribution >= delta - 1.0E-12 Then
                        Dim theta As Double = delta / std.Abs(cd.g)

                        Call MilpKernels.AxpyInPlace(xB, cd.g * theta, xOnes)

                        atUpper(basis(leave)) = Not tooLow
                        inBasis(basis(leave)) = False

                        Dim newVal As Double = If(cd.sigma > 0.0, l(cd.j) + theta, u(cd.j) - theta)

                        inBasis(cd.j) = True
                        atUpper(cd.j) = False
                        basis(leave) = cd.j
                        xB(leave) = newVal
                        delta = 0.0
                        pivoted = True

                        ' 换基：第 leave 列被换为 A 的第 cd.j 列
                        Call ApplyBasisChange(leave, Acols(cd.j))

                        Exit For
                    Else
                        ' 翻界：变量移到对侧界（xB += (g·dist)·1，FMA AXPY）
                        Call MilpKernels.AxpyInPlace(xB, cd.g * cd.dist, xOnes)

                        atUpper(cd.j) = Not atUpper(cd.j)
                        delta -= contribution
                    End If
                Next

                If Not pivoted AndAlso delta > tolP Then
                    ' 候选全部翻界后仍无法修复 → 不可行
                    Return BsStatus.Infeasible
                End If

                ' ---------- 停滞检测 ----------
                If delta > prevViol * 0.999999 Then
                    stall += 1

                    If stall >= 30 Then bland = True
                Else
                    stall = 0
                End If

                prevViol = delta
            Next

            Return BsStatus.MaxIter
        End Function

        Private Class DualCandidate

            Public Property j As Integer
            Public Property ratio As Double
            Public Property g As Double
            Public Property dist As Double
            Public Property sigma As Double

        End Class

    End Class

End Namespace
