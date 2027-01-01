#Region "Microsoft.VisualBasic::f34f2210d204a3cb7e18568533775713, Data_science\MachineLearning\Bootstrapping\GraphEmbedding\complex_NNE_AER\AdaGrad.vb"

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

'   Total Lines: 135
'    Code Lines: 122 (90.37%)
' Comment Lines: 2 (1.48%)
'    - Xml Docs: 0.00%
' 
'   Blank Lines: 11 (8.15%)
'     File Size: 7.14 KB


'     Class AdaGrad
' 
'         Constructor: (+1 Overloads) Sub New
'         Sub: gradientDescent
' 
' 
' /********************************************************************************/

#End Region

Imports Microsoft.VisualBasic.Data.GraphTheory.GraphEmbedding.struct
Imports std = System.Math

Namespace GraphEmbedding.complex_NNE_AER

    Public Class AdaGrad
        Public lstPosTriples As List(Of Triple)
        Public lstHeadNegTriples As List(Of Triple)
        Public lstTailNegTriples As List(Of Triple)
        Public lstRules As List(Of Rule)
        Public Real_MatrixE As Matrix
        Public Real_MatrixR As Matrix
        Public Imag_MatrixE As Matrix
        Public Imag_MatrixR As Matrix
        Public Real_MatrixEGradient As Matrix
        Public Real_MatrixRGradient As Matrix
        Public Imag_MatrixEGradient As Matrix
        Public Imag_MatrixRGradient As Matrix
        Public Real_MatrixEGSquare As Matrix
        Public Real_MatrixRGSquare As Matrix
        Public Imag_MatrixEGSquare As Matrix
        Public Imag_MatrixRGSquare As Matrix
        Public dGamma As Double
        Public dLambda As Double
        Public dMu As Double

        Public Sub New(inLstPosTriples As List(Of Triple), inLstHeadNegTriples As List(Of Triple), inLstTailNegTriples As List(Of Triple), inLstRules As List(Of Rule), in_Real_MatrixE As Matrix, in_Real_MatrixR As Matrix, in_Imag_MatrixE As Matrix, in_Imag_MatrixR As Matrix, in_Real_MatrixEGradient As Matrix, in_Real_MatrixRGradient As Matrix, in_Imag_MatrixEGradient As Matrix, in_Imag_MatrixRGradient As Matrix, in_Real_MatrixEGSquare As Matrix, in_Real_MatrixRGSquare As Matrix, in_Imag_MatrixEGSquare As Matrix, in_Imag_MatrixRGSquare As Matrix, inGamma As Double, inLambda As Double, inMu As Double)
            lstPosTriples = inLstPosTriples
            lstHeadNegTriples = inLstHeadNegTriples
            lstTailNegTriples = inLstTailNegTriples
            lstRules = inLstRules
            Real_MatrixE = in_Real_MatrixE
            Real_MatrixR = in_Real_MatrixR
            Imag_MatrixE = in_Imag_MatrixE
            Imag_MatrixR = in_Imag_MatrixR
            Real_MatrixEGradient = in_Real_MatrixEGradient
            Real_MatrixRGradient = in_Real_MatrixRGradient
            Imag_MatrixEGradient = in_Imag_MatrixEGradient
            Imag_MatrixRGradient = in_Imag_MatrixRGradient
            Real_MatrixEGSquare = in_Real_MatrixEGSquare
            Real_MatrixRGSquare = in_Real_MatrixRGSquare
            Imag_MatrixEGSquare = in_Imag_MatrixEGSquare
            Imag_MatrixRGSquare = in_Imag_MatrixRGSquare
            dGamma = inGamma
            dLambda = inLambda
            dMu = inMu
        End Sub

        ''' <summary>
        ''' 20261231 performance optimization:
        ''' each batch only touches the matrix rows that referenced by the batch
        ''' triples and rules, and so:
        ''' 
        ''' 1. clear the gradient rows of the touched rows only
        ''' 2. rescale the gradient of the touched rows only
        ''' 3. apply the adagrad parameter update on the touched rows only
        ''' 
        ''' the gradient rows that not touched by the current batch are all zero,
        ''' and hence the adagrad update and the gradient square accumulation on
        ''' those rows are all no-op, and can be skipped safely.
        ''' </summary>
        Public Overridable Sub gradientDescent()
            Dim touchedEntities As New HashSet(Of Integer)()
            Dim touchedRelations As New HashSet(Of Integer)()

            For iID = 0 To lstPosTriples.Count - 1
                touchedEntities.Add(lstPosTriples(iID).head())
                touchedEntities.Add(lstPosTriples(iID).tail())
                touchedRelations.Add(lstPosTriples(iID).relation())
            Next
            For iID = 0 To lstHeadNegTriples.Count - 1
                touchedEntities.Add(lstHeadNegTriples(iID).head())
                touchedEntities.Add(lstHeadNegTriples(iID).tail())
                touchedRelations.Add(lstHeadNegTriples(iID).relation())
            Next
            For iID = 0 To lstTailNegTriples.Count - 1
                touchedEntities.Add(lstTailNegTriples(iID).head())
                touchedEntities.Add(lstTailNegTriples(iID).tail())
                touchedRelations.Add(lstTailNegTriples(iID).relation())
            Next
            For iID = 0 To lstRules.Count - 1
                touchedRelations.Add(lstRules(iID).relations()(0).rid())
                touchedRelations.Add(lstRules(iID).relations()(1).rid())
            Next

            Real_MatrixEGradient.clearRows(touchedEntities)
            Real_MatrixRGradient.clearRows(touchedRelations)
            Imag_MatrixEGradient.clearRows(touchedEntities)
            Imag_MatrixRGradient.clearRows(touchedRelations)

            Dim iSize = lstPosTriples.Count + lstHeadNegTriples.Count + lstTailNegTriples.Count

            For iID = 0 To lstPosTriples.Count - 1
                Call New Gradients(lstPosTriples(iID), 1.0, Real_MatrixE, Real_MatrixR, Imag_MatrixE, Imag_MatrixR, Real_MatrixEGradient, Real_MatrixRGradient, Imag_MatrixEGradient, Imag_MatrixRGradient, dLambda, iSize).calculateGradients()
            Next
            For iID = 0 To lstHeadNegTriples.Count - 1
                Call New Gradients(lstHeadNegTriples(iID), -1.0, Real_MatrixE, Real_MatrixR, Imag_MatrixE, Imag_MatrixR, Real_MatrixEGradient, Real_MatrixRGradient, Imag_MatrixEGradient, Imag_MatrixRGradient, dLambda, iSize).calculateGradients()
            Next
            For iID = 0 To lstTailNegTriples.Count - 1
                Call New Gradients(lstTailNegTriples(iID), -1.0, Real_MatrixE, Real_MatrixR, Imag_MatrixE, Imag_MatrixR, Real_MatrixEGradient, Real_MatrixRGradient, Imag_MatrixEGradient, Imag_MatrixRGradient, dLambda, iSize).calculateGradients()
            Next
            For iID = 0 To lstRules.Count - 1
                Call New AERGradients(lstRules(iID), Real_MatrixR, Imag_MatrixR, Real_MatrixRGradient, Imag_MatrixRGradient, dMu, dLambda).calculateGradients()
            Next

            For Each rowID As Integer In touchedEntities
                Call Real_MatrixEGradient.rescaleRow(rowID)
                Call Imag_MatrixEGradient.rescaleRow(rowID)
            Next
            For Each rowID As Integer In touchedRelations
                Call Real_MatrixRGradient.rescaleRow(rowID)
                Call Imag_MatrixRGradient.rescaleRow(rowID)
            Next

            For Each rowID As Integer In touchedEntities
                Call Real_MatrixE.adagradUpdate(rowID, dGamma, Real_MatrixEGradient, Real_MatrixEGSquare)
                Call Imag_MatrixE.adagradUpdate(rowID, dGamma, Imag_MatrixEGradient, Imag_MatrixEGSquare)
            Next
            For Each rowID As Integer In touchedRelations
                Call Real_MatrixR.adagradUpdate(rowID, dGamma, Real_MatrixRGradient, Real_MatrixRGSquare)
                Call Imag_MatrixR.adagradUpdate(rowID, dGamma, Imag_MatrixRGradient, Imag_MatrixRGSquare)
            Next

            'Real_MatrixE.truncate(0.0, 1.0);
            'Imag_MatrixE.truncate(0.0, 1.0);
            For Each ent As Integer In touchedEntities
                Call Real_MatrixE.truncate_row(0, 1, ent)
                Call Imag_MatrixE.truncate_row(0, 1, ent)
            Next
        End Sub
    End Class

End Namespace
