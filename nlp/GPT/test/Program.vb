Imports System.IO
Imports SysIO = System.IO
Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging

''' <summary>审计入口：生成 DebugAudit 报告并按失败数返回退出码。</summary>
Module Program

    Private Const ReportName As String = "gpt-audit-report.json"

    Function Main() As Integer
        Dim report As String = SysIO.Path.Combine(AppContext.BaseDirectory, ReportName)
        Dim root As String = SysIO.Path.Combine(AppContext.BaseDirectory, "gpt-audit-" & Guid.NewGuid().ToString("N"))

        Call DebugAudit.Reset()
        DebugAudit.MaxEvents = 4096
        Call DebugAudit.Mark("gpt audit started")

        Try
            Call SysIO.Directory.CreateDirectory(root)
            Call RunSuite("tokenizer", AddressOf TokenizerAudit.Run, root)
            Call RunSuite("config", AddressOf ConfigAudit.Run, root)
            Call RunSuite("batch", AddressOf BatchAudit.Run, root)
            Call RunSuite("training", AddressOf TrainingAudit.Run, root)
            Call RunSuite("generation", AddressOf GenerationAudit.Run, root)
            Call RunSuite("checkpoint", AddressOf CheckpointAudit.Run, root)
            Call RunSuite("gpt2-model", AddressOf Gpt2ModelAudit.Run, root)
            Call RunSuite("gpt2-generation", AddressOf Gpt2GenerationAudit.Run, root)
            Call RunSuite("gpt2-huggingface", AddressOf Gpt2HuggingFaceAudit.Run, root)
        Catch ex As Exception
            Call DebugAudit.Test(False, $"审计套件不应抛出未处理异常：{ex.Message}")
            Call DebugAudit.Mark("audit.crash", ex.ToString())
        Finally
            Try
                If SysIO.Directory.Exists(root) Then
                    Call SysIO.Directory.Delete(root, recursive:=True)
                End If
            Catch
                ' 临时目录清理失败不影响审计结果
            End Try
        End Try

        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"report saved to: {report}")
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Return DebugAudit.FailureCount
    End Function

    Private Sub RunSuite(name As String, action As Action(Of String), root As String)
        Call DebugAudit.Mark("suite." & name)
        Try
            action(root)
        Catch ex As Exception
            Call DebugAudit.Test(False, $"{name} 审计组抛出未处理异常：{ex.Message}")
            Call DebugAudit.Mark("suite." & name & ".crash", ex.ToString())
        End Try
    End Sub

End Module
