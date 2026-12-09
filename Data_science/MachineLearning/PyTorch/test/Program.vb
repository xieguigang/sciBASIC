Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging

Namespace Tests

    ''' <summary>
    ''' PyTorch 风格 API 的测试入口：梯度校验、模块与 state_dict、<c>.pt</c> 互操作、端到端训练。
    ''' </summary>
    ''' <remarks>
    ''' 结果通过 <see cref="DebugAudit"/> 记录，并写出 <c>pytorch-test-report.txt</c>；
    ''' 退出码 0 表示全部通过。
    ''' </remarks>
    Module Program

        Sub Main(args As String())
            Call Console.WriteLine("== Microsoft.VisualBasic.MachineLearning.PyTorch 测试")

            Call DebugAudit.Reset()

            Call GradCheck.Run()
            Call ModuleTests.Run()
            Call InteropTests.Run()
            Call TrainingTests.Run()

            Dim report As String = IO.Path.Combine(AppContext.BaseDirectory, "pytorch-test-report.txt")

            Call DebugAudit.SaveReport(report)

            Call Console.WriteLine()
            Call Console.WriteLine(DebugAudit.Dump())
            Call Console.WriteLine($"report saved to: {report}")
            Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

            Environment.ExitCode = If(DebugAudit.FailureCount = 0, 0, 1)
        End Sub

    End Module

End Namespace
