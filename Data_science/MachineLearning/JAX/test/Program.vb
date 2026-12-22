Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Debugging

Namespace Tests

    Module Program

        Sub Main(args As String())
            Call DebugAudit.Reset()

            Call BackendTests.Run()
            Call GradTests.Run()
            Call VMapTests.Run()
            Call JitTests.Run()
            Call CompositionTests.Run()

            Dim report As String = Path.Combine(AppContext.BaseDirectory, "jax-test-report.json")

            Call DebugAudit.SaveReport(report)
            Call Console.WriteLine(DebugAudit.Dump())
            Call Console.WriteLine($"report saved to: {report}")
            Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

            Environment.ExitCode = If(DebugAudit.FailureCount = 0, 0, 1)
        End Sub

    End Module

End Namespace
