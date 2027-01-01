#Region "Microsoft.VisualBasic::eb0deff6a877b58274d11f2912e908ae, Data_science\MachineLearning\Bootstrapping\GraphEmbedding\complex\Gradients.vb"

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

'   Total Lines: 94
'    Code Lines: 85 (90.43%)
' Comment Lines: 0 (0.00%)
'    - Xml Docs: 0.00%
' 
'   Blank Lines: 9 (9.57%)
'     File Size: 5.11 KB


'     Class Gradients
' 
'         Constructor: (+1 Overloads) Sub New
' 
'         Function: sigmoid
' 
'         Sub: calculateGradients
' 
' 
' /********************************************************************************/

#End Region

Imports Microsoft.VisualBasic.Data.GraphTheory.GraphEmbedding.struct
Imports std = System.Math

Namespace GraphEmbedding.complex_NNE_AER

    Public Class Gradients
        Public curTriple As Triple
        Public dLabel As Double
        Public Real_MatrixE As Matrix
        Public Real_MatrixR As Matrix
        Public Imag_MatrixE As Matrix
        Public Imag_MatrixR As Matrix
        Public Real_MatrixEGradient As Matrix
        Public Real_MatrixRGradient As Matrix
        Public Imag_MatrixEGradient As Matrix
        Public Imag_MatrixRGradient As Matrix
        Public dLambda As Double
        Public dSize As Double

        Public Sub New(inTriple As Triple, inLabel As Double, in_Real_MatrixE As Matrix, in_Real_MatrixR As Matrix, in_Imag_MatrixE As Matrix, in_Imag_MatrixR As Matrix, in_Real_MatrixEGradient As Matrix, in_Real_MatrixRGradient As Matrix, in_Imag_MatrixEGradient As Matrix, in_Imag_MatrixRGradient As Matrix, inLambda As Double, inSize As Double)
            curTriple = inTriple
            dLabel = inLabel
            Real_MatrixE = in_Real_MatrixE
            Real_MatrixR = in_Real_MatrixR
            Imag_MatrixE = in_Imag_MatrixE
            Imag_MatrixR = in_Imag_MatrixR
            Real_MatrixEGradient = in_Real_MatrixEGradient
            Real_MatrixRGradient = in_Real_MatrixRGradient
            Imag_MatrixEGradient = in_Imag_MatrixEGradient
            Imag_MatrixRGradient = in_Imag_MatrixRGradient
            dLambda = inLambda
            dSize = inSize
        End Sub

        Public Overridable Function sigmoid(x As Double) As Double
            Dim y = 0.0
            If x > 10.0 Then
                y = 1.0
            ElseIf x < -10.0 Then
                y = 0.0
            Else
                y = 1.0 / (1.0 + std.Exp(-x))
            End If
            Return y
        End Function

        Public Overridable Sub calculateGradients()
            ' 20261231 performance optimization: cache the involved matrix rows
            ' locally to avoid the bounds check and double index indirection of
            ' the matrix .get/.add method calls inside the factor loop
            Dim iNumberOfFactors As Integer = Real_MatrixE.columns()
            Dim iHead As Integer = curTriple.head()
            Dim iTail As Integer = curTriple.tail()
            Dim iRelation As Integer = curTriple.relation()
            Dim reHead As Double() = Real_MatrixE.row(iHead)
            Dim reTail As Double() = Real_MatrixE.row(iTail)
            Dim reRel As Double() = Real_MatrixR.row(iRelation)
            Dim imHead As Double() = Imag_MatrixE.row(iHead)
            Dim imTail As Double() = Imag_MatrixE.row(iTail)
            Dim imRel As Double() = Imag_MatrixR.row(iRelation)
            Dim gReHead As Double() = Real_MatrixEGradient.row(iHead)
            Dim gReTail As Double() = Real_MatrixEGradient.row(iTail)
            Dim gReRel As Double() = Real_MatrixRGradient.row(iRelation)
            Dim gImHead As Double() = Imag_MatrixEGradient.row(iHead)
            Dim gImTail As Double() = Imag_MatrixEGradient.row(iTail)
            Dim gImRel As Double() = Imag_MatrixRGradient.row(iRelation)
            Dim dEta = 0.0

            For p = 0 To iNumberOfFactors - 1
                dEta += reHead(p) *
                    reRel(p) *
                    reTail(p) -
                    imHead(p) *
                    imRel(p) *
                    reTail(p) +
                    reHead(p) *
                    imRel(p) *
                    imTail(p) +
                    imHead(p) *
                    reRel(p) *
                    imTail(p)
            Next

            Dim dPartial = -dLabel * sigmoid(-dLabel * dEta)
            Dim dRegular As Double = 2.0 * (dLambda / iNumberOfFactors)

            For p = 0 To iNumberOfFactors - 1
                Dim dRealHead As Double
                Dim dRealTail As Double
                Dim dRealRel As Double
                Dim dImagHead As Double
                Dim dImagTail As Double
                Dim dImagRel As Double

                dRealHead = reRel(p) * reTail(p) + imRel(p) * imTail(p)
                dRealTail = reRel(p) * reHead(p) - imRel(p) * imHead(p)
                dRealRel = reHead(p) * reTail(p) + imHead(p) * imTail(p)
                dImagHead = reRel(p) * imTail(p) - imRel(p) * reTail(p)
                dImagTail = reRel(p) * imHead(p) + imRel(p) * reHead(p)
                dImagRel = reHead(p) * imTail(p) - imHead(p) * reTail(p)

                gReHead(p) += (dPartial * dRealHead + dRegular * reHead(p)) / dSize
                gReTail(p) += (dPartial * dRealTail + dRegular * reTail(p)) / dSize
                gReRel(p) += (dPartial * dRealRel + dRegular * reRel(p)) / dSize
                gImHead(p) += (dPartial * dImagHead + dRegular * imHead(p)) / dSize
                gImTail(p) += (dPartial * dImagTail + dRegular * imTail(p)) / dSize
                gImRel(p) += (dPartial * dImagRel + dRegular * imRel(p)) / dSize
            Next
        End Sub
    End Class

End Namespace
