Imports System
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.Bootstrapping.Boruta

''' <summary>
''' Boruta 特征筛选模块的 console 审计程序。
''' </summary>
''' <remarks>
''' 所有断言均由 DebugAudit 记录，报告由 Program.vb 统一生成。
''' </remarks>
Module BorutaAudit

    Public Sub CheckBoruta()
        Call DebugAudit.Mark("boruta audit started")

        Try
            Call CheckRegression()
            Call CheckBinaryClassification()
            Call CheckMulticlass()
            Call CheckDeterminism()
            Call CheckInvalidArguments()
        Catch ex As Exception
            Call DebugAudit.Mark("boruta.crash", ex.ToString())
            Call DebugAudit.Test(False, $"Boruta 审计套件不应抛出未处理异常: {ex.Message}")
        End Try

        Call DebugAudit.Mark("boruta audit completed")
    End Sub

    Private Function CreateSelector(seed As Integer, Optional iterations As Integer = 12, Optional trees As Integer = 8) As BorutaFeatureSelector
        Dim selector As New BorutaFeatureSelector(
            maxIter:=iterations,
            nEstimators:=trees,
            alpha:=0.05R,
            randomState:=seed,
            task:=BorutaTask.Auto,
            twoStepCorrection:=True)

        selector.MaxBranch = 64
        selector.Mtry = 4

        Return selector
    End Function

    Private Sub CheckRegression()
        Dim data As (x As Double()(), y As Double()) = MakeContinuous(80, 4, 11)
        Dim selector As BorutaFeatureSelector = CreateSelector(1)
        selector.Fit(data.x, data.y, New String() {"signal", "noise1", "noise2", "noise3"})

        Dim support As Boolean() = selector.Support
        Dim ranking As Integer() = selector.Ranking
        Dim decisions As BorutaDecision() = selector.Decisions
        Dim filtered As Double()() = selector.Transform(data.x)

        Call DebugAudit.Test(selector.IsFitted, "Boruta 拟合后应标记为已拟合")
        Call DebugAudit.Test(selector.Iterations >= 1, "Boruta 至少应执行一轮迭代")
        Call DebugAudit.Test(selector.ResolvedTask = BorutaTask.Regression, "连续标签应解析为回归任务")
        Call DebugAudit.Test(support.Length = 4, "Support 的长度应与特征数一致")
        Call DebugAudit.Test(decisions(0) = BorutaDecision.Confirmed, "强信号特征应被判定为 Confirmed")
        Call DebugAudit.Test(ranking(0) = 1, "Confirmed 特征的排名应为 1")
        Call DebugAudit.Test(filtered.Length = data.x.Length, "Transform 不应改变样本数量")
        Call DebugAudit.Test(filtered(0).Length = support.Count(Function(value) value), "Transform 的列数应等于 Support 为真的数量")
        Call DebugAudit.Test(selector.ZScores.Length = 4, "每个特征都应具有 Z-score")
        Call DebugAudit.Test(selector.Hits(0) > 0, "强信号特征至少应命中一次")
        Call DebugAudit.Test(selector.ShadowMaxZScores.Length = selector.Iterations, "每轮迭代都应记录影子特征最大 Z-score")
        Call DebugAudit.Capture("boruta.regression.iterations", selector.Iterations)
        Call DebugAudit.Mark("boruta.regression.decisions", String.Join(",", decisions.Select(Function(value) value.ToString())))
    End Sub

    Private Sub CheckBinaryClassification()
        Dim data As (x As Double()(), y As Double()) = MakeDiscrete(80, 4, 2, 23)
        Dim selector As BorutaFeatureSelector = CreateSelector(2)
        selector.Fit(data.x, data.y)

        Call DebugAudit.Test(selector.ResolvedTask = BorutaTask.Classification, "二值整数标签应解析为分类任务")
        Call DebugAudit.Test(selector.Decisions(0) = BorutaDecision.Confirmed, "二分类的强信号特征应被判定为 Confirmed")
        Call DebugAudit.Test(selector.SupportWithTentative.Length = 4, "SupportWithTentative 的长度应与特征数一致")
        Call DebugAudit.Test(selector.FeatureNames.Length = 4, "未提供名称时应自动生成特征名")
        Call DebugAudit.Mark("boruta.binary.decisions", String.Join(",", selector.Decisions.Select(Function(value) value.ToString())))
    End Sub

    Private Sub CheckMulticlass()
        Dim data As (x As Double()(), y As Double()) = MakeDiscrete(60, 3, 3, 37)
        Dim selector As BorutaFeatureSelector = CreateSelector(3, iterations:=10, trees:=6)
        selector.Fit(data.x, data.y)

        Call DebugAudit.Test(selector.ResolvedTask = BorutaTask.Classification, "三值整数标签应解析为分类任务")
        Call DebugAudit.Test(selector.Ranking.Length = 3, "三分类数据的排名长度应正确")
        Call DebugAudit.Test(selector.Decisions(0) = BorutaDecision.Confirmed, "三分类的强信号特征应被判定为 Confirmed")
        Call DebugAudit.Mark("boruta.multiclass.decisions", String.Join(",", selector.Decisions.Select(Function(value) value.ToString())))
    End Sub

    Private Sub CheckDeterminism()
        Dim data As (x As Double()(), y As Double()) = MakeContinuous(60, 3, 41)
        Dim first As BorutaFeatureSelector = CreateSelector(7, iterations:=8, trees:=6)
        Dim second As BorutaFeatureSelector = CreateSelector(7, iterations:=8, trees:=6)

        first.Fit(data.x, data.y)
        second.Fit(data.x, data.y)

        Dim firstSupport As Boolean() = first.Support
        Dim secondSupport As Boolean() = second.Support
        Dim identical As Boolean = True

        For i As Integer = 0 To firstSupport.Length - 1
            If firstSupport(i) <> secondSupport(i) Then
                identical = False
            End If
        Next

        Call DebugAudit.Test(identical, "相同随机种子应得到一致的 Boruta 判定结果")
        Call DebugAudit.Capture("boruta.determinism.identical", identical)
    End Sub

    Private Sub CheckInvalidArguments()
        Call DebugAudit.CheckThrows(Of ArgumentException)(AddressOf InvalidMaxIter, "maxIter 为零时应抛出异常")
        Call DebugAudit.CheckThrows(Of ArgumentException)(AddressOf InvalidAlpha, "alpha 超出区间时应抛出异常")
        Call DebugAudit.CheckThrows(Of InvalidOperationException)(AddressOf TransformBeforeFit, "未拟合时调用 Transform 应抛出异常")
        Call DebugAudit.CheckThrows(Of NotSupportedException)(AddressOf TooManyClasses, "超过三个类别应抛出 NotSupportedException")
        Call DebugAudit.Mark("boruta.validation.completed", True)
    End Sub

    Private Sub InvalidMaxIter()
        Dim unused As New BorutaFeatureSelector(maxIter:=0)
    End Sub

    Private Sub InvalidAlpha()
        Dim unused As New BorutaFeatureSelector(alpha:=1.2R)
    End Sub

    Private Sub TransformBeforeFit()
        Dim selector As New BorutaFeatureSelector()
        Dim unused As Double()() = selector.Transform(New Double()() {New Double() {1.0R}})
    End Sub

    Private Sub TooManyClasses()
        Dim selector As New BorutaFeatureSelector(
            maxIter:=2,
            nEstimators:=2,
            randomState:=5,
            task:=BorutaTask.Classification)
        Dim x As Double()() = New Double(9)() {}
        Dim y As Double() = New Double(9) {}

        For i As Integer = 0 To 9
            x(i) = New Double() {CDbl(i), 0.0R}
            y(i) = CDbl(i Mod 4)
        Next

        selector.Fit(x, y)
    End Sub

    Private Function MakeContinuous(n As Integer, p As Integer, seed As Integer) As (x As Double()(), y As Double())
        Dim rnd As New Random(seed)
        Dim x As Double()() = New Double(n - 1)() {}
        Dim y As Double() = New Double(n - 1) {}

        For i As Integer = 0 To n - 1
            x(i) = New Double(p - 1) {}

            For j As Integer = 0 To p - 1
                x(i)(j) = (rnd.NextDouble() - 0.5R) * 4.0R
            Next

            y(i) = 3.0R * x(i)(0) + (rnd.NextDouble() - 0.5R) * 0.1R
        Next

        Return (x, y)
    End Function

    Private Function MakeDiscrete(n As Integer, p As Integer, classes As Integer, seed As Integer) As (x As Double()(), y As Double())
        Dim rnd As New Random(seed)
        Dim x As Double()() = New Double(n - 1)() {}
        Dim y As Double() = New Double(n - 1) {}

        For i As Integer = 0 To n - 1
            x(i) = New Double(p - 1) {}
            x(i)(0) = rnd.Next(0, classes)

            For j As Integer = 1 To p - 1
                x(i)(j) = (rnd.NextDouble() - 0.5R) * 4.0R
            Next

            y(i) = x(i)(0)
        Next

        Return (x, y)
    End Function

End Module
