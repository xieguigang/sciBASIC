#Region "Microsoft.VisualBasic::c8c0d8ec16d8383bb27e089f6f5a3051, Data\BinaryData\netCDF\Components\DimensionList.vb"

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

'   Total Lines: 23
'    Code Lines: 16 (69.57%)
' Comment Lines: 0 (0.00%)
'    - Xml Docs: 0.00%
' 
'   Blank Lines: 7 (30.43%)
'     File Size: 631 B


'     Class DimensionList
' 
'         Properties: dimensions, HaveRecordDimension, recordId, recordName
' 
'         Function: ToString
' 
' 
' /********************************************************************************/

#End Region

Imports System.Xml.Serialization

Namespace Components

    ''' <summary>
    ''' The dimension section of a CDF header: all <see cref="Dimension"/>
    ''' definitions together with the id and the name of the unlimited (record)
    ''' dimension, if the file has one.
    ''' </summary>
    Public Class DimensionList

        ''' <summary>
        ''' Id (index inside <see cref="dimensions"/>) of the unlimited record
        ''' dimension, or ``Nothing`` when the file has no record dimension.
        ''' </summary>
        <XmlAttribute> Public Property recordId As Integer?
        ''' <summary>
        ''' Name of the unlimited record dimension; ``NA`` when the file has no
        ''' record dimension.
        ''' </summary>
        <XmlAttribute> Public Property recordName As String

        ''' <summary>
        ''' True when this dimension list contains an unlimited (record)
        ''' dimension.
        ''' </summary>
        ''' <returns>True for a file which has a record dimension.</returns>
        Public ReadOnly Property HaveRecordDimension As Boolean
            Get
                Return Not (recordId Is Nothing AndAlso recordName = "NA")
            End Get
        End Property

        ''' <summary>
        ''' All dimensions declared in the file header, in the order of their ids.
        ''' </summary>
        ''' <returns>The dimension table of the file.</returns>
        Public Property dimensions As Dimension()

        ''' <summary>
        ''' Returns the record dimension id together with its name.
        ''' </summary>
        ''' <returns>The display form ``[id] name`` of the record dimension.</returns>
        Public Overrides Function ToString() As String
            Return $"[{recordId}] {recordName}"
        End Function
    End Class

End Namespace
