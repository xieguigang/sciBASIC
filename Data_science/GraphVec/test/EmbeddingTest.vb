' =============================================================================
' GraphEmbedding 知识图谱嵌入算法测试(ComplEx 家族)
'
' 用法: dotnet run -- embedtest
'
' 1. TestAdaGradDeterministic  : 固定矩阵状态下执行一次 AdaGrad 梯度下降,
'                                结果矩阵校验和与基线文件逐值比对
' 2. TestEvaluationDeterministic: 固定矩阵下的 Evaluation 排序指标与基线比对
' 3. TestShuffleInvariance     : randomShuffle 前后的三元组多重集不变
' 4. TestEndToEndLearn         : 小数据集端到端 ComplEx 训练 + 测试集评估
'
' 首次运行时记录基线文件 GraphEmbedding-baseline.txt,
' 之后运行时会与基线做精确比对(容差 1e-9), 用于确保优化不改变数值结果
' =============================================================================

Imports System.Diagnostics
Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.GraphTheory.GraphEmbedding.complex
Imports Microsoft.VisualBasic.Data.GraphTheory.GraphEmbedding.struct
Imports Microsoft.VisualBasic.Linq

Module EmbeddingTest

    ReadOnly baselineFile As String = App.CurrentDirectory & "/GraphEmbedding-baseline.txt"
    ReadOnly dataDir As String = App.CurrentDirectory & "/embed_test_data"
    ReadOnly baselineValues As New Dictionary(Of String, String)

    ' T1/T2 共用的维度参数
    Const nEntities As Integer = 20
    Const nRelations As Integer = 5
    Const nFactors As Integer = 8

    Sub Run()
        Dim failure0 As Integer = DebugAudit.FailureCount
        Dim isBaseline As Boolean = Not File.Exists(baselineFile)

        If isBaseline Then
            Console.WriteLine("baseline file not found, record baseline values.")
        Else
            Console.WriteLine("compare with baseline file.")
        End If

        Call TestAdaGradDeterministic(isBaseline)
        Call TestEvaluationDeterministic(isBaseline)
        Call TestShuffleInvariance(isBaseline)
        Call TestEndToEndLearn()

        Dim failures As Integer = DebugAudit.FailureCount - failure0

        If isBaseline Then
            Call File.WriteAllLines(baselineFile, baselineValues _
                .Select(Function(kv) $"{kv.Key}={kv.Value}") _
                .ToArray)
            Console.WriteLine($"baseline values saved: {baselineFile}")
        End If

        Console.WriteLine()
        Console.WriteLine($"total assertion failures: {failures}")
        Console.WriteLine(DebugAudit.Dump())
        Call DebugAudit.SaveReport(App.CurrentDirectory & "/GraphEmbeddingTest-report.json")

        Environment.ExitCode = If(failures = 0, 0, 1)
    End Sub

    ''' <summary>
    ''' 基线值的记录与比对:
    ''' 基线文件不存在则记录, 否则与基线精确比对
    ''' </summary>
    Sub CheckBaseline(key As String, value As Double, isBaseline As Boolean)
        If isBaseline Then
            Call baselineValues.Add(key, value.ToString("G17"))
        Else
            Dim expected As Double = baseline(key)

            DebugAudit.Check(System.Math.Abs(value - expected) <= 0.000000001 * System.Math.Max(1.0, System.Math.Abs(expected)),
                $"{key} = {value.ToString("G17")} should match baseline {expected.ToString("G17")}")
        End If
    End Sub

    Sub CheckBaselineText(key As String, value As String, isBaseline As Boolean)
        If isBaseline Then
            Call baselineValues.Add(key, value)
        Else
            Dim expected As String = baselineText(key)

            DebugAudit.Check(value = expected,
                $"{key} should match baseline text value")
        End If
    End Sub

    Function baseline(key As String) As Double
        Return Double.Parse(baselineText(key))
    End Function

    Function baselineText(key As String) As String
        For Each line As String In File.ReadAllLines(baselineFile)
            Dim i As Integer = line.IndexOf("="c)

            If i > 0 AndAlso line.Substring(0, i) = key Then
                Return line.Substring(i + 1)
            End If
        Next

        Throw New KeyNotFoundException($"baseline key '{key}' is not found")
    End Function

    ''' <summary>
    ''' 使用固定随机数填充矩阵(排除库内部的 initializeGaussian 随机数消耗顺序差异)
    ''' </summary>
    Sub FillMatrix(m As Matrix, rnd As Random)
        For i As Integer = 0 To m.rows() - 1
            For j As Integer = 0 To m.columns() - 1
                Call m.set(i, j, rnd.NextDouble)
            Next
        Next
    End Sub

    ''' <summary>
    ''' T1: 固定矩阵状态下的一次 AdaGrad 梯度下降
    ''' (梯度计算和参数更新路径上没有任何随机数, 结果完全确定)
    ''' </summary>
    Sub TestAdaGradDeterministic(isBaseline As Boolean)
        Console.WriteLine("==> TestAdaGradDeterministic")

        Dim rnd As New Random(42)
        Dim mRealE As New Matrix(nEntities, nFactors)
        Dim mRealR As New Matrix(nRelations, nFactors)
        Dim mImagE As New Matrix(nEntities, nFactors)
        Dim mImagR As New Matrix(nRelations, nFactors)
        Dim gRealE As New Matrix(nEntities, nFactors)
        Dim gRealR As New Matrix(nRelations, nFactors)
        Dim gImagE As New Matrix(nEntities, nFactors)
        Dim gImagR As New Matrix(nRelations, nFactors)
        Dim sRealE As New Matrix(nEntities, nFactors)
        Dim sRealR As New Matrix(nRelations, nFactors)
        Dim sImagE As New Matrix(nEntities, nFactors)
        Dim sImagR As New Matrix(nRelations, nFactors)

        Call FillMatrix(mRealE, rnd)
        Call FillMatrix(mRealR, rnd)
        Call FillMatrix(mImagE, rnd)
        Call FillMatrix(mImagR, rnd)

        Dim posTriples As New List(Of Triple) From {
            New Triple(1, 2, 3), New Triple(4, 5, 1), New Triple(0, 7, 2)
        }
        Dim headNegTriples As New List(Of Triple) From {
            New Triple(9, 2, 3), New Triple(11, 2, 3)
        }
        Dim tailNegTriples As New List(Of Triple) From {
            New Triple(1, 13, 3), New Triple(4, 17, 1), New Triple(0, 3, 2)
        }

        Dim ada As New AdaGrad(
            posTriples, headNegTriples, tailNegTriples,
            mRealE, mRealR, mImagE, mImagR,
            gRealE, gRealR, gImagE, gImagR,
            sRealE, sRealR, sImagE, sImagR,
            0.1, 0.001)

        Call ada.gradientDescent()

        Call CheckBaseline("adagrad_sumRealE", MatrixSum(mRealE), isBaseline)
        Call CheckBaseline("adagrad_sumRealR", MatrixSum(mRealR), isBaseline)
        Call CheckBaseline("adagrad_sumImagE", MatrixSum(mImagE), isBaseline)
        Call CheckBaseline("adagrad_sumImagR", MatrixSum(mImagR), isBaseline)
        Call CheckBaseline("adagrad_sumGSquareRealE", MatrixSum(sRealE), isBaseline)
        Call CheckBaseline("adagrad_sumGSquareRealR", MatrixSum(sRealR), isBaseline)
        Call CheckBaseline("adagrad_sumGSquareImagE", MatrixSum(sImagE), isBaseline)
        Call CheckBaseline("adagrad_sumGSquareImagR", MatrixSum(sImagR), isBaseline)
        Call CheckBaseline("adagrad_sumGradientRealE", MatrixSum(gRealE), isBaseline)
    End Sub

    Function MatrixSum(m As Matrix) As Double
        Dim sum As Double = 0

        For i As Integer = 0 To m.rows() - 1
            For j As Integer = 0 To m.columns() - 1
                sum += m.get(i, j)
            Next
        Next

        Return sum
    End Function

    ''' <summary>
    ''' 生成测试用的小型三元组数据文件
    ''' </summary>
    Sub PrepareDataFiles(Optional scale As Boolean = False, Optional xl As Boolean = False)
        Call Directory.CreateDirectory(dataDir)

        Dim eCount As Integer = If(xl, 5000, If(scale, 1000, nEntities))
        Dim rCount As Integer = If(xl, 100, If(scale, 40, nRelations))
        Dim nTrain As Integer = If(xl, 100000, If(scale, 20000, 120))
        Dim nValid As Integer = If(xl, 1000, If(scale, 500, 20))
        Dim nTest As Integer = If(xl, 2000, If(scale, 1000, 30))
        Dim rnd As New Random(7)
        Dim train As New HashSet(Of String)
        Dim valid As New HashSet(Of String)
        Dim test As New HashSet(Of String)

        While train.Count < nTrain
            Dim h As Integer = rnd.Next(eCount)
            Dim t As Integer = rnd.Next(eCount)
            Dim r As Integer = rnd.Next(rCount)

            If h <> t Then
                Call train.Add($"{h}&{r}&{t}")
            End If
        End While
        While valid.Count < nValid
            Dim h As Integer = rnd.Next(eCount)
            Dim t As Integer = rnd.Next(eCount)
            Dim r As Integer = rnd.Next(rCount)

            If h <> t Then
                Call valid.Add($"{h}&{r}&{t}")
            End If
        End While
        While test.Count < nTest
            Dim h As Integer = rnd.Next(eCount)
            Dim t As Integer = rnd.Next(eCount)
            Dim r As Integer = rnd.Next(rCount)

            If h <> t Then
                Call test.Add($"{h}&{r}&{t}")
            End If
        End While

        ' 三元组文件格式: head TAB relation TAB tail
        Dim toLine As Func(Of String, String) =
            Function(s As String)
                Dim t As String() = s.Split("&"c)
                Return $"{t(0)}" & vbTab & $"{t(1)}" & vbTab & $"{t(2)}"
            End Function

        Call File.WriteAllLines(dataDir & "/train.txt", train.Select(toLine).ToArray)
        Call File.WriteAllLines(dataDir & "/valid.txt", valid.Select(toLine).ToArray)
        Call File.WriteAllLines(dataDir & "/test.txt", test.Select(toLine).ToArray)
        Call File.WriteAllLines(dataDir & "/all.txt", train.Concat(valid).Concat(test).Select(toLine).ToArray)
    End Sub

    ''' <summary>
    ''' T2: 固定矩阵下的 Evaluation 排序指标(纯确定性计算)
    ''' </summary>
    Sub TestEvaluationDeterministic(isBaseline As Boolean)
        Console.WriteLine("==> TestEvaluationDeterministic")

        Call PrepareDataFiles()

        Dim rnd As New Random(1234)
        Dim mRealE As New Matrix(nEntities, nFactors)
        Dim mRealR As New Matrix(nRelations, nFactors)
        Dim mImagE As New Matrix(nEntities, nFactors)
        Dim mImagR As New Matrix(nRelations, nFactors)

        Call FillMatrix(mRealE, rnd)
        Call FillMatrix(mRealR, rnd)
        Call FillMatrix(mImagE, rnd)
        Call FillMatrix(mImagR, rnd)

        Dim testTriples As New TripleSet(nEntities, nRelations)
        Call testTriples.load(dataDir & "/test.txt", -1)

        Dim allDict As New TripleDict()
        Call allDict.load(dataDir & "/all.txt")

        Dim eval As New Evaluation(testTriples, allDict.tripleDict(), mRealE, mRealR, mImagE, mImagR)
        Call eval.calculateMetrics()

        Call CheckBaseline("eval_MRR", eval.dMRR, isBaseline)
        Call CheckBaseline("eval_MeanRank", eval.dMeanRank, isBaseline)
        Call CheckBaseline("eval_Median", eval.dMedian, isBaseline)
        Call CheckBaseline("eval_Hits1", eval.dHits1, isBaseline)
        Call CheckBaseline("eval_Hits3", eval.dHits3, isBaseline)
        Call CheckBaseline("eval_Hits5", eval.dHits5, isBaseline)
        Call CheckBaseline("eval_Hits10", eval.dHits10, isBaseline)
    End Sub

    ''' <summary>
    ''' T3: randomShuffle 前后的三元组多重集必须完全一致
    ''' </summary>
    Sub TestShuffleInvariance(isBaseline As Boolean)
        Console.WriteLine("==> TestShuffleInvariance")

        Call PrepareDataFiles()

        Dim ts As New TripleSet(nEntities, nRelations)
        Call ts.load(dataDir & "/train.txt", -1)

        Dim before As String = MultisetKey(ts)
        Call ts.randomShuffle()
        Dim after As String = MultisetKey(ts)

        Call CheckBaselineText("shuffle_multiset", before, isBaseline)
        DebugAudit.Check(before = after,
            "randomShuffle should keep the multiset of triples unchanged")
    End Sub

    Function MultisetKey(ts As TripleSet) As String
        Dim items As String() = New String(ts.triples() - 1) {}

        For i As Integer = 0 To ts.triples() - 1
            Dim t As Triple = ts.get(i)
            items(i) = $"{t.head()}&{t.relation()}&{t.tail()}"
        Next

        Array.Sort(items)
        Return String.Join("|", items)
    End Function

    ''' <summary>
    ''' 大规模端到端性能基准: 1000 实体, 40 关系, 20000 训练三元组, k=50
    ''' 以及超大规模: 5000 实体, 100 关系, 100000 训练三元组, k=100
    ''' </summary>
    Sub RunBenchmark()
        Console.WriteLine("==> EmbeddingBenchmark (scale)")
        Call TestEndToEndLearn(scale:=True)

        Console.WriteLine()
        Console.WriteLine("==> EmbeddingBenchmark (xl)")
        Call TestEndToEndLearn(xl:=True)
    End Sub

    ''' <summary>
    ''' T4: 端到端的 ComplEx 训练 + 测试集评估
    ''' (训练过程使用随机负采样, 无法精确比对, 只验证可以正常完成并且指标有限)
    ''' </summary>
    Sub TestEndToEndLearn(Optional scale As Boolean = False, Optional xl As Boolean = False)
        Console.WriteLine("==> TestEndToEndLearn")

        Call PrepareDataFiles(scale, xl)
        Call Directory.CreateDirectory("model")
        Call Directory.CreateDirectory("log")

        Dim eCount As Integer = If(xl, 5000, If(scale, 1000, nEntities))
        Dim rCount As Integer = If(xl, 100, If(scale, 40, nRelations))

        Dim model As New ComplEx With {
            .m_NumFactor = If(xl, 100, If(scale, 50, nFactors)),
            .m_Lambda = 0.001,
            .m_Gamma = 0.1,
            .m_NumNegative = If(xl, 20, 10),
            .m_NumBatch = If(xl, 200, If(scale, 100, 20)),
            .m_NumIteration = If(xl, 1, If(scale, 2, 3)),
            .m_OutputIterSkip = If(xl, 1, If(scale, 2, 1))
        }

        Dim sw As Stopwatch = Stopwatch.StartNew()

        Call model.initialization(
            rCount.ToString, eCount.ToString,
            dataDir & "/train.txt", dataDir & "/valid.txt", dataDir & "/test.txt",
            dataDir & "/all.txt", Nothing)

        Dim initMs As Long = sw.ElapsedMilliseconds
        Call model.learn()
        sw.Stop()

        Console.WriteLine($"data init time: {initMs} ms")
        Console.WriteLine($"end-to-end learn time: {sw.ElapsedMilliseconds - initMs} ms (includes the final test set evaluation)")

        Dim logFile As String = Directory _
            .GetFiles("log", $"log-k{model.m_NumFactor}*.txt") _
            .OrderBy(Function(f) File.GetLastWriteTime(f)) _
            .LastOrDefault

        DebugAudit.Check(logFile IsNot Nothing, "the training log file should be generated")

        If logFile IsNot Nothing Then
            Dim mrr As Double = Double.Parse(File.ReadAllLines(logFile) _
                .Where(Function(l) l.StartsWith("MRR:" & vbTab)) _
                .FirstOrDefault _
                .Substring(5))

            DebugAudit.Check(Not Double.IsNaN(mrr) AndAlso Not Double.IsInfinity(mrr),
                $"MRR metric should be finite: {mrr}")
            Console.WriteLine($"end-to-end MRR: {mrr}")
        End If
    End Sub

End Module
