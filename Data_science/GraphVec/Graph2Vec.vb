#Region "Microsoft.VisualBasic::b6a2718d16fab8fbe6f6e2befd110a38, Data_science\MachineLearning\Bootstrapping\Graph2Vec.vb"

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

    '   Total Lines: 65
    '    Code Lines: 52 (80.00%)
    ' Comment Lines: 0 (0.00%)
    '    - Xml Docs: 0.00%
    ' 
    '   Blank Lines: 13 (20.00%)
    '     File Size: 2.40 KB


    ' Class Graph2Vec
    ' 
    '     Constructor: (+1 Overloads) Sub New
    '     Function: GraphVector, Setup
    ' 
    ' /********************************************************************************/

#End Region

Imports Microsoft.VisualBasic.ComponentModel.DataSourceModel
Imports Microsoft.VisualBasic.Data.GraphTheory
Imports Microsoft.VisualBasic.Data.GraphTheory.SequenceGraphTransform
Imports Microsoft.VisualBasic.Data.NLP.Word2Vec
Imports Microsoft.VisualBasic.Linq
Imports Microsoft.VisualBasic.Math.LinearAlgebra
Imports Microsoft.VisualBasic.Math.SIMD

Public Class Graph2Vec

    ReadOnly vocabulary As New Dictionary(Of String, Char)
    ReadOnly getVocabulary As Func(Of Vertex, String)
    ReadOnly other As String

    Const offset As Integer = 33

    Dim sgt As SequenceGraphTransform

    Sub New(getVocabulary As Func(Of Vertex, String), Optional other As String = "*")
        Me.other = other
        Me.getVocabulary = getVocabulary
    End Sub

    Public Function Setup(terms As IEnumerable(Of String)) As Graph2Vec
        For Each term As String In terms.JoinIterates({other})
            If Not vocabulary.ContainsKey(term) Then
                ' 20261231 use the ChrW instead of the Chr:
                ' the Chr function depends on the current ANSI codepage of the
                ' system locale, and will throw a NotSupportedException like
                ' "No data is available for encoding 936" on the server system
                ' that no such codepage data installed for the dotnet runtime
                Call vocabulary.Add(term, ChrW(offset + vocabulary.Count))
            End If
        Next

        If vocabulary.Count >= (127 - offset) Then
            Call VBDebugger.EchoLine("alphabet set too much chars, the embedding vector will be very very long!")
        End If

        Dim char_corpus As String() = vocabulary.Values _
            .Select(Function(c) c.ToString) _
            .ToArray

        sgt = New SequenceGraphTransform(mode:=Modes.Fast)
        sgt.set_alphabets(char_corpus)

        Return Me
    End Function

    ''' <summary>
    ''' embed the graph object as a vector:
    ''' 
    ''' 1. random walk on the graph for generate the node chain sequences
    ''' 2. mapping the node chain to a alphabet chars sequence via the vocabulary
    ''' 3. fit SGT embedding vector for each of the walk chars sequence
    ''' 4. takes the mean vector of all of the walks as the graph embedding vector
    ''' </summary>
    ''' <param name="g"></param>
    ''' <param name="numWalks"></param>
    ''' <param name="walkLength"></param>
    ''' <returns></returns>
    ''' <remarks>
    ''' the previous version of this function was embedding the graph node labels
    ''' as a chars sequence that sorted by the norm of the node2vec embedding vectors.
    ''' such chars sequence will produces the SGT features between node pairs that
    ''' never linked by an edge in the graph, and hence makes the graph embedding
    ''' vector contains no topology information of the graph object.
    ''' </remarks>
    Public Function GraphVector(g As Graph,
                                Optional numWalks As Integer = 10,
                                Optional walkLength As Integer = 20) As Double()
        Dim graph As New node2vec.Graph(g)
        Dim vertexSet = g.vertex.ToDictionary(Function(v) v.label)
        Dim vectors As New List(Of Double())

        ' 20261231 performance optimization:
        ' generate the random walks in parallel threads (the random number
        ' generator is thread-local and the graph data is read-only after
        ' the preprocess, and hence the walks can be running in parallel safely)
        For Each path As IList(Of Vertex) In graph.SimulateWalksParallel(numWalks, walkLength)
            Dim chars As Char() = path _
                .Select(Function(v) getVocabulary(vertexSet(v.label))) _
                .Select(Function(key)
                            If vocabulary.ContainsKey(key) Then
                                Return vocabulary(key)
                            Else
                                Return vocabulary(other)
                            End If
                        End Function) _
                .ToArray
            Dim seq As String = New String(chars)

            Call vectors.Add(sgt.fitVector(seq))
        Next

        If vectors.Count = 0 Then
            Return {}
        End If

        ' 20261231 performance optimization:
        ' accumulate and normalize the mean vector of the walks via SIMD
        Dim mean As Double() = vectors(0)

        For i As Integer = 1 To vectors.Count - 1
            mean = SimdParallel.Add(mean, vectors(i))
        Next

        Return SimdParallel.MultiplyScalar(1.0 / vectors.Count, mean)
    End Function

End Class
