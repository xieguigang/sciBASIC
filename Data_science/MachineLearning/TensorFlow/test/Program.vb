' /********************************************************************************/
'  TensorFlow.Keras 控制台测试入口
'
'  按仓库约定使用 DebugAudit 记录断言并生成报告；退出码 = 失败数。
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging

    Module Program

        Function Main(args As String()) As Integer
            Call Console.WriteLine("== Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras 测试")
            Call DebugAudit.Reset()
            DebugAudit.MaxEvents = 65536

            Try
                Call suites.GradientCheck.Run()
            Catch ex As Exception
                Call DebugAudit.Test(False, $"GradientCheck 套件崩溃：{ex.Message}")
                Call DebugAudit.Mark("gradient.crash", ex.ToString())
            End Try

            Try
                Call suites.TrainingTests.Run()
            Catch ex As Exception
                Call DebugAudit.Test(False, $"TrainingTests 套件崩溃：{ex.Message}")
                Call DebugAudit.Mark("training.crash", ex.ToString())
            End Try

            Try
                Call suites.FunctionalTests.Run()
            Catch ex As Exception
                Call DebugAudit.Test(False, $"FunctionalTests 套件崩溃：{ex.Message}")
                Call DebugAudit.Mark("functional.crash", ex.ToString())
            End Try

            Try
                Call suites.ConvNetTests.Run()
            Catch ex As Exception
                Call DebugAudit.Test(False, $"ConvNetTests 套件崩溃：{ex.Message}")
                Call DebugAudit.Mark("conv.crash", ex.ToString())
            End Try

            Try
                Call suites.RecurrentTests.Run()
            Catch ex As Exception
                Call DebugAudit.Test(False, $"RecurrentTests 套件崩溃：{ex.Message}")
                Call DebugAudit.Mark("recurrent.crash", ex.ToString())
            End Try

            Try
                Call suites.SerializationTests.Run()
            Catch ex As Exception
                Call DebugAudit.Test(False, $"SerializationTests 套件崩溃：{ex.Message}")
                Call DebugAudit.Mark("serialization.crash", ex.ToString())
            End Try

            Try
                Call suites.Fp32Tests.Run()
            Catch ex As Exception
                Call DebugAudit.Test(False, $"Fp32Tests 套件崩溃：{ex.Message}")
                Call DebugAudit.Mark("fp32.crash", ex.ToString())
            End Try

            Try
                Call suites.NDRuntimeTests.Run()
            Catch ex As Exception
                Call DebugAudit.Test(False, $"NDRuntimeTests 套件崩溃：{ex.Message}")
                Call DebugAudit.Mark("nd.crash", ex.ToString())
            End Try

            Dim report As String = IO.Path.Combine(AppContext.BaseDirectory, "tensorflow-keras-test-report.json")
            Call DebugAudit.SaveReport(report)

            Call Console.WriteLine(DebugAudit.Dump())
            Call Console.WriteLine($"report saved to: {report}")
            Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

            Return DebugAudit.FailureCount
        End Function

    End Module
