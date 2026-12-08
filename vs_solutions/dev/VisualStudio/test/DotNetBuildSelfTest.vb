#Region "Microsoft.VisualBasic::f26add54aa5ae880b8bad21fa8b10f41, vs_solutions\dev\VisualStudio\test\DotNetBuildSelfTest.vb"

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

    '   Total Lines: 210
    '    Code Lines: 170 (80.95%)
    ' Comment Lines: 20 (9.52%)
    '    - Xml Docs: 80.00%
    ' 
    '   Blank Lines: 20 (9.52%)
    '     File Size: 9.10 KB


    '     Module DotNetBuildSelfTest
    ' 
    '         Function: Run
    '                   TestBuildErrorSlnx, TestBuildGoodProject, TestBuildGoodSlnx, TestBuildInvalidProject
    '                   TestBuildInvalidTarget, TestBuildSyntaxError, TestBuildTypeError, TestOutputParser
    ' 
    ' /********************************************************************************/

#End Region

Imports System
Imports System.IO
Imports System.Linq
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.ApplicationServices.Development.VisualStudio.Build

Module DotNetBuildSelfTest

    Private ReadOnly Property FixtureRoot As String
        Get
            Return Path.Combine(AppContext.BaseDirectory, "fixtures", "DotNetBuild")
        End Get
    End Property

    Public Function Run() As Integer
        ' Keep child MSBuild temp files inside the writable test output directory.
        Call Environment.SetEnvironmentVariable("TMP", AppContext.BaseDirectory)
        Call Environment.SetEnvironmentVariable("TEMP", AppContext.BaseDirectory)
        Call Environment.SetEnvironmentVariable("TMPDIR", AppContext.BaseDirectory)

        Call DebugAudit.Reset()
        DebugAudit.MaxEvents = 4096
        DebugAudit.ThrowOnFailure = False
        Call DebugAudit.Mark("dotnet-build-selftest", FixtureRoot)

        Call RunCase("output-parser", Sub() TestOutputParser())
        Call RunCase("build-good-vbproj", Sub() TestBuildGoodProject())
        Call RunCase("build-syntax-error", Sub() TestBuildSyntaxError())
        Call RunCase("build-type-error", Sub() TestBuildTypeError())
        Call RunCase("build-invalid-project", Sub() TestBuildInvalidProject())
        Call RunCase("build-good-slnx", Sub() TestBuildGoodSlnx())
        Call RunCase("build-error-slnx", Sub() TestBuildErrorSlnx())
        Call RunCase("build-invalid-target", Sub() TestBuildInvalidTarget())

        Dim report As String = Path.Combine(AppContext.BaseDirectory, "dotnet-build-test-report.json")

        Call DebugAudit.SaveReport(report)
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine("report: " & report)

        Return DebugAudit.FailureCount
    End Function

    Private Sub RunCase(name As String, code As Action)
        Call DebugAudit.Mark(name, "start")

        Try
            Call code()
        Catch ex As Exception
            Call DebugAudit.Test(False, $"{name} failed with exception: {ex.Message}")
        End Try
    End Sub

    Private Sub TestOutputParser()
        Dim stdout As String = String.Join(vbLf,
            "Foo.vb(3,9): error BC30002: Type 'MissingType' is not defined. [Foo.vbproj]",
            "Foo.vb(8): warning BC42024: Unused local variable: 'x'.",
            "    continuation detail",
            "error NU1101: Unable to find package MissingPackage.",
            "Build FAILED.",
            "1 Warning(s)",
            "2 Error(s)")
        Dim stderr As String = "error MSB4025: The project file could not be loaded."
        Dim parsed As ParsedBuildOutput = BuildOutputParser.Parse(stdout, stderr)

        Call DebugAudit.AreEqual(4, parsed.Diagnostics.Count)
        Call DebugAudit.AreEqual(3, parsed.ErrorCount)
        Call DebugAudit.AreEqual(1, parsed.WarningCount)
        Call DebugAudit.AreEqual(False, parsed.BuildSucceeded.Value)

        Dim bcError As BuildDiagnostic = parsed.Diagnostics.FirstOrDefault(Function(d) d.Code = "BC30002")

        Call DebugAudit.Test(bcError IsNot Nothing, "BC30002 diagnostic was not parsed")
        If bcError IsNot Nothing Then
            Call DebugAudit.AreEqual("Foo.vb", bcError.File)
            Call DebugAudit.AreEqual(3, bcError.Line)
            Call DebugAudit.AreEqual(9, bcError.Column)
            Call DebugAudit.AreEqual("stdout", bcError.Stream)
            Call DebugAudit.AreEqual(BuildDiagnosticSeverity.Error, bcError.Severity)
        End If

        Dim bcWarning As BuildDiagnostic = parsed.Diagnostics.FirstOrDefault(Function(d) d.Code = "BC42024")

        Call DebugAudit.Test(bcWarning IsNot Nothing, "BC42024 diagnostic was not parsed")
        If bcWarning IsNot Nothing Then
            Call DebugAudit.Test(bcWarning.Message.Contains("continuation detail"), "continuation line was not appended")
            Call DebugAudit.AreEqual(BuildDiagnosticSeverity.Warning, bcWarning.Severity)
        End If

        Dim nuError As BuildDiagnostic = parsed.Diagnostics.FirstOrDefault(Function(d) d.Code = "NU1101")

        Call DebugAudit.Test(nuError IsNot Nothing, "NU1101 diagnostic was not parsed")

        Dim msbError As BuildDiagnostic = parsed.Diagnostics.FirstOrDefault(Function(d) d.Code = "MSB4025")

        Call DebugAudit.Test(msbError IsNot Nothing, "MSB4025 diagnostic was not parsed")
        If msbError IsNot Nothing Then
            Call DebugAudit.AreEqual("stderr", msbError.Stream)
        End If
    End Sub

    Private Sub TestBuildGoodProject()
        Dim result As BuildResult = DotNetCLI.BuildProject(Path.Combine(FixtureRoot, "Good", "Good.vbproj"))

        Call DebugAudit.Mark("good-vbproj", result.ToString())
        Call DebugAudit.AreEqual(BuildOutcome.Succeeded, result.Outcome)
        Call DebugAudit.Test(result.Succeeded, result.ErrorMessage)
        Call DebugAudit.AreEqual(0, result.ExitCode)
        Call DebugAudit.AreEqual(0, result.Errors.Length)
    End Sub

    Private Sub TestBuildSyntaxError()
        Dim result As BuildResult = DotNetCLI.BuildProject(Path.Combine(FixtureRoot, "SyntaxError", "SyntaxError.vbproj"))
        Dim bcError As BuildDiagnostic = result.Errors.FirstOrDefault(Function(d) d.Code.StartsWith("BC"))

        Call DebugAudit.Mark("syntax-error", result.ToString())
        Call DebugAudit.Test(result.ExitCode <> 0, "syntax error fixture should fail")
        Call DebugAudit.Test(bcError IsNot Nothing, "syntax error fixture produced no BC diagnostic")
        If bcError IsNot Nothing Then
            Call DebugAudit.Test(bcError.File.EndsWith("Program.vb", StringComparison.OrdinalIgnoreCase), bcError.File)
            Call DebugAudit.Test(bcError.Line > 0, "syntax diagnostic has no source line")
        End If
    End Sub

    Private Sub TestBuildTypeError()
        Dim result As BuildResult = DotNetCLI.BuildProject(Path.Combine(FixtureRoot, "TypeError", "TypeError.vbproj"))
        Dim bcError As BuildDiagnostic = result.Errors.FirstOrDefault(Function(d) d.Code.StartsWith("BC"))

        Call DebugAudit.Mark("type-error", result.ToString())
        Call DebugAudit.Test(result.ExitCode <> 0, "type error fixture should fail")
        Call DebugAudit.Test(bcError IsNot Nothing, "type error fixture produced no BC diagnostic")
        If bcError IsNot Nothing Then
            Call DebugAudit.Test(bcError.Message.Contains("MissingType"), bcError.Message)
        End If
    End Sub

    Private Sub TestBuildInvalidProject()
        Dim result As BuildResult = DotNetCLI.BuildProject(Path.Combine(FixtureRoot, "InvalidProject", "InvalidProject.vbproj"))
        Dim msbError As BuildDiagnostic = result.Errors.FirstOrDefault(Function(d) d.Code.StartsWith("MSB"))

        Call DebugAudit.Mark("invalid-project", result.ToString())
        Call DebugAudit.Test(result.ExitCode <> 0, "invalid project fixture should fail")
        Call DebugAudit.Test(msbError IsNot Nothing, "invalid project fixture produced no MSB diagnostic")
    End Sub

    Private Sub TestBuildGoodSlnx()
        Dim result As BuildResult = DotNetCLI.BuildSolution(Path.Combine(FixtureRoot, "GoodSolution.slnx"))

        Call DebugAudit.Mark("good-slnx", result.ToString())
        Call DebugAudit.AreEqual(BuildOutcome.Succeeded, result.Outcome)
        Call DebugAudit.Test(result.Succeeded, result.ErrorMessage)
        Call DebugAudit.AreEqual(0, result.Errors.Length)
    End Sub

    Private Sub TestBuildErrorSlnx()
        Dim result As BuildResult = DotNetCLI.BuildSolution(Path.Combine(FixtureRoot, "ErrorSolution.slnx"))
        Dim bcError As BuildDiagnostic = result.Errors.FirstOrDefault(Function(d) d.Code.StartsWith("BC"))

        Call DebugAudit.Mark("error-slnx", result.ToString())
        Call DebugAudit.Test(result.ExitCode <> 0, "error slnx fixture should fail")
        Call DebugAudit.Test(bcError IsNot Nothing, "error slnx fixture produced no BC diagnostic")
    End Sub

    Private Sub TestBuildInvalidTarget()
        Dim result As BuildResult = DotNetCLI.BuildProject(Path.Combine(FixtureRoot, "DoesNotExist.vbproj"))

        Call DebugAudit.Mark("invalid-target", result.ToString())
        Call DebugAudit.AreEqual(BuildOutcome.InvalidTarget, result.Outcome)
        Call DebugAudit.AreEqual(1, result.Errors.Length)
        Call DebugAudit.Test(result.ErrorMessage.Contains("不存在"), result.ErrorMessage)
    End Sub
End Module
