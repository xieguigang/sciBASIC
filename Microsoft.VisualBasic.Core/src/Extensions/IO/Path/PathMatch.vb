#Region "Microsoft.VisualBasic::1ad8856bc13d9416a11b1cff374451c4, Microsoft.VisualBasic.Core\src\Extensions\IO\Path\PathMatch.vb"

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

'   Total Lines: 57
'    Code Lines: 41 (71.93%)
' Comment Lines: 6 (10.53%)
'    - Xml Docs: 100.00%
' 
'   Blank Lines: 10 (17.54%)
'     File Size: 2.12 KB


'     Structure PathMatch
' 
'         Function: __pairs, Pairs, ToString
' 
' 
' /********************************************************************************/

#End Region

Imports Microsoft.VisualBasic.Linq
Imports Microsoft.VisualBasic.Serialization.JSON

Namespace FileIO.Path

    ''' <summary>
    ''' Match the files inside two path collection by file basename
    ''' </summary>
    Public Class PathMatch

        Public Property path1 As String
        Public Property path2 As String

        Public Overrides Function ToString() As String
            Return {path1, path2}.GetJson
        End Function

        Public Shared Iterator Function Pairs(paths1 As IEnumerable(Of String), paths2 As IEnumerable(Of String), Optional process As Func(Of String, String) = Nothing) As IEnumerable(Of PathMatch)
            Dim strip As Func(Of String, String) = If(process Is Nothing, New Func(Of String, String)(Function(a) a), process)
            Dim index1 As Dictionary(Of String, String) = paths1.GroupBy(Function(p) strip(p.BaseName)).ToDictionary(Function(a) a.Key, Function(a) a.First)
            Dim index2 As Dictionary(Of String, String) = paths2.GroupBy(Function(p) strip(p.BaseName)).ToDictionary(Function(a) a.Key, Function(a) a.First)

            For Each name As String In index1.Keys.JoinIterates(index2.Keys).Distinct
                If index1.ContainsKey(name) AndAlso index2.ContainsKey(name) Then
                    Yield New PathMatch With {
                        .path1 = index1(name),
                        .path2 = index2(name)
                    }
                End If
            Next
        End Function
    End Class
End Namespace
