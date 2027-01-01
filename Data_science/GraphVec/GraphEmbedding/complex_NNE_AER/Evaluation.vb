#Region "Microsoft.VisualBasic::f1cb8af010b72f4eb4fa59345cd591be, Data_science\MachineLearning\Bootstrapping\GraphEmbedding\complex\Evaluation.vb"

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

'   Total Lines: 144
'    Code Lines: 135 (93.75%)
' Comment Lines: 0 (0.00%)
'    - Xml Docs: 0.00%
' 
'   Blank Lines: 9 (6.25%)
'     File Size: 7.08 KB


'     Class Evaluation
' 
'         Constructor: (+1 Overloads) Sub New
'         Sub: calculateMetrics
' 
' 
' /********************************************************************************/

#End Region

Imports System.Threading.Tasks
Imports Microsoft.VisualBasic.Data.GraphTheory.GraphEmbedding.struct

Namespace GraphEmbedding.complex_NNE_AER

    Public Class Evaluation
        Public lstTestTriples As TripleSet
        Public lstAllTriples As Dictionary(Of String, Boolean)
        Public Real_MatrixE As Matrix
        Public Real_MatrixR As Matrix
        Public Imag_MatrixE As Matrix
        Public Imag_MatrixR As Matrix
        Public dMRR As Double
        Public dMeanRank As Double
        Public dMedian As Double
        Public dHits1 As Double
        Public dHits3 As Double
        Public dHits5 As Double
        Public dHits10 As Double

        ' 20261231 performance optimization:
        ' the all triples dictionary keys is the "head TAB relation TAB tail"
        ' string, and the original code builds such a string for every candidate
        ' entity in the ranking loops. here we encode the triple as a single
        ' long integer value and use a hash set for the membership test
        Private ReadOnly allTriplesNum As HashSet(Of Long)
        Private ReadOnly allTriplesFallback As Dictionary(Of String, Boolean)
        Private ReadOnly evalNumEntities As Integer
        Private ReadOnly evalNumRelations As Integer

        Public Sub New(inLstTestTriples As TripleSet, inLstAllTriples As Dictionary(Of String, Boolean), in_Real_MatrixE As Matrix, in_Real_MatrixR As Matrix, in_Imag_MatrixE As Matrix, in_Imag_MatrixR As Matrix)
            lstTestTriples = inLstTestTriples
            lstAllTriples = inLstAllTriples
            Real_MatrixE = in_Real_MatrixE
            Real_MatrixR = in_Real_MatrixR
            Imag_MatrixE = in_Imag_MatrixE
            Imag_MatrixR = in_Imag_MatrixR
            evalNumEntities = Real_MatrixE.rows()
            evalNumRelations = Real_MatrixR.rows()
            allTriplesNum = New HashSet(Of Long)()
            allTriplesFallback = New Dictionary(Of String, Boolean)()

            For Each key As String In inLstAllTriples.Keys
                Dim tokens As String() = key.Split(vbTab)
                Dim h, r, t As Integer

                If tokens.Length = 3 AndAlso
                    Integer.TryParse(tokens(0), h) AndAlso
                    Integer.TryParse(tokens(1), r) AndAlso
                    Integer.TryParse(tokens(2), t) Then

                    Call allTriplesNum.Add(encodeKey(h, r, t))
                Else
                    ' keep the malformed keys for the fallback string test
                    allTriplesFallback(key) = True
                End If
            Next
        End Sub

        Private Function encodeKey(head As Integer, relation As Integer, tail As Integer) As Long
            Return (CLng(head) * evalNumRelations + relation) * evalNumEntities + tail
        End Function

        ''' <summary>
        ''' test that the given triple is not exists in the all triples dictionary
        ''' </summary>
        Private Function notInAllTriples(head As Integer, relation As Integer, tail As Integer) As Boolean
            If allTriplesNum.Contains(encodeKey(head, relation, tail)) Then
                Return False
            ElseIf allTriplesFallback.Count > 0 Then
                Return Not allTriplesFallback.ContainsKey($"{head}" & vbTab & $"{relation}" & vbTab & $"{tail}")
            Else
                Return True
            End If
        End Function

        Public Overridable Sub calculateMetrics()
            Dim iNumberOfEntities As Integer = Real_MatrixE.rows()
            Dim iNumberOfFactors As Integer = Real_MatrixE.columns()
            Dim iList As List(Of Double) = New List(Of Double)()
            Dim nTriples As Integer = lstTestTriples.triples()

            ' 20261231 performance optimization:
            '
            ' 1. cache the matrix rows involved by the current triple to avoid
            '    the bounds check and the double index indirection of the matrix
            '    .get method calls inside the ranking loops
            ' 2. the rank calculation of each test triple is independent, and
            '    hence the ranking loops can be running in parallel threads
            '
            ' the per-factor floating point operations are kept exactly the same
            ' as the original implementation, and the aggregation of the metric
            ' averages also keeps the original order, and so the result metrics
            ' are identical with the original serial implementation.
            Dim rankResults As (iLeftRank As Integer,
                iLeftIdentical As Integer,
                iRightRank As Integer,
                iRightIdentical As Integer)() =
                New (iLeftRank As Integer,
                iLeftIdentical As Integer,
                iRightRank As Integer,
                iRightIdentical As Integer)(nTriples - 1) {}

            System.Threading.Tasks.Parallel.For(0, nTriples,
                Sub(iID)
                    Dim iRelation As Integer = lstTestTriples.get(iID).relation()
                    Dim iHead As Integer = lstTestTriples.get(iID).head()
                    Dim iTail As Integer = lstTestTriples.get(iID).tail()

                    Dim reRel As Double() = Real_MatrixR.row(iRelation)
                    Dim imRel As Double() = Imag_MatrixR.row(iRelation)
                    Dim reTail As Double() = Real_MatrixE.row(iTail)
                    Dim imTail As Double() = Imag_MatrixE.row(iTail)
                    Dim reHead As Double() = Real_MatrixE.row(iHead)
                    Dim imHead As Double() = Imag_MatrixE.row(iHead)

                    Dim dTargetValue = 0.0
                    For p = 0 To iNumberOfFactors - 1
                        dTargetValue += reHead(p) * reRel(p) * reTail(p) - imHead(p) * imRel(p) * reTail(p) + reHead(p) * imRel(p) * imTail(p) + imHead(p) * reRel(p) * imTail(p)
                    Next

                    Dim iLeftRank = 1
                    Dim iLeftIdentical = 0
                    For iLeftID = 0 To iNumberOfEntities - 1
                        If notInAllTriples(iLeftID, iRelation, iTail) Then
                            Dim reLeft As Double() = Real_MatrixE.row(iLeftID)
                            Dim imLeft As Double() = Imag_MatrixE.row(iLeftID)
                            Dim dValue = 0.0

                            For p = 0 To iNumberOfFactors - 1
                                dValue += reLeft(p) * reRel(p) * reTail(p) - imLeft(p) * imRel(p) * reTail(p) + reLeft(p) * imRel(p) * imTail(p) + imLeft(p) * reRel(p) * imTail(p)
                            Next

                            If dValue > dTargetValue Then
                                iLeftRank += 1
                            End If
                            If dValue = dTargetValue Then
                                iLeftIdentical += 1
                            End If
                        End If
                    Next

                    Dim iRightRank = 1
                    Dim iRightIdentical = 0
                    For iRightID = 0 To iNumberOfEntities - 1
                        If notInAllTriples(iHead, iRelation, iRightID) Then
                            Dim reRight As Double() = Real_MatrixE.row(iRightID)
                            Dim imRight As Double() = Imag_MatrixE.row(iRightID)
                            Dim dValue = 0.0

                            For p = 0 To iNumberOfFactors - 1
                                dValue += reHead(p) * reRel(p) * reRight(p) - imHead(p) * imRel(p) * reRight(p) + reHead(p) * imRel(p) * imRight(p) + imHead(p) * reRel(p) * imRight(p)
                            Next

                            If dValue > dTargetValue Then
                                iRightRank += 1
                            End If
                            If dValue = dTargetValue Then
                                iRightIdentical += 1
                            End If
                        End If
                    Next

                    rankResults(iID) = (iLeftRank, iLeftIdentical, iRightRank, iRightIdentical)
                End Sub)

            Dim avgHits1 = 0, avgHits3 = 0, avgHits5 = 0, avgHits10 = 0
            Dim avgMRR = 0.0
            Dim avgMeanRank = 0.0
            Dim iCnt = 0

            For iID As Integer = 0 To nTriples - 1
                Dim iLeftRank As Integer = rankResults(iID).iLeftRank
                Dim iLeftIdentical As Integer = rankResults(iID).iLeftIdentical
                Dim iRightRank As Integer = rankResults(iID).iRightRank
                Dim iRightIdentical As Integer = rankResults(iID).iRightIdentical

                Dim dLeftRank = (2.0 * iLeftRank + iLeftIdentical) / 2.0
                Dim iLeftHits1 = 0, iLeftHits3 = 0, iLeftHits5 = 0, iLeftHits10 = 0
                If dLeftRank <= 1.0 Then
                    iLeftHits1 = 1
                End If
                If dLeftRank <= 3.0 Then
                    iLeftHits3 = 1
                End If
                If dLeftRank <= 5.0 Then
                    iLeftHits5 = 1
                End If
                If dLeftRank <= 10.0 Then
                    iLeftHits10 = 1
                End If
                avgMRR += 1.0 / dLeftRank
                avgMeanRank += dLeftRank
                avgHits1 += iLeftHits1
                avgHits3 += iLeftHits3
                avgHits5 += iLeftHits5
                avgHits10 += iLeftHits10
                iList.Add(dLeftRank)
                iCnt += 1

                Dim dRightRank = (2.0 * iRightRank + iRightIdentical) / 2.0
                Dim iRightHits1 = 0, iRightHits3 = 0, iRightHits5 = 0, iRightHits10 = 0
                If dRightRank <= 1.0 Then
                    iRightHits1 = 1
                End If
                If dRightRank <= 3.0 Then
                    iRightHits3 = 1
                End If
                If dRightRank <= 5.0 Then
                    iRightHits5 = 1
                End If
                If dRightRank <= 10.0 Then
                    iRightHits10 = 1
                End If
                avgMRR += 1.0 / dRightRank
                avgMeanRank += dRightRank
                avgHits1 += iRightHits1
                avgHits3 += iRightHits3
                avgHits5 += iRightHits5
                avgHits10 += iRightHits10
                iList.Add(dRightRank)
                iCnt += 1
            Next

            dMRR = avgMRR / iCnt
            dMeanRank = avgMeanRank / iCnt
            dHits1 = avgHits1 / iCnt
            dHits3 = avgHits3 / iCnt
            dHits5 = avgHits5 / iCnt
            dHits10 = avgHits10 / iCnt

            iList.Sort()
            Dim indx As Integer = iList.Count / 2
            If iList.Count Mod 2 = 0 Then
                dMedian = (iList(indx - 1) + iList(indx)) / 2.0
            Else
                dMedian = iList(indx)
            End If
        End Sub
    End Class

End Namespace
