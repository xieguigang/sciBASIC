#Region "Microsoft.VisualBasic::775b7567f78a8132b87d9c35ba1b6cad, vs_solutions\dev\VisualStudio\Build\BuildOutputParser.vb"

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
    '    Code Lines: 155 (73.81%)
    ' Comment Lines: 38 (18.10%)
    '    - Xml Docs: 96.00%
    ' 
    '   Blank Lines: 17 (8.10%)
    '     File Size: 8.10 KB


    '     Class ParsedBuildOutput
    '     Module BuildOutputParser
    ' 
    ' /********************************************************************************/

#End Region

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.RegularExpressions

Namespace Build

    ''' <summary>
    ''' Internal carrier for diagnostics and summary counters extracted from build output.
    ''' </summary>
    Public Class ParsedBuildOutput
        Public Property Diagnostics As List(Of BuildDiagnostic) = New List(Of BuildDiagnostic)()
        Public Property ErrorCount As Integer
        Public Property WarningCount As Integer
        Public Property BuildSucceeded As Boolean? = Nothing
    End Class

    ''' <summary>
    ''' Parses the textual output of <c>dotnet build</c> into structured diagnostics.
    ''' </summary>
    Public Module BuildOutputParser

        Private Const StdOut As String = "stdout"
        Private Const StdErr As String = "stderr"

        Private ReadOnly LocatedPattern As New Regex(
            "^(?<file>.+?)\((?<line>\d+)(?:,(?<col>\d+))?\):\s*(?<severity>error|warning)\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<message>.*?)(?:\s+\[(?<project>[^\]]+)\])?$",
            RegexOptions.Compiled Or RegexOptions.IgnoreCase)

        Private ReadOnly CodedPattern As New Regex(
            "^(?<severity>error|warning)\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<message>.*?)(?:\s+\[(?<project>[^\]]+)\])?$",
            RegexOptions.Compiled Or RegexOptions.IgnoreCase)

        Private ReadOnly PlainPattern As New Regex(
            "^(?<severity>error|warning)\s*:\s*(?<message>.*)$",
            RegexOptions.Compiled Or RegexOptions.IgnoreCase)

        Private ReadOnly SummaryPattern As New Regex(
            "^\s*(?<count>\d+)\s+(?<kind>Warning|Error)\(s\)\s*$",
            RegexOptions.Compiled Or RegexOptions.IgnoreCase)

        Private ReadOnly SucceededPattern As New Regex(
            "^\s*Build succeeded\.",
            RegexOptions.Compiled Or RegexOptions.IgnoreCase)

        Private ReadOnly FailedPattern As New Regex(
            "^\s*Build FAILED\.",
            RegexOptions.Compiled Or RegexOptions.IgnoreCase)

        ''' <summary>
        ''' Parse both output streams into diagnostics and summary counters.
        ''' </summary>
        ''' <param name="standardOutput">The captured standard output text.</param>
        ''' <param name="standardError">The captured standard error text.</param>
        ''' <returns>A <see cref="ParsedBuildOutput"/> instance.</returns>
        Public Function Parse(standardOutput As String, standardError As String) As ParsedBuildOutput
            Dim parsed As New ParsedBuildOutput()

            Call AppendStream(SplitLines(standardOutput), StdOut, parsed)
            Call AppendStream(SplitLines(standardError), StdErr, parsed)

            Return parsed
        End Function

        Private Sub AppendStream(lines As IEnumerable(Of String), stream As String, parsed As ParsedBuildOutput)
            Dim part As New ParsedBuildOutput()

            Call ParseLines(lines, stream, part)

            part.ErrorCount = System.Math.Max(part.ErrorCount, part.Diagnostics.Where(Function(d) d.Severity = BuildDiagnosticSeverity.Error).Count())
            part.WarningCount = System.Math.Max(part.WarningCount, part.Diagnostics.Where(Function(d) d.Severity = BuildDiagnosticSeverity.Warning).Count())

            Call parsed.Diagnostics.AddRange(part.Diagnostics)
            parsed.ErrorCount += part.ErrorCount
            parsed.WarningCount += part.WarningCount

            If part.BuildSucceeded.HasValue Then
                parsed.BuildSucceeded = part.BuildSucceeded
            End If
        End Sub

        Private Function SplitLines(text As String) As IEnumerable(Of String)
            If String.IsNullOrEmpty(text) Then
                Return Array.Empty(Of String)()
            End If

            Return text.Split(New String() {vbCrLf, vbCr, vbLf}, StringSplitOptions.None)
        End Function

        Private Sub ParseLines(lines As IEnumerable(Of String), stream As String, parsed As ParsedBuildOutput)
            Dim last As BuildDiagnostic = Nothing

            For Each rawLine As String In lines
                If rawLine Is Nothing Then
                    Continue For
                End If

                Dim text As String = rawLine.Trim()

                If text.Length = 0 Then
                    last = Nothing
                    Continue For
                End If

                Dim summary As Match = SummaryPattern.Match(text)

                If summary.Success Then
                    Dim count As Integer
                    If Integer.TryParse(summary.Groups("count").Value, count) Then
                        If String.Equals(summary.Groups("kind").Value, "Warning", StringComparison.OrdinalIgnoreCase) Then
                            parsed.WarningCount = System.Math.Max(parsed.WarningCount, count)
                        Else
                            parsed.ErrorCount = System.Math.Max(parsed.ErrorCount, count)
                        End If
                    End If

                    last = Nothing
                    Continue For
                End If

                If SucceededPattern.IsMatch(text) Then
                    parsed.BuildSucceeded = True
                    last = Nothing
                    Continue For
                End If

                If FailedPattern.IsMatch(text) Then
                    parsed.BuildSucceeded = False
                    last = Nothing
                    Continue For
                End If

                Dim diagnostic As BuildDiagnostic = TryParseDiagnostic(text, stream, rawLine)

                If diagnostic IsNot Nothing Then
                    parsed.Diagnostics.Add(diagnostic)
                    last = diagnostic
                    Continue For
                End If

                Dim indented As Boolean = rawLine.StartsWith(" "c) OrElse rawLine.StartsWith(ControlChars.Tab)

                If last IsNot Nothing AndAlso indented Then
                    last.Message = If(String.IsNullOrEmpty(last.Message), text, last.Message & " " & text)
                    last.RawLine &= vbCrLf & rawLine
                End If
            Next
        End Sub

        Private Function TryParseDiagnostic(text As String, stream As String, rawLine As String) As BuildDiagnostic
            Dim located As Match = LocatedPattern.Match(text)

            If located.Success Then
                Return New BuildDiagnostic(
                    ParseSeverity(located.Groups("severity").Value),
                    located.Groups("code").Value,
                    located.Groups("message").Value.Trim(),
                    located.Groups("file").Value,
                    ParseInteger(located.Groups("line").Value),
                    ParseInteger(located.Groups("col").Value),
                    located.Groups("project").Value,
                    rawLine,
                    stream)
            End If

            Dim coded As Match = CodedPattern.Match(text)

            If coded.Success Then
                Return New BuildDiagnostic(
                    ParseSeverity(coded.Groups("severity").Value),
                    coded.Groups("code").Value,
                    coded.Groups("message").Value.Trim(),
                    Nothing,
                    0,
                    0,
                    coded.Groups("project").Value,
                    rawLine,
                    stream)
            End If

            Dim plain As Match = PlainPattern.Match(text)

            If plain.Success Then
                Return New BuildDiagnostic(
                    ParseSeverity(plain.Groups("severity").Value),
                    "",
                    plain.Groups("message").Value.Trim(),
                    Nothing,
                    0,
                    0,
                    Nothing,
                    rawLine,
                    stream)
            End If

            Return Nothing
        End Function

        Private Function ParseSeverity(text As String) As BuildDiagnosticSeverity
            If String.Equals(text, "error", StringComparison.OrdinalIgnoreCase) Then
                Return BuildDiagnosticSeverity.Error
            ElseIf String.Equals(text, "warning", StringComparison.OrdinalIgnoreCase) Then
                Return BuildDiagnosticSeverity.Warning
            Else
                Return BuildDiagnosticSeverity.Unknown
            End If
        End Function

        Private Function ParseInteger(text As String) As Integer
            Dim value As Integer

            If Integer.TryParse(text, value) Then
                Return value
            Else
                Return 0
            End If
        End Function
    End Module
End Namespace
