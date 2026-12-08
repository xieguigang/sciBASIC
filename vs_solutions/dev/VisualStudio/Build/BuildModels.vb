#Region "Microsoft.VisualBasic::b7938fd45e06b380d4956325bb1a3347, vs_solutions\dev\VisualStudio\Build\BuildModels.vb"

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

    '   Total Lines: 190
    '    Code Lines: 130 (68.42%)
    ' Comment Lines: 44 (23.16%)
    '    - Xml Docs: 100.00%
    ' 
    '   Blank Lines: 16 (8.42%)
    '     File Size: 6.60 KB


    '     Enum BuildOutcome
    '     Enum BuildDiagnosticSeverity
    '     Enum BuildTargetKind
    '     Class BuildDiagnostic
    '     Class BuildResult
    '     Class DotNetBuildOptions
    ' 
    ' /********************************************************************************/

#End Region

Imports System
Imports System.Linq

Namespace Build

    ''' <summary>
    ''' The high level outcome of a dotnet build invocation.
    ''' </summary>
    Public Enum BuildOutcome
        ''' <summary>The target was built successfully.</summary>
        Succeeded
        ''' <summary>The dotnet process completed but reported a build failure.</summary>
        Failed
        ''' <summary>The dotnet executable was not found on the current machine.</summary>
        ToolNotFound
        ''' <summary>The dotnet process could not be started.</summary>
        FailedToStart
        ''' <summary>The target path or target type was invalid.</summary>
        InvalidTarget
    End Enum

    ''' <summary>
    ''' The severity of a parsed build diagnostic.
    ''' </summary>
    Public Enum BuildDiagnosticSeverity
        ''' <summary>The severity could not be determined.</summary>
        Unknown
        ''' <summary>An informational message.</summary>
        Info
        ''' <summary>A compiler or MSBuild warning.</summary>
        Warning
        ''' <summary>A compiler or MSBuild error.</summary>
        [Error]
    End Enum

    ''' <summary>
    ''' The kind of build target passed to the dotnet command line.
    ''' </summary>
    Public Enum BuildTargetKind
        ''' <summary>A Visual Basic project file (``.vbproj``).</summary>
        VBProject
        ''' <summary>An XML solution file (``.slnx``).</summary>
        Solution
        ''' <summary>An unrecognised target type.</summary>
        Unknown
    End Enum

    ''' <summary>
    ''' A structured diagnostic parsed from the standard output or standard error
    ''' of a <c>dotnet build</c> invocation.
    ''' </summary>
    Public Class BuildDiagnostic

        ''' <summary>The severity of this diagnostic.</summary>
        Public Property Severity As BuildDiagnosticSeverity = BuildDiagnosticSeverity.Unknown

        ''' <summary>
        ''' The diagnostic code, for example ``BC30002``, ``MSB4025`` or ``NU1101``.
        ''' Empty when the raw line did not carry a recognised code.
        ''' </summary>
        Public Property Code As String

        ''' <summary>The source file that caused the diagnostic, when available.</summary>
        Public Property File As String

        ''' <summary>The one based source line, or zero when unavailable.</summary>
        Public Property Line As Integer

        ''' <summary>The one based source column, or zero when unavailable.</summary>
        Public Property Column As Integer

        ''' <summary>The human readable diagnostic message.</summary>
        Public Property Message As String

        ''' <summary>The project file that emitted the diagnostic, when available.</summary>
        Public Property Project As String

        ''' <summary>The original output line before parsing.</summary>
        Public Property RawLine As String

        ''' <summary>The output stream that produced this diagnostic: ``stdout`` or ``stderr``.</summary>
        Public Property Stream As String

        Public Sub New()
        End Sub

        ''' <summary>Create a new structured build diagnostic.</summary>
        ''' <param name="severity">The diagnostic severity.</param>
        ''' <param name="code">The diagnostic code.</param>
        ''' <param name="message">The diagnostic message.</param>
        ''' <param name="file">The optional source file path.</param>
        ''' <param name="line">The optional source line number.</param>
        ''' <param name="column">The optional source column number.</param>
        ''' <param name="project">The optional project file path.</param>
        ''' <param name="rawLine">The original output line.</param>
        ''' <param name="stream">The originating output stream.</param>
        Public Sub New(severity As BuildDiagnosticSeverity,
                       code As String,
                       message As String,
                       Optional file As String = Nothing,
                       Optional line As Integer = 0,
                       Optional column As Integer = 0,
                       Optional project As String = Nothing,
                       Optional rawLine As String = Nothing,
                       Optional stream As String = "stdout")

            Me.Severity = severity
            Me.Code = code
            Me.Message = message
            Me.File = file
            Me.Line = line
            Me.Column = column
            Me.Project = project
            Me.RawLine = rawLine
            Me.Stream = stream
        End Sub

        Public Overrides Function ToString() As String
            Dim location As String = Code

            If Not String.IsNullOrEmpty(File) Then
                If Line > 0 AndAlso Column > 0 Then
                    location = $"{File}({Line},{Column}): {Code}"
                ElseIf Line > 0 Then
                    location = $"{File}({Line}): {Code}"
                Else
                    location = $"{File}: {Code}"
                End If
            End If

            If String.IsNullOrEmpty(location) Then
                location = Severity.ToString()
            End If

            Return $"{location}: {Message}"
        End Function
    End Class

    ''' <summary>
    ''' The complete result of a dotnet build invocation, including raw streams,
    ''' parsed diagnostics and process metadata.
    ''' </summary>
    Public Class BuildResult

        ''' <summary>The absolute path of the build target.</summary>
        Public Property Target As String

        ''' <summary>The detected target type.</summary>
        Public Property TargetKind As BuildTargetKind = BuildTargetKind.Unknown

        ''' <summary>A display friendly representation of the dotnet command line.</summary>
        Public Property CommandLine As String

        ''' <summary>The high level build outcome.</summary>
        Public Property Outcome As BuildOutcome = BuildOutcome.FailedToStart

        ''' <summary>True when the build completed successfully.</summary>
        Public Property Succeeded As Boolean

        ''' <summary>The operating system process exit code.</summary>
        Public Property ExitCode As Integer = -1

        ''' <summary>The complete standard output text.</summary>
        Public Property StandardOutput As String = ""

        ''' <summary>The complete standard error text.</summary>
        Public Property StandardError As String = ""

        ''' <summary>All structured diagnostics parsed from both output streams.</summary>
        Public Property Diagnostics As BuildDiagnostic() = Array.Empty(Of BuildDiagnostic)()

        ''' <summary>The number of errors reported by the build summary or diagnostics.</summary>
        Public Property ErrorCount As Integer

        ''' <summary>The number of warnings reported by the build summary or diagnostics.</summary>
        Public Property WarningCount As Integer

        ''' <summary>The wall clock duration of the dotnet process.</summary>
        Public Property Elapsed As TimeSpan

        ''' <summary>A short summary of the first error, when one is available.</summary>
        Public Property ErrorMessage As String

        ''' <summary>Only the error severity diagnostics.</summary>
        Public ReadOnly Property Errors As BuildDiagnostic()
            Get
                Return Diagnostics.Where(Function(d) d.Severity = BuildDiagnosticSeverity.Error).ToArray()
            End Get
        End Property

        ''' <summary>Only the warning severity diagnostics.</summary>
        Public ReadOnly Property Warnings As BuildDiagnostic()
            Get
                Return Diagnostics.Where(Function(d) d.Severity = BuildDiagnosticSeverity.Warning).ToArray()
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return $"{Target} [{TargetKind}] -> {Outcome}, errors={ErrorCount}, warnings={WarningCount}, exit={ExitCode}"
        End Function
    End Class

    ''' <summary>
    ''' Optional arguments that control how a dotnet build is executed.
    ''' </summary>
    Public Class DotNetBuildOptions

        ''' <summary>The MSBuild configuration name. Defaults to ``Debug``.</summary>
        Public Property Configuration As String = "Debug"

        ''' <summary>The optional MSBuild platform name, for example ``x64``.</summary>
        Public Property Platform As String

        ''' <summary>Append ``--no-restore`` when True.</summary>
        Public Property NoRestore As Boolean

        ''' <summary>Append ``-t:Rebuild`` when True.</summary>
        Public Property Rebuild As Boolean

        ''' <summary>The dotnet verbosity level. Defaults to ``minimal``.</summary>
        Public Property Verbosity As String = "minimal"

        ''' <summary>Additional raw dotnet build arguments.</summary>
        Public Property AdditionalArguments As String

        Public Overrides Function ToString() As String
            Dim platformName As String = Me.Platform
            If String.IsNullOrEmpty(platformName) Then
                platformName = "AnyCPU"
            End If

            Return $"{Configuration}|{platformName}"
        End Function
    End Class
End Namespace
