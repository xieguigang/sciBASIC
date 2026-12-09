#Region "Microsoft.VisualBasic::3c5b3e380d8a8ed4ddc34e8dbd47c9e9, Data\BinaryData\netCDF\Components\ICDFDataVector.vb"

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

'   Total Lines: 15
'    Code Lines: 10 (66.67%)
' Comment Lines: 0 (0.00%)
'    - Xml Docs: 0.00%
' 
'   Blank Lines: 5 (33.33%)
'     File Size: 386 B


'     Interface ICDFDataVector
' 
'         Properties: cdfDataType, genericValue, length
' 
'         Function: GetBuffer
' 
' 
' /********************************************************************************/

#End Region

Imports System.Text
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data

Namespace Components

    ''' <summary>
    ''' The unified data vector interface of a variable value which is stored in
    ''' a CDF file. Every CDF data type has its own implementation (see
    ''' <see cref="DataVector.CDFData(Of T)"/>); this interface only exposes the
    ''' type independent members which the reader and the writer need.
    ''' </summary>
    Public Interface ICDFDataVector

        ''' <summary>
        ''' CDF data type of this vector, which selects its on-disk
        ''' representation.
        ''' </summary>
        ''' <returns>The CDF type code of the elements.</returns>
        ReadOnly Property cdfDataType As CDFDataTypes
        ''' <summary>
        ''' The strongly typed CLR array which backs this vector.
        ''' </summary>
        ''' <returns>The raw data array of the vector.</returns>
        ReadOnly Property genericValue As Array
        ''' <summary>
        ''' Number of elements inside this vector.
        ''' </summary>
        ''' <returns>The element count of the vector.</returns>
        ReadOnly Property length As Integer

        ''' <summary>
        ''' Converts the whole vector into the big-endian byte block which is
        ''' written into the data section of a CDF file.
        ''' </summary>
        ''' <param name="encoding">Text encoding used for char and string data.</param>
        ''' <returns>The binary block of this vector.</returns>
        Function GetBuffer(encoding As Encoding) As Byte()

    End Interface
End Namespace
