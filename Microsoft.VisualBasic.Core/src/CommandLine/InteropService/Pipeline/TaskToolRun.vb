Namespace CommandLine.InteropService.Pipeline

    Public Class TaskToolRun

        Public ReadOnly Property Success As Boolean
            Get
                Return ExitCode = 0
            End Get
        End Property

        Public Property ExitCode As Integer
        Public Property StdOut As String = String.Empty
        Public Property StdErr As String = String.Empty
        Public Property ErrorMessage As String = String.Empty

        Public Shared Function RunTool(exe As String, args As String(), workDir As String, Optional timeoutMs As Integer = 0) As TaskToolRun
            Dim result As New TaskToolRun()
            Try
                Dim psi As New ProcessStartInfo With {
                    .FileName = exe,
                    .UseShellExecute = False,
                    .RedirectStandardOutput = True,
                    .RedirectStandardError = True,
                    .CreateNoWindow = True
                }
                If Not String.IsNullOrWhiteSpace(workDir) Then
                    Call workDir.MakeDir
                End If

                psi.WorkingDirectory = workDir

                For Each arg In args
                    psi.ArgumentList.Add(arg)
                Next

                Using proc As Process = Process.Start(psi)
                    If proc Is Nothing Then
                        result.ErrorMessage = "failed to start process " & exe
                        Return result
                    End If
                    Dim outTask = proc.StandardOutput.ReadToEndAsync()
                    Dim errTask = proc.StandardError.ReadToEndAsync()
                    If timeoutMs > 0 Then
                        If Not proc.WaitForExit(timeoutMs) Then
                            Try
                                proc.Kill(True)
                            Catch
                            End Try
                            result.ExitCode = -1
                            result.ErrorMessage = "tool timed out after " & timeoutMs & " ms: " & exe
                            Return result
                        End If
                    Else
                        proc.WaitForExit()
                    End If
                    result.StdOut = outTask.GetAwaiter().GetResult()
                    result.StdErr = errTask.GetAwaiter().GetResult()
                    result.ExitCode = proc.ExitCode
                    ' result.Success = proc.ExitCode = 0
                End Using
            Catch ex As Exception
                ' result.Success = False
                result.ExitCode = -1
                result.ErrorMessage = ex.Message
            End Try
            Return result
        End Function
    End Class
End Namespace