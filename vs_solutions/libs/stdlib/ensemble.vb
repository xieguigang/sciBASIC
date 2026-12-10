Imports System.IO
Imports System.Linq
Imports Microsoft.VisualBasic.Data
Imports Microsoft.VisualBasic.MachineLearning.Bootstrapping.Boruta
Imports Microsoft.VisualBasic.MachineLearning.Bootstrapping.Ensemble
Imports Microsoft.VisualBasic.MachineLearning.Bootstrapping.Ensemble.Persistence

''' <summary>
''' 集成学习模块：Voting / Bagging / Stacking 三类集成器 + Boruta 特征选择。
''' <para>
''' 脚本只需要准备一张带标签列的 <see cref="NumericTable"/>（``stdio.read.csv`` 读到的表就可以），
''' 这里负责把表格拆成特征矩阵与标签向量、按名称挑选基学习器、训练、评估与保存模型，
''' 因此同一段脚本逻辑在 VBS / NJS / LUA 中调用的是完全相同的 API。
''' </para>
''' <para>
''' 基学习器按名称挑选：分类用 ``logistic`` / ``svm`` / ``bayes`` / ``xgboost``（其中 ``logistic``
''' 仅支持二分类），回归用 ``forest`` / ``bayes`` / ``svm`` / ``ridge`` / ``mlr`` / ``lasso`` / ``xgboost``。
''' 每个入口都有一个 ``...Matrix`` 版本直接接收特征矩阵与标签向量，供把 <see cref="NumericTable"/>
''' 转换成普通表的宿主（Lua）使用。
''' </para>
''' <para>
''' 分类任务的标签值会先做类别编码（升序去重）再送入集成框架，训练完成后的预测结果
''' 又会还原成原始的标签值，脚本不需要关心内部的 0..k-1 编号。
''' </para>
''' </summary>
''' <example>
''' <code>
''' import stdio from "stdio.dll"
''' import stdlib from "stdlib.dll"
''' 
''' table = stdio.read.csv("iris.csv", {"D1", "D2", "D3", "D4"})
''' model = stdlib.ensemble.voting(table, "class", {"logistic", "svm", "bayes"})
''' 
''' print model.accuracy(table)
''' </code>
''' </example>
Public Module ensemble

    ' 可用的基学习器名称（脚本按名称挑选，避免依赖具体的 CLR 类型）
    Private ReadOnly ClassifierNames As String() = {"logistic", "svm", "bayes", "xgboost"}
    Private ReadOnly RegressorNames As String() = {"forest", "bayes", "svm", "ridge", "mlr", "lasso", "xgboost"}

    ''' <summary>可用的分类基学习器名称（用于 <c>voting</c> / <c>stacking</c> 的 ``learners`` 参数）。</summary>
    Public Function classifiers() As String()
        Return CType(ClassifierNames.Clone(), String())
    End Function

    ''' <summary>可用的回归基学习器名称（用于 <c>votingRegressor</c> / <c>stackingRegressor</c> 的 ``learners`` 参数）。</summary>
    Public Function regressors() As String()
        Return CType(RegressorNames.Clone(), String())
    End Function

    ''' <summary>集成器种类与对应的基学习器清单（可直接打印到终端）。</summary>
    Public Function algorithms() As String()
        Return {
            $"voting    : {String.Join(", ", ClassifierNames)}",
            $"bagging   : {String.Join(", ", ClassifierNames)}",
            $"stacking  : {String.Join(", ", ClassifierNames)} + meta",
            $"regressor : {String.Join(", ", RegressorNames)}"
        }
    End Function

#Region "分类"

    ''' <summary>
    ''' 训练一个软/硬投票分类器。
    ''' </summary>
    ''' <param name="table">带标签列的表格</param>
    ''' <param name="label">标签列名；为空时使用表格的第一条标签列</param>
    ''' <param name="learners">基学习器名称，缺省使用 ``logistic`` + ``svm`` + ``bayes``</param>
    ''' <param name="weights">各基学习器的权重（非负，内部归一化）；为空表示等权</param>
    ''' <param name="soft">是否使用软投票（按后验概率加权；否则按类别票数）</param>
    Public Function voting(table As NumericTable,
                           Optional label As String = Nothing,
                           Optional learners As String() = Nothing,
                           Optional weights As Double() = Nothing,
                           Optional soft As Boolean = True) As EnsembleModel

        Return votingMatrix(table.features, LabelVector(table, label), learners, weights, soft)
    End Function

    ''' <summary>
    ''' 投票分类器的矩阵入口：直接给出特征矩阵与标签向量。
    ''' <para>
    ''' Lua 宿主会把 <see cref="NumericTable"/> 转换成普通表，此时用本入口（``table.matrix(t)`` +
    ''' ``table.label(t, "class")`` 同样可以取到两个参数）。
    ''' </para>
    ''' </summary>
    Public Function votingMatrix(x As Double()(), y As Double(),
                                 Optional learners As String() = Nothing,
                                 Optional weights As Double() = Nothing,
                                 Optional soft As Boolean = True) As EnsembleModel

        Dim learnersList As String() = ResolveLearners(learners, ClassifierNames, "classification")

        Dim model As New VotingClassifier(
            learnersList.Select(AddressOf CreateClassifier).ToArray,
            weights,
            If(soft, VotingMode.Soft, VotingMode.Hard))

        Call model.Train(x, y)

        Return EnsembleModel.Classifier("voting", model, learnersList)
    End Function

    ''' <summary>
    ''' 训练一个 Bagging 分类器（对同一种基学习器做 bootstrap 重采样）。
    ''' </summary>
    ''' <param name="table">带标签列的表格</param>
    ''' <param name="label">标签列名；为空时使用表格的第一条标签列</param>
    ''' <param name="learner">基学习器名称，缺省 ``svm``</param>
    ''' <param name="modelCount">基模型数量</param>
    ''' <param name="ratio">每次重采样的样本比例</param>
    ''' <param name="seed">随机种子</param>
    Public Function bagging(table As NumericTable,
                            Optional label As String = Nothing,
                            Optional learner As String = "svm",
                            Optional modelCount As Integer = 20,
                            Optional ratio As Double = 1.0R,
                            Optional seed As Integer = 42) As EnsembleModel

        Return baggingMatrix(table.features, LabelVector(table, label), learner, modelCount, ratio, seed)
    End Function

    ''' <summary>Bagging 分类器的矩阵入口。</summary>
    Public Function baggingMatrix(x As Double()(), y As Double(),
                                  Optional learner As String = "svm",
                                  Optional modelCount As Integer = 20,
                                  Optional ratio As Double = 1.0R,
                                  Optional seed As Integer = 42) As EnsembleModel

        Dim learnerName As String = NormalizeName(learner, "svm")

        Dim model As New BaggingClassifier(
            CreateClassifier(learnerName), modelCount, ratio, seed)

        Call model.Train(x, y)

        Return EnsembleModel.Classifier("bagging", model, {learnerName})
    End Function

    ''' <summary>
    ''' 训练一个 Stacking 分类器（基学习器的 out-of-fold 预测作为元学习器的特征）。
    ''' </summary>
    ''' <param name="table">带标签列的表格</param>
    ''' <param name="label">标签列名；为空时使用表格的第一条标签列</param>
    ''' <param name="learners">基学习器名称，缺省 ``logistic`` + ``svm`` + ``bayes``</param>
    ''' <param name="meta">元学习器名称，缺省 ``logistic``</param>
    ''' <param name="folds">交叉验证折数</param>
    ''' <param name="seed">随机种子</param>
    Public Function stacking(table As NumericTable,
                             Optional label As String = Nothing,
                             Optional learners As String() = Nothing,
                             Optional meta As String = "logistic",
                             Optional folds As Integer = 5,
                             Optional seed As Integer = 42) As EnsembleModel

        Return stackingMatrix(table.features, LabelVector(table, label), learners, meta, folds, seed)
    End Function

    ''' <summary>Stacking 分类器的矩阵入口。</summary>
    Public Function stackingMatrix(x As Double()(), y As Double(),
                                   Optional learners As String() = Nothing,
                                   Optional meta As String = "logistic",
                                   Optional folds As Integer = 5,
                                   Optional seed As Integer = 42) As EnsembleModel

        Dim learnersList As String() = ResolveLearners(learners, ClassifierNames, "classification")

        Dim model As New StackingClassifier(
            learnersList.Select(AddressOf CreateClassifier).ToArray,
            CreateClassifier(NormalizeName(meta, "logistic")),
            folds,
            seed)

        Call model.Train(x, y)

        Return EnsembleModel.Classifier("stacking", model, learnersList)
    End Function

#End Region

#Region "回归"

    ''' <summary>训练一个投票回归器（多个基学习器预测值的加权平均）。</summary>
    Public Function votingRegressor(table As NumericTable,
                                    Optional label As String = Nothing,
                                    Optional learners As String() = Nothing,
                                    Optional weights As Double() = Nothing) As EnsembleModel

        Return votingRegressorMatrix(table.features, LabelVector(table, label), learners, weights)
    End Function

    ''' <summary>投票回归器的矩阵入口。</summary>
    Public Function votingRegressorMatrix(x As Double()(), y As Double(),
                                          Optional learners As String() = Nothing,
                                          Optional weights As Double() = Nothing) As EnsembleModel

        Dim learnersList As String() = ResolveLearners(learners, RegressorNames, "regression")

        Dim model As New VotingRegressor(
            learnersList.Select(AddressOf CreateRegressor).ToArray,
            weights)

        Call model.Train(x, y)

        Return EnsembleModel.Regressor("voting", model, learnersList)
    End Function

    ''' <summary>训练一个 Bagging 回归器（bootstrap 重采样 + 均值聚合）。</summary>
    Public Function baggingRegressor(table As NumericTable,
                                     Optional label As String = Nothing,
                                     Optional learner As String = "forest",
                                     Optional modelCount As Integer = 20,
                                     Optional ratio As Double = 1.0R,
                                     Optional seed As Integer = 42) As EnsembleModel

        Return baggingRegressorMatrix(table.features, LabelVector(table, label), learner, modelCount, ratio, seed)
    End Function

    ''' <summary>Bagging 回归器的矩阵入口。</summary>
    Public Function baggingRegressorMatrix(x As Double()(), y As Double(),
                                           Optional learner As String = "forest",
                                           Optional modelCount As Integer = 20,
                                           Optional ratio As Double = 1.0R,
                                           Optional seed As Integer = 42) As EnsembleModel

        Dim learnerName As String = NormalizeName(learner, "forest")

        Dim model As New BaggingRegressor(
            CreateRegressor(learnerName), modelCount, ratio, seed)

        Call model.Train(x, y)

        Return EnsembleModel.Regressor("bagging", model, {learnerName})
    End Function

    ''' <summary>训练一个 Stacking 回归器（基学习器的 out-of-fold 预测作为元学习器的特征）。</summary>
    Public Function stackingRegressor(table As NumericTable,
                                      Optional label As String = Nothing,
                                      Optional learners As String() = Nothing,
                                      Optional meta As String = "ridge",
                                      Optional folds As Integer = 5,
                                      Optional seed As Integer = 42) As EnsembleModel

        Return stackingRegressorMatrix(table.features, LabelVector(table, label), learners, meta, folds, seed)
    End Function

    ''' <summary>Stacking 回归器的矩阵入口。</summary>
    Public Function stackingRegressorMatrix(x As Double()(), y As Double(),
                                            Optional learners As String() = Nothing,
                                            Optional meta As String = "ridge",
                                            Optional folds As Integer = 5,
                                            Optional seed As Integer = 42) As EnsembleModel

        Dim learnersList As String() = ResolveLearners(learners, RegressorNames, "regression")

        Dim model As New StackingRegressor(
            learnersList.Select(AddressOf CreateRegressor).ToArray,
            CreateRegressor(NormalizeName(meta, "ridge")),
            folds,
            seed)

        Call model.Train(x, y)

        Return EnsembleModel.Regressor("stacking", model, learnersList)
    End Function

#End Region

#Region "通用入口"

    ''' <summary>
    ''' 按 <paramref name="kind"/> 训练一个集成器；任务类型默认按标签列自动判定。
    ''' </summary>
    ''' <param name="table">带标签列的表格</param>
    ''' <param name="kind">``voting`` / ``bagging`` / ``stacking``</param>
    ''' <param name="task">``auto``（默认）/ ``classification`` / ``regression``</param>
    ''' <param name="label">标签列名；为空时使用表格的第一条标签列</param>
    ''' <param name="learners">分类集成器的基学习器名称</param>
    ''' <param name="meta">Stacking 的元学习器名称</param>
    ''' <param name="modelCount">Bagging 的基模型数量</param>
    ''' <param name="folds">Stacking 的交叉验证折数</param>
    ''' <param name="seed">随机种子</param>
    Public Function train(table As NumericTable,
                          Optional kind As String = "voting",
                          Optional task As String = "auto",
                          Optional label As String = Nothing,
                          Optional learners As String() = Nothing,
                          Optional meta As String = Nothing,
                          Optional modelCount As Integer = 20,
                          Optional folds As Integer = 5,
                          Optional seed As Integer = 42) As EnsembleModel

        Dim kindName As String = NormalizeName(kind, "voting")
        Dim taskName As String = ResolveTask(table, label, task)

        If taskName = "regression" Then
            Select Case kindName
                Case "voting" : Return votingRegressor(table, label, learners)
                Case "bagging" : Return baggingRegressor(table, label, FirstOr(learners, "forest"), modelCount, 1.0R, seed)
                Case "stacking" : Return stackingRegressor(table, label, learners, If(meta, "ridge"), folds, seed)
            End Select
        Else
            Select Case kindName
                Case "voting" : Return voting(table, label, learners)
                Case "bagging" : Return bagging(table, label, FirstOr(learners, "svm"), modelCount, 1.0R, seed)
                Case "stacking" : Return stacking(table, label, learners, If(meta, "logistic"), folds, seed)
            End Select
        End If

        Throw New ArgumentException($"未知的集成器种类 '{kind}'，可用：voting / bagging / stacking", NameOf(kind))
    End Function

    ''' <summary>判定表格标签列对应的任务类型（``classification`` / ``regression``）。</summary>
    Public Function taskOf(table As NumericTable, Optional label As String = Nothing) As String
        Return If(IsClassification(LabelVector(table, label)), "classification", "regression")
    End Function

    ''' <summary>分类准确率（把模型的预测结果与表的标签列逐样本比较）。</summary>
    Public Function accuracy(model As EnsembleModel, table As NumericTable, Optional label As String = Nothing) As Double
        Return accuracyMatrix(model, table.features, LabelVector(table, label))
    End Function

    ''' <summary>分类准确率的矩阵入口。</summary>
    Public Function accuracyMatrix(model As EnsembleModel, x As Double()(), truth As Double()) As Double
        If model.task <> "classification" Then
            Return Double.NaN
        End If

        Dim prediction As Double() = model.predictBatch(x)

        If prediction.Length <> truth.Length OrElse truth.Length = 0 Then
            Return Double.NaN
        End If

        Dim correct As Integer = 0

        For i As Integer = 0 To truth.Length - 1
            If System.Math.Abs(prediction(i) - truth(i)) < 1.0E-06 Then
                correct += 1
            End If
        Next

        Return correct / truth.Length
    End Function

    ''' <summary>回归均方根误差（RMSE）。</summary>
    Public Function rmse(model As EnsembleModel, table As NumericTable, Optional label As String = Nothing) As Double
        Return rmseMatrix(model, table.features, LabelVector(table, label))
    End Function

    ''' <summary>回归 RMSE 的矩阵入口。</summary>
    Public Function rmseMatrix(model As EnsembleModel, x As Double()(), truth As Double()) As Double
        If model.task <> "regression" Then
            Return Double.NaN
        End If

        Dim prediction As Double() = model.predictBatch(x)

        If prediction.Length <> truth.Length OrElse truth.Length = 0 Then
            Return Double.NaN
        End If

        Dim sse As Double = 0

        For i As Integer = 0 To truth.Length - 1
            sse += (prediction(i) - truth(i)) ^ 2
        Next

        Return System.Math.Sqrt(sse / truth.Length)
    End Function

#End Region

#Region "模型持久化"

    ''' <summary>
    ''' 把集成模型保存为一个「清单 + CSV」模型包，返回目录的绝对路径。
    ''' </summary>
    ''' <param name="model">已训练的集成模型</param>
    ''' <param name="directory">目标目录（不存在时自动创建）</param>
    Public Function save(model As EnsembleModel, directory As String) As String
        If model Is Nothing Then
            Throw New ArgumentNullException(NameOf(model))
        End If
        If String.IsNullOrEmpty(directory) Then
            Throw New ArgumentException("the model directory can not be empty!", NameOf(directory))
        End If

        Dim full As String = Path.GetFullPath(directory)

        Call EnsembleModelStore.Save(model.inner, full)

        Return full
    End Function

    ''' <summary>从模型包目录中恢复一个集成模型（分类/回归自动识别）。</summary>
    Public Function load(directory As String) As EnsembleModel
        Dim model As Object = EnsembleModelStore.LoadModel(directory)

        If TypeOf model Is IClassifier Then
            Return EnsembleModel.Classifier("restored", DirectCast(model, IClassifier), Nothing)
        ElseIf TypeOf model Is IRegressor Then
            Return EnsembleModel.Regressor("restored", DirectCast(model, IRegressor), Nothing)
        End If

        Throw New InvalidOperationException($"'{directory}' 不是可识别的集成模型包")
    End Function

#End Region

#Region "Boruta 特征选择"

    ''' <summary>
    ''' 用 Boruta 算法筛选出与标签「真正相关」的特征列。
    ''' </summary>
    ''' <param name="table">带标签列的表格</param>
    ''' <param name="label">标签列名；为空时使用表格的第一条标签列</param>
    ''' <param name="maxIter">最大迭代次数</param>
    ''' <param name="estimators">每轮随机森林的棵数</param>
    ''' <param name="alpha">二项检验的显著性水平</param>
    ''' <param name="seed">随机种子</param>
    ''' <param name="task">``auto``（默认）/ ``classification`` / ``regression``</param>
    ''' <param name="twoStepCorrection">是否启用两阶段校正（额外剔除持续低于影子特征的候选特征）</param>
    ''' <example>
    ''' <code>
    ''' Dim found = ens.boruta(table, "class")
    ''' 
    ''' Print found.selected          ' 确认相关的特征列名称
    ''' Print found.table()           ' 每个特征的决策 / Z 分数 / 重要性
    ''' Dim reduced = found.select(table)
    ''' </code>
    ''' </example>
    Public Function boruta(table As NumericTable,
                           Optional label As String = Nothing,
                           Optional maxIter As Integer = 100,
                           Optional estimators As Integer = 50,
                           Optional alpha As Double = 0.05R,
                           Optional seed As Integer = 42,
                           Optional task As String = "auto",
                           Optional twoStepCorrection As Boolean = True) As BorutaResult

        Dim name As String = LabelName(table, label)

        Return borutaMatrix(table.features, table.GetLabel(name), table.featureNames,
                            maxIter, estimators, alpha, seed, task, twoStepCorrection)
    End Function

    ''' <summary>Boruta 特征选择的矩阵入口。</summary>
    Public Function borutaMatrix(x As Double()(), y As Double(),
                                 Optional featureNames As String() = Nothing,
                                 Optional maxIter As Integer = 100,
                                 Optional estimators As Integer = 50,
                                 Optional alpha As Double = 0.05R,
                                 Optional seed As Integer = 42,
                                 Optional task As String = "auto",
                                 Optional twoStepCorrection As Boolean = True) As BorutaResult

        Dim selector As New BorutaFeatureSelector(
            maxIter, estimators, alpha, seed,
            ParseBorutaTask(task), twoStepCorrection)

        Call selector.Fit(x, y, featureNames)

        Return New BorutaResult(selector, If(featureNames, selector.FeatureNames))
    End Function

#End Region

#Region "内部工具"

    Private Function NormalizeName(name As String, fallback As String) As String
        Dim value As String = If(name, "").Trim.ToLowerInvariant

        Return If(value.Length = 0, fallback, value)
    End Function

    ''' <summary>取名称列表的第一项（为空时用默认值），用于 Bagging 只需要单个基学习器的场景。</summary>
    Private Function FirstOr(names As String(), fallback As String) As String
        If names Is Nothing OrElse names.Length = 0 Then
            Return fallback
        End If

        Return names(0)
    End Function

    Private Function ResolveLearners(learners As String(), available As String(), task As String) As String()
        Dim list As String()

        If learners Is Nothing OrElse learners.Length = 0 Then
            list = If(task = "regression", {"forest", "ridge", "svm"}, {"logistic", "svm", "bayes"})
        Else
            list = learners _
                .Where(Function(s) Not String.IsNullOrWhiteSpace(s)) _
                .Select(Function(s) s.Trim.ToLowerInvariant) _
                .ToArray
        End If

        For Each name As String In list
            If Array.IndexOf(available, name) < 0 Then
                Throw New ArgumentException(
                    $"未知的{If(task = "regression", "回归", "分类")}基学习器 '{name}'，可用：{String.Join(", ", available)}")
            End If
        Next

        Return list
    End Function

    Private Function CreateClassifier(name As String) As IClassifierLearner
        Select Case NormalizeName(name, "logistic")
            Case "logistic", "logit", "lr" : Return New LogisticClassifierLearner()
            Case "svm" : Return New SvmClassifierLearner()
            Case "bayes", "naivebayes", "nb" : Return New NaiveBayesClassifierLearner()
            Case "xgboost", "xgb", "gbdt" : Return New XGBoostClassifierLearner()
        End Select

        Throw New ArgumentException($"未知的分类基学习器 '{name}'，可用：{String.Join(", ", ClassifierNames)}")
    End Function

    Private Function CreateRegressor(name As String) As IRegressorLearner
        Select Case NormalizeName(name, "forest")
            Case "forest", "rf", "randomforest" : Return New RandomForestRegressorLearner()
            Case "bayes", "bayesian" : Return New BayesianRegressorLearner()
            Case "svm", "svr" : Return New SvmRegressorLearner()
            Case "ridge", "ridgereg" : Return New RidgeRegressorLearner()
            Case "mlr", "linear" : Return New MlrRegressorLearner()
            Case "lasso" : Return New LassoRegressorLearner()
            Case "xgboost", "xgb", "gbdt" : Return New XGBoostRegressorLearner()
        End Select

        Throw New ArgumentException($"未知的回归基学习器 '{name}'，可用：{String.Join(", ", RegressorNames)}")
    End Function

    Private Function LabelName(table As NumericTable, label As String) As String
        If table Is Nothing Then
            Throw New ArgumentNullException(NameOf(table))
        End If

        If Not String.IsNullOrEmpty(label) Then
            If Not table.HasLabel(label) Then
                Throw New ArgumentException(
                    $"表格中不存在标签列 '{label}'，可用的标签列：{String.Join(", ", table.labelNames)}")
            End If

            Return label
        End If

        If table.labelNames Is Nothing OrElse table.labelNames.Length = 0 Then
            Throw New ArgumentException(
                "表格中没有任何标签列；请先 table.setLabel(name, values) 写入标签列，或显式传入 label 参数")
        End If

        Return table.labelNames(0)
    End Function

    Private Function LabelVector(table As NumericTable, label As String) As Double()
        Return table.GetLabel(LabelName(table, label))
    End Function

    Private Function ResolveTask(table As NumericTable, label As String, task As String) As String
        Dim name As String = If(task, "auto").Trim.ToLowerInvariant

        Select Case name
            Case "classification", "classifier", "class" : Return "classification"
            Case "regression", "regressor", "regress" : Return "regression"
            Case "auto"
                Return taskOf(table, label)
        End Select

        Throw New ArgumentException($"未知的任务类型 '{task}'，可用：auto / classification / regression", NameOf(task))
    End Function

    Private Function ParseBorutaTask(task As String) As BorutaTask
        Select Case If(task, "auto").Trim.ToLowerInvariant
            Case "classification", "classifier", "class" : Return BorutaTask.Classification
            Case "regression", "regressor", "regress" : Return BorutaTask.Regression
            Case "auto" : Return BorutaTask.Auto
        End Select

        Throw New ArgumentException($"未知的任务类型 '{task}'，可用：auto / classification / regression", NameOf(task))
    End Function

    ''' <summary>
    ''' 标签列看起来像分类编号（整数、且不同取值不多）时判定为分类任务。
    ''' </summary>
    Private Function IsClassification(y As Double()) As Boolean
        Dim distinct As New List(Of Double)

        For Each value As Double In y
            If System.Math.Abs(value - System.Math.Round(value)) > 1.0E-06 Then
                Return False
            End If

            If Not distinct.Any(Function(v) System.Math.Abs(v - value) < 1.0E-06) Then
                Call distinct.Add(value)
            End If

            If distinct.Count > 10 Then
                Return False
            End If
        Next

        Return distinct.Count > 1
    End Function

#End Region

End Module

''' <summary>
''' 集成学习模型对象（脚本可见的模型门面）。
''' <para>
''' 分类模型的 <see cref="predict"/> 返回类别标签（原始的标签值），
''' <see cref="probability"/> 返回与 <see cref="classes"/> 对齐的后验概率向量；
''' 回归模型只提供 <see cref="predict"/>。
''' </para>
''' </summary>
Public Class EnsembleModel

    ''' <summary>集成器种类：``voting`` / ``bagging`` / ``stacking``。</summary>
    Public Property kind As String
    ''' <summary>任务类型：``classification`` / ``regression``。</summary>
    Public Property task As String
    ''' <summary>分类模型的类别标签（升序）。</summary>
    Public Property classes As Double()
    ''' <summary>参与集成的基学习器名称。</summary>
    Public Property learners As String()
    ''' <summary>基模型数量（Bagging 为重采样次数，Voting/Stacking 为学习器个数）。</summary>
    Public Property baseModels As Integer
    ''' <summary>训练期使用的特征维度；0 表示未知。</summary>
    Public Property featureWidth As Integer

    Friend ReadOnly inner As Object

    Friend Sub New(model As Object, kind As String, task As String, learners As String())
        Me.inner = model
        Me.kind = kind
        Me.task = task
        Me.learners = learners
        Me.classes = If(task = "classification", DirectCast(model, IClassifier).Classes, New Double() {})
        Me.featureWidth = BaseFeatureWidth(model)
        Me.baseModels = BaseModelCount(model)
    End Sub

    ''' <summary>基模型数量：直接读集成器自己的 <c>BaseModelCount</c>（Bagging 即重采样次数）。</summary>
    Private Shared Function BaseModelCount(model As Object) As Integer
        If TypeOf model Is VotingClassifier Then Return DirectCast(model, VotingClassifier).BaseModelCount
        If TypeOf model Is BaggingClassifier Then Return DirectCast(model, BaggingClassifier).BaseModelCount
        If TypeOf model Is StackingClassifier Then Return DirectCast(model, StackingClassifier).BaseModelCount
        If TypeOf model Is VotingRegressor Then Return DirectCast(model, VotingRegressor).BaseModelCount
        If TypeOf model Is BaggingRegressor Then Return DirectCast(model, BaggingRegressor).BaseModelCount
        If TypeOf model Is StackingRegressor Then Return DirectCast(model, StackingRegressor).BaseModelCount

        Return 0
    End Function

    Private Shared Function BaseFeatureWidth(model As Object) As Integer
        If TypeOf model Is IFeatureSchema Then
            Return DirectCast(model, IFeatureSchema).FeatureWidth
        End If

        Return 0
    End Function

    Friend Shared Function Classifier(kind As String, model As IClassifier, learners As String()) As EnsembleModel
        Return New EnsembleModel(model, kind, "classification", learners)
    End Function

    Friend Shared Function Regressor(kind As String, model As IRegressor, learners As String()) As EnsembleModel
        Return New EnsembleModel(model, kind, "regression", learners)
    End Function

    Private ReadOnly Property ClassifierModel As IClassifier
        Get
            Return DirectCast(inner, IClassifier)
        End Get
    End Property

    Private ReadOnly Property RegressorModel As IRegressor
        Get
            Return DirectCast(inner, IRegressor)
        End Get
    End Property

    ''' <summary>对单样本做预测：分类返回类别标签，回归返回预测值。</summary>
    Public Function predict(x As Double()) As Double
        If task = "classification" Then
            Dim probability As Double() = ClassifierModel.PredictProbability(x)
            Dim best As Integer = 0

            For i As Integer = 1 To probability.Length - 1
                If probability(i) > probability(best) Then
                    best = i
                End If
            Next

            Return If(classes Is Nothing OrElse classes.Length = 0, best, classes(best))
        End If

        Return RegressorModel.Predict(x)
    End Function

    ''' <summary>分类模型的后验概率向量（与 <see cref="classes"/> 对齐；回归模型返回空数组）。</summary>
    Public Function probability(x As Double()) As Double()
        If task <> "classification" Then
            Return New Double() {}
        End If

        Return ClassifierModel.PredictProbability(x)
    End Function

    ''' <summary>对整个特征矩阵逐行预测。</summary>
    Public Function predictBatch(features As Double()()) As Double()
        Dim out(features.Length - 1) As Double

        For i As Integer = 0 To features.Length - 1
            out(i) = predict(features(i))
        Next

        Return out
    End Function

    ''' <summary>对表格的全部样本做预测（返回与行一一对应的预测值）。</summary>
    Public Function predictTable(table As NumericTable) As Double()
        Return predictBatch(table.features)
    End Function

    ''' <summary>保存为模型包目录，返回目录的绝对路径。</summary>
    Public Function save(directory As String) As String
        Return ensemble.save(Me, directory)
    End Function

    ''' <summary>模型概要（可直接逐行打印）。</summary>
    Public Function describe() As String()
        Dim lines As New List(Of String)

        Call lines.Add($"ensemble({kind}) task={task} base models={baseModels} feature width={featureWidth}")
        Call lines.Add("  learners : " & If(learners Is Nothing, "", String.Join(", ", learners)))

        If task = "classification" Then
            Call lines.Add("  classes  : " & If(classes Is Nothing, "", String.Join(", ", classes.Select(Function(v) v.ToString("G4")))))
        End If

        Return lines.ToArray
    End Function

    Public Overrides Function ToString() As String
        Return $"ensemble({kind}) task={task} learners={If(learners Is Nothing, "", String.Join("+", learners))}"
    End Function
End Class

''' <summary>
''' Boruta 特征选择结果（脚本可见的结果对象）。
''' </summary>
Public Class BorutaResult

    Friend ReadOnly selector As BorutaFeatureSelector

    ''' <summary>被检验的特征列名称。</summary>
    Public Property featureNames As String()
    ''' <summary>每个特征的决策：``Confirmed`` / ``Tentative`` / ``Rejected``。</summary>
    Public Property decisions As String()
    ''' <summary>每个特征是否被确认相关（适合作为列筛选掩码）。</summary>
    Public Property support As Boolean()
    ''' <summary>特征重要性排名（1 为最重要）。</summary>
    Public Property ranking As Integer()
    ''' <summary>每个特征的 Z 分数。</summary>
    Public Property zScores As Double()
    ''' <summary>每个特征的平均重要性。</summary>
    Public Property importances As Double()
    ''' <summary>实际执行的迭代次数。</summary>
    Public Property iterations As Integer
    ''' <summary>实际使用的任务类型：``classification`` / ``regression``。</summary>
    Public Property task As String

    Friend Sub New(selector As BorutaFeatureSelector, featureNames As String())
        Me.selector = selector
        Me.featureNames = featureNames
        Me.decisions = selector.Decisions.Select(Function(d) d.ToString).ToArray
        Me.support = selector.Support
        Me.ranking = selector.Ranking
        Me.zScores = selector.ZScores
        Me.importances = selector.Importances
        Me.iterations = selector.Iterations
        Me.task = If(selector.ResolvedTask = BorutaTask.Regression, "regression", "classification")
    End Sub

    ''' <summary>被确认相关的特征列名称。</summary>
    Public ReadOnly Property selected As String()
        Get
            Dim out As New List(Of String)

            If support Is Nothing Then
                Return New String() {}
            End If

            For i As Integer = 0 To support.Length - 1
                If support(i) Then
                    Call out.Add(featureNames(i))
                End If
            Next

            Return out.ToArray
        End Get
    End Property

    ''' <summary>被确认相关的特征数量。</summary>
    Public ReadOnly Property confirmedCount As Integer
        Get
            Return If(support Is Nothing, 0, support.Count(Function(b) b))
        End Get
    End Property

    ''' <summary>直接选出确认相关的特征列，返回新表（标签列全部保留）。</summary>
    Public Function [select](source As NumericTable) As NumericTable
        Dim keep As String() = selected

        If keep.Length = 0 Then
            Throw New InvalidOperationException("Boruta 没有确认任何特征，无法做列筛选")
        End If

        Return source.Select(keep)
    End Function

    ''' <summary>结果表：Z 分数 / 重要性 / 排名 / 决策（便于 ``stdio.write.csv`` 落盘）。</summary>
    Public Function table() As NumericTable
        If featureNames Is Nothing OrElse featureNames.Length = 0 Then
            Return Nothing
        End If

        Dim labels(3)() As Double

        labels(0) = zScores
        labels(1) = importances
        labels(2) = If(ranking, New Integer() {}).Select(Function(v) CDbl(v)).ToArray
        labels(3) = If(support, New Boolean() {}).Select(Function(b) If(b, 1.0, 0.0)).ToArray

        Return NumericTable.FromRows(
            featureNames,
            Transpose(labels, featureNames.Length),
            {"zScore", "importance", "ranking", "support"})
    End Function

    Private Shared Function Transpose(columns As Double()(), rows As Integer) As Double()()
        Dim matrix(rows - 1)() As Double

        For i As Integer = 0 To rows - 1
            Dim row(columns.Length - 1) As Double

            For j As Integer = 0 To columns.Length - 1
                row(j) = If(columns(j) Is Nothing, Double.NaN, columns(j)(i))
            Next

            matrix(i) = row
        Next

        Return matrix
    End Function

    Public Overrides Function ToString() As String
        Return $"boruta: {confirmedCount}/{If(featureNames, New String() {}).Length} feature(s) confirmed in {iterations} iteration(s)"
    End Function
End Class
