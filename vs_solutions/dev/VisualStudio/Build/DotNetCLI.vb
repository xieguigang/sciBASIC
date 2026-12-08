#Region "Microsoft.VisualBasic::2597a5d0b772781c21ffa4513216946e, vs_solutions\dev\VisualStudio\Build\DotNetCLI.vb"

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

    '   Total Lines: 310
    '    Code Lines: 220 (70.97%)
    ' Comment Lines: 62 (20.00%)
    '    - Xml Docs: 100.00%
    ' 
    '   Blank Lines: 28 (9.03%)
    '     File Size: 12.20 KB


    '     Module DotNetCLI
    ' 
    '         Function: Build, BuildProject, BuildSolution, IsDotNetAvailable
    '                   BuildTarget, InvalidResult, QuoteArgument, TokenizeArguments
    ' 
    ' /********************************************************************************/

#End Region

Imports System
Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading.Tasks

Namespace Build

    ''' <summary>
    ''' A command line wrapper around <c>dotnet build</c> for Visual Basic project
    ''' files and XML solution files. Both output streams are captured and parsed
    ''' into structured build diagnostics.
    ''' </summary>
    Public Module DotNetCLI

        ''' <summary>
        ''' Build a Visual Basic project or an XML solution file.
        ''' </summary>
        ''' <param name="target">A ``.vbproj`` or ``.slnx`` file path.</param>
        ''' <param name="options">Optional build arguments.</param>
        ''' <param name="workDir">Optional working directory. Defaults to the target directory.</param>
        ''' <param name="timeoutMs">Optional timeout in milliseconds. Zero means no timeout.</param>
        ''' <returns>A structured <see cref="BuildResult"/> instance.</returns>
        Public Function Build(target As String,
                              Optional options As DotNetBuildOptions = Nothing,
                              Optional workDir As String = Nothing,
                              Optional timeoutMs As Integer = 0) As BuildResult

            If String.IsNullOrWhiteSpace(target) Then
                Return InvalidResult(target, BuildTargetKind.Unknown, "构建目标路径不能为空")
            End If

            Select Case Path.GetExtension(target).ToLowerInvariant()
                Case ".vbproj"
                    Return BuildProject(target, options, workDir, timeoutMs)
                Case ".slnx"
                    Return BuildSolution(target, options, workDir, timeoutMs)
                Case Else
                    Return InvalidResult(target, BuildTargetKind.Unknown, $"不支持的构建目标类型: {Path.GetExtension(target)}")
            End Select
        End Function

        ''' <summary>
        ''' Build a single Visual Basic project file.
        ''' </summary>
        ''' <param name="projectPath">The ``.vbproj`` file path.</param>
        ''' <param name="options">Optional build arguments.</param>
        ''' <param name="workDir">Optional working directory.</param>
        ''' <param name="timeoutMs">Optional timeout in milliseconds.</param>
        ''' <returns>A structured <see cref="BuildResult"/> instance.</returns>
        Public Function BuildProject(projectPath As String,
                                     Optional options As DotNetBuildOptions = Nothing,
                                     Optional workDir As String = Nothing,
                                     Optional timeoutMs As Integer = 0) As BuildResult

            If String.IsNullOrWhiteSpace(projectPath) OrElse
               Not String.Equals(Path.GetExtension(projectPath), ".vbproj", StringComparison.OrdinalIgnoreCase) Then
                Return InvalidResult(projectPath, BuildTargetKind.VBProject, "目标文件必须是 .vbproj 项目文件")
            End If

            Return BuildTarget(projectPath, BuildTargetKind.VBProject, options, workDir, timeoutMs)
        End Function

        ''' <summary>
        ''' Build an XML solution file.
        ''' </summary>
        ''' <param name="solutionPath">The ``.slnx`` file path.</param>
        ''' <param name="options">Optional build arguments.</param>
        ''' <param name="workDir">Optional working directory.</param>
        ''' <param name="timeoutMs">Optional timeout in milliseconds.</param>
        ''' <returns>A structured <see cref="BuildResult"/> instance.</returns>
        Public Function BuildSolution(solutionPath As String,
                                      Optional options As DotNetBuildOptions = Nothing,
                                      Optional workDir As String = Nothing,
                                      Optional timeoutMs As Integer = 0) As BuildResult

            If String.IsNullOrWhiteSpace(solutionPath) OrElse
               Not String.Equals(Path.GetExtension(solutionPath), ".slnx", StringComparison.OrdinalIgnoreCase) Then
                Return InvalidResult(solutionPath, BuildTargetKind.Solution, "目标文件必须是 .slnx 解决方案文件")
            End If

            Return BuildTarget(solutionPath, BuildTargetKind.Solution, options, workDir, timeoutMs)
        End Function

        ''' <summary>
        ''' Check whether a dotnet executable is available and responds to ``--version``.
        ''' </summary>
        ''' <returns>True when the dotnet command can be started successfully.</returns>
        Public Function IsDotNetAvailable() As Boolean
            Try
                Dim psi As New ProcessStartInfo("dotnet", "--version") With {
                    .UseShellExecute = False,
                    .RedirectStandardOutput = True,
                    .RedirectStandardError = True,
                    .CreateNoWindow = True
                }

                Using process As Process = Process.Start(psi)
                    If process Is Nothing Then
                        Return False
                    End If

                    Dim stdoutTask As Task(Of String) = process.StandardOutput.ReadToEndAsync()
                    Dim stderrTask As Task(Of String) = process.StandardError.ReadToEndAsync()

                    process.WaitForExit()
                    Task.WaitAll(stdoutTask, stderrTask)

                    Return process.ExitCode = 0 AndAlso Not String.IsNullOrWhiteSpace(stdoutTask.Result)
                End Using
            Catch ex As Win32Exception
                Return False
            Catch ex As Exception
                Return False
            End Try
        End Function

        Private Function BuildTarget(target As String,
                                     kind As BuildTargetKind,
                                     options As DotNetBuildOptions,
                                     workDir As String,
                                     timeoutMs As Integer) As BuildResult

            Dim fullTarget As String

            Try
                fullTarget = Path.GetFullPath(target)
            Catch ex As Exception
                Return InvalidResult(target, kind, "无法解析构建目标路径: " & ex.Message)
            End Try

            If Not File.Exists(fullTarget) Then
                Return InvalidResult(fullTarget, kind, "构建目标文件不存在: " & fullTarget)
            End If

            Dim opts As DotNetBuildOptions = If(options, New DotNetBuildOptions())
            Dim targetDirectory As String = Path.GetDirectoryName(fullTarget)
            Dim actualWorkDir As String = If(String.IsNullOrWhiteSpace(workDir), targetDirectory, Path.GetFullPath(workDir))
            Dim args As New List(Of String) From {"build", fullTarget, "--nologo"}

            If Not String.IsNullOrWhiteSpace(opts.Configuration) Then
                Call args.Add("-c")
                Call args.Add(opts.Configuration)
            End If

            If Not String.IsNullOrWhiteSpace(opts.Platform) Then
                Call args.Add("--property:Platform=" & opts.Platform)
            End If

            If opts.NoRestore Then
                Call args.Add("--no-restore")
            End If

            If opts.Rebuild Then
                Call args.Add("-t:Rebuild")
            End If

            If String.IsNullOrWhiteSpace(opts.Verbosity) Then
                Call args.Add("-v:minimal")
            Else
                Call args.Add("-v:" & opts.Verbosity)
            End If

            If Not String.IsNullOrWhiteSpace(opts.AdditionalArguments) Then
                Call args.AddRange(TokenizeArguments(opts.AdditionalArguments))
            End If

            Dim commandLine As String = "dotnet " & String.Join(" ", args.Select(AddressOf QuoteArgument))
            Dim result As New BuildResult With {
                .Target = fullTarget,
                .TargetKind = kind,
                .CommandLine = commandLine,
                .Outcome = BuildOutcome.Failed,
                .ExitCode = -1,
                .Diagnostics = Array.Empty(Of BuildDiagnostic)()
            }

            Dim clock As Stopwatch = Stopwatch.StartNew()

            Try
                Dim psi As New ProcessStartInfo("dotnet") With {
                    .UseShellExecute = False,
                    .RedirectStandardOutput = True,
                    .RedirectStandardError = True,
                    .CreateNoWindow = True,
                    .WorkingDirectory = actualWorkDir
                }

                For Each arg As String In args
                    Call psi.ArgumentList.Add(arg)
                Next

                Using process As New Process
                    process.StartInfo = psi

                    If Not process.Start() Then
                        result.Outcome = BuildOutcome.FailedToStart
                        result.ErrorMessage = "无法启动 dotnet 进程"
                        result.Diagnostics = New BuildDiagnostic() {
                            New BuildDiagnostic(BuildDiagnosticSeverity.Error, "DOTNET002", result.ErrorMessage, stream:="stderr")
                        }
                        Return result
                    End If

                    Dim stdoutTask As Task(Of String) = process.StandardOutput.ReadToEndAsync()
                    Dim stderrTask As Task(Of String) = process.StandardError.ReadToEndAsync()
                    Dim timedOut As Boolean = False

                    If timeoutMs > 0 Then
                        If Not process.WaitForExit(timeoutMs) Then
                            timedOut = True

                            Try
                                Call process.Kill(entireProcessTree:=True)
                            Catch ex As Exception
                                ' The process may have exited between the timeout and Kill.
                            End Try

                            Call process.WaitForExit()
                        End If
                    Else
                        Call process.WaitForExit()
                    End If

                    Call Task.WaitAll(stdoutTask, stderrTask)

                    result.StandardOutput = If(stdoutTask.Result, "")
                    result.StandardError = If(stderrTask.Result, "")
                    result.ExitCode = process.ExitCode

                    Dim parsed As ParsedBuildOutput = BuildOutputParser.Parse(result.StandardOutput, result.StandardError)
                    Dim diagnostics As List(Of BuildDiagnostic) = parsed.Diagnostics
                    result.ErrorCount = parsed.ErrorCount
                    result.WarningCount = parsed.WarningCount

                    If timedOut Then
                        Call diagnostics.Add(New BuildDiagnostic(
                            BuildDiagnosticSeverity.Error,
                            "DOTNET101",
                            $"dotnet build 超时 ({timeoutMs} ms)",
                            stream:="stderr"))
                    End If

                    result.Diagnostics = diagnostics.ToArray()
                    result.ErrorCount = System.Math.Max(result.ErrorCount, result.Errors.Length)
                    result.WarningCount = System.Math.Max(result.WarningCount, result.Warnings.Length)

                    Dim firstError As BuildDiagnostic = result.Errors.FirstOrDefault()

                    If firstError IsNot Nothing Then
                        result.ErrorMessage = firstError.ToString()
                    End If

                    If result.ExitCode = 0 AndAlso Not timedOut AndAlso result.ErrorCount = 0 Then
                        result.Outcome = BuildOutcome.Succeeded
                        result.Succeeded = True
                    Else
                        result.Outcome = BuildOutcome.Failed
                        result.Succeeded = False

                        If String.IsNullOrEmpty(result.ErrorMessage) Then
                            result.ErrorMessage = $"dotnet build 退出码 {result.ExitCode}"
                        End If
                    End If
                End Using
            Catch ex As Win32Exception
                result.Outcome = BuildOutcome.ToolNotFound
                result.Succeeded = False
                result.ErrorMessage = "未找到 dotnet CLI: " & ex.Message
                result.Diagnostics = New BuildDiagnostic() {
                    New BuildDiagnostic(BuildDiagnosticSeverity.Error, "DOTNET001", result.ErrorMessage, stream:="stderr")
                }
                result.ErrorCount = 1
            Catch ex As Exception
                result.Outcome = BuildOutcome.FailedToStart
                result.Succeeded = False
                result.ErrorMessage = "执行 dotnet build 失败: " & ex.Message
                result.Diagnostics = New BuildDiagnostic() {
                    New BuildDiagnostic(BuildDiagnosticSeverity.Error, "DOTNET003", result.ErrorMessage, stream:="stderr")
                }
                result.ErrorCount = 1
            Finally
                clock.Stop()
                result.Elapsed = clock.Elapsed
            End Try

            Return result
        End Function

        Private Function InvalidResult(target As String, kind As BuildTargetKind, message As String) As BuildResult
            Return New BuildResult With {
                .Target = target,
                .TargetKind = kind,
                .Outcome = BuildOutcome.InvalidTarget,
                .Succeeded = False,
                .ExitCode = -1,
                .ErrorMessage = message,
                .ErrorCount = 1,
                .Diagnostics = New BuildDiagnostic() {
                    New BuildDiagnostic(BuildDiagnosticSeverity.Error, "DOTNET100", message, stream:="stderr")
                }
            }
        End Function

        Private Iterator Function TokenizeArguments(text As String) As IEnumerable(Of String)
            Dim current As New StringBuilder()
            Dim quoted As Boolean = False

            For Each ch As Char In text
                If ch = """"c Then
                    quoted = Not quoted
                ElseIf Char.IsWhiteSpace(ch) AndAlso Not quoted Then
                    If current.Length > 0 Then
                        Yield current.ToString()
                        Call current.Clear()
                    End If
                Else
                    Call current.Append(ch)
                End If
            Next

            If current.Length > 0 Then
                Yield current.ToString()
            End If
        End Function

        Private Function QuoteArgument(arg As String) As String
            If String.IsNullOrEmpty(arg) Then
                Return """"""
            End If

            If arg.IndexOfAny(New Char() {" "c, ControlChars.Tab, """"c}) < 0 Then
                Return arg
            End If

            Return $"""{arg.Replace("""", "'")}"""
        End Function
    End Module
End Namespace
