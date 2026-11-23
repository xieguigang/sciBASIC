Imports System.IO
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data
Imports Microsoft.VisualBasic.DataMining.AnomalyDetection
Imports Microsoft.VisualBasic.DataMining.AnomalyDetection.Algorithms
Imports Microsoft.VisualBasic.Math
Imports std = System.Math

''' <summary>
    ''' 异常检测框架自检程序：使用 DebugAudit 记录断言并输出 JSON 报告。
    ''' </summary>
    Public Module Program

        Private ReadOnly SampleCount As Integer = 64
        Private ReadOnly OutlierIndices As Integer() = New Integer() {60, 61, 62, 63}

        Function Main(args As String()) As Integer
            Call DebugAudit.Reset()

            Dim data As Double()() = CreateDataSet()
            Dim options As New AnomalyOptions With {
                .K = 5,
                .Seed = 12345,
                .Contamination = 4.0R / 64.0R,
                .NumberOfTrees = 100,
                .SubSampleSize = 32,
                .Trials = 5
            }

            Call DebugAudit.Mark("1. 算法注册与名称解析")
            Call TestRegistry()

            Call DebugAudit.Mark("2. 八种算法输出契约")
            For Each method As AnomalyMethod In AnomalyDetector.Methods()
                Call TestOutputContract(data, method, options)
            Next

            Call DebugAudit.Mark("3. 离群点排名与标签数量")
            Call TestRanking(data, options)

            Call DebugAudit.Mark("4. 统一入口与直接调用一致性")
            Call TestFacade(data, options)

            Call DebugAudit.Mark("5. NumericTable 适配与 JSON 输出")
            Call TestTableAdapter(data, options)

            Call DebugAudit.Mark("6. 随机种子可重复性")
            Call TestReproducibility(data, options)

            Call DebugAudit.Mark("7. 参数边界检查")
            Call TestValidation(data, options)

            Dim failures As Integer = DebugAudit.FailureCount
            Dim report As String = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "results", "anomaly-audit.json"))
            Call DebugAudit.SaveReport(report)
            Call Console.WriteLine($"{SampleCount} samples, {failures} failure(s); report: {report}")
            Return If(failures = 0, 0, 1)
        End Function

        ''' <summary>
        ''' 构造二维合成数据：60 个沿 x 轴拉长的正常点 + 4 个沿 y 轴的明显离群点。
        ''' </summary>
        Private Function CreateDataSet() As Double()()
            Dim random As New Random(2026)
            Dim data As Double()() = New Double(SampleCount - 1)() {}

            For i As Integer = 0 To SampleCount - 5
                Dim x As Double = RandomExtensions.NextGaussian(random, 0.0R, 3.0R)
                Dim y As Double = RandomExtensions.NextGaussian(random, 0.0R, 0.3R)
                data(i) = New Double() {x, y}
            Next

            data(60) = New Double() {0.0R, 40.0R}
            data(61) = New Double() {1.0R, -40.0R}
            data(62) = New Double() {-1.0R, 40.0R}
            data(63) = New Double() {0.0R, -41.0R}
            Return data
        End Function

        ''' <summary>
        ''' 构造各向同性数据：孤立森林依赖轴平行切分，离群点需要在两个维度上都远离主体。
        ''' </summary>
        Private Function CreateIsotropicData() As Double()()
            Dim random As New Random(2026)
            Dim data As Double()() = New Double(SampleCount - 1)() {}

            For i As Integer = 0 To SampleCount - 5
                data(i) = New Double() {RandomExtensions.NextGaussian(random, 0.0R, 3.0R),
                                         RandomExtensions.NextGaussian(random, 0.0R, 3.0R)}
            Next

            data(60) = New Double() {40.0R, 40.0R}
            data(61) = New Double() {-40.0R, -40.0R}
            data(62) = New Double() {40.0R, -40.0R}
            data(63) = New Double() {-40.0R, 40.0R}
            Return data
        End Function

        Private Sub TestRegistry()
            Call DebugAudit.AreEqual(8, AnomalyDetector.Methods().Count(), "8 registered algorithms")
            Call DebugAudit.AreEqual(AnomalyMethod.ThreeSigma, AnomalyDetector.Parse("3sigma"), "parse 3sigma")
            Call DebugAudit.AreEqual(AnomalyMethod.ZScore, AnomalyDetector.Parse("z-score"), "parse z-score")
            Call DebugAudit.AreEqual(AnomalyMethod.LOF, AnomalyDetector.Parse("lof"), "parse lof")
            Call DebugAudit.AreEqual(AnomalyMethod.COF, AnomalyDetector.Parse("cof"), "parse cof")
            Call DebugAudit.AreEqual(AnomalyMethod.SOS, AnomalyDetector.Parse("sos"), "parse sos")
            Call DebugAudit.AreEqual(AnomalyMethod.IsolationForest, AnomalyDetector.Parse("iforest"), "parse iforest")
            Call DebugAudit.AreEqual(AnomalyMethod.PCA, AnomalyDetector.Parse("pca"), "parse pca")
        End Sub

        Private Sub TestOutputContract(data As Double()(), method As AnomalyMethod, options As AnomalyOptions)
            Dim result As AnomalyResult = AnomalyDetector.Detect(data, method, options)
            Dim name As String = method.ToString()

            Call DebugAudit.AreEqual(data.Length, result.Scores.Length, $"{name}: score length")
            Call DebugAudit.AreEqual(data.Length, result.Labels.Length, $"{name}: label length")
            Call DebugAudit.AreEqual(data.Length, result.Ranking.Length, $"{name}: ranking length")
            Call DebugAudit.Test(Not result.Scores.Any(Function(x) Double.IsNaN(x) OrElse Double.IsInfinity(x)), $"{name}: finite scores")
            Call DebugAudit.Test(Double.IsFinite(result.Cutoff), $"{name}: finite cutoff")
            Call DebugAudit.Test(result.AnomalyCount >= 1 AndAlso result.AnomalyCount <= 12, $"{name}: label count")
        End Sub

        Private Sub TestRanking(data As Double()(), options As AnomalyOptions)
            For Each method As AnomalyMethod In {AnomalyMethod.KNN, AnomalyMethod.LOF, AnomalyMethod.COF,
                                                 AnomalyMethod.SOS, AnomalyMethod.IsolationForest,
                                                 AnomalyMethod.PCA}
                Dim source As Double()() = If(method = AnomalyMethod.IsolationForest, CreateIsotropicData(), data)
                Dim result As AnomalyResult = AnomalyDetector.Detect(source, method, options)
                Dim top As Integer() = result.Ranking.Take(8).ToArray()

                For Each index As Integer In OutlierIndices
                    Call DebugAudit.Test(top.Contains(index), $"{method}: injected outlier {index} in top 8")
                Next
            Next

            For Each method As AnomalyMethod In {AnomalyMethod.ThreeSigma, AnomalyMethod.ZScore}
                Dim result As AnomalyResult = AnomalyDetector.Detect(data, method, options)
                Dim top As Integer() = result.Ranking.Take(8).ToArray()

                For Each index As Integer In OutlierIndices
                    Call DebugAudit.Test(top.Contains(index), $"{method}: injected outlier {index} in top 8")
                Next
            Next
        End Sub

        Private Sub TestFacade(data As Double()(), options As AnomalyOptions)
            Dim direct As AnomalyResult = New KNNDetector().Detect(data, options)
            Dim facade As AnomalyResult = AnomalyDetector.Detect(data, AnomalyMethod.KNN, options)

            For i As Integer = 0 To data.Length - 1
                Call DebugAudit.Test(std.Abs(direct.Scores(i) - facade.Scores(i)) < 0.000000001R,
                                     $"knn facade score[{i}]")
            Next

            Dim byName As AnomalyResult = data.DetectAnomalies("pca", options)
            Dim byEnum As AnomalyResult = data.DetectAnomalies(AnomalyMethod.PCA, options)
            Call DebugAudit.AreEqual(byEnum.Scores.Length, byName.Scores.Length, "string overload dispatch")
        End Sub

        Private Sub TestTableAdapter(data As Double()(), options As AnomalyOptions)
            Dim table As New NumericTable(data)
            table.rowNames = Enumerable.Range(0, data.Length).Select(Function(i) $"sample-{i}").ToArray()

            Dim result As AnomalyResult = table.DetectAnomalies(AnomalyMethod.PCA, options)
            Call DebugAudit.AreEqual(table.rowNames.Length, result.RowNames.Length, "table row names")
            Call DebugAudit.AreEqual("sample-0", result.RowNames(0), "first row name")

            Dim withLabels As NumericTable = result.ApplyTo(table)
            Call DebugAudit.AreEqual(2, withLabels.nlabels, "score and flag label columns")
            Call DebugAudit.AreEqual(data.Length, withLabels.nsamples, "table row count preserved")
            Call DebugAudit.Test(result.ToJson().Length > 10, "JSON serialization")
        End Sub

        Private Sub TestReproducibility(data As Double()(), options As AnomalyOptions)
            For Each method As AnomalyMethod In {AnomalyMethod.SOS, AnomalyMethod.IsolationForest}
                Dim first As AnomalyResult = AnomalyDetector.Detect(data, method, options)
                Dim second As AnomalyResult = AnomalyDetector.Detect(data, method, options)

                For i As Integer = 0 To data.Length - 1
                    Call DebugAudit.Test(std.Abs(first.Scores(i) - second.Scores(i)) < 0.000000001R,
                                         $"{method}: seeded score[{i}]")
                Next
            Next
        End Sub

        Private Sub TestValidation(data As Double()(), options As AnomalyOptions)
            Call DebugAudit.CheckThrows(Of ArgumentException)(AddressOf EmptyDataThrows)
            Call DebugAudit.CheckThrows(Of ArgumentOutOfRangeException)(AddressOf LargeKThrows)
            Call DebugAudit.Test(AnomalyDetector.GetDetector(AnomalyMethod.LOF).Name = "lof", "detector name")
        End Sub

        Private Sub EmptyDataThrows()
            Dim empty As Double()() = Array.Empty(Of Double())()
            Dim result As AnomalyResult = AnomalyDetector.Detect(empty, AnomalyMethod.KNN)
        End Sub

        Private Sub LargeKThrows()
            Dim bad As New AnomalyOptions With {.K = SampleCount + 1}
            Dim result As AnomalyResult = AnomalyDetector.Detect(CreateDataSet(), AnomalyMethod.KNN, bad)
        End Sub
    End Module
