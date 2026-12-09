#Region "Microsoft.VisualBasic::7dd388488103e002a0436b9396da5f83, Data\BinaryData\netCDF\Components\Dimension.vb"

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

'   Total Lines: 54
'    Code Lines: 33 (61.11%)
' Comment Lines: 10 (18.52%)
'    - Xml Docs: 90.00%
' 
'   Blank Lines: 11 (20.37%)
'     File Size: 1.64 KB


'     Structure Dimension
' 
'         Properties: name
' 
'         Constructor: (+2 Overloads) Sub New
'         Function: FromVector, ToString
' 
' 
' /********************************************************************************/

#End Region

Imports System.Xml.Serialization
Imports Microsoft.VisualBasic.ComponentModel.Collection.Generic
Imports Microsoft.VisualBasic.ComponentModel.DataSourceModel.Repository
Imports Microsoft.VisualBasic.DataStorage.netCDF.DataVector

Namespace Components

    ''' <summary>
    ''' ``[name => size]``
    ''' </summary>
    ''' 
    <XmlType("dim", [Namespace]:=Data.Xml.netCDF)>
    Public Structure Dimension : Implements INamedValue

        ''' <summary>
        ''' String with the name of the dimension
        ''' </summary>
        <XmlAttribute>
        Public Property name As String Implements IKeyedEntity(Of String).Key

        ''' <summary>
        ''' Number with the size of the dimension
        ''' </summary>
        <XmlText>
        Dim size As Long

        ''' <summary>
        ''' Creates a dimension with the given <paramref name="name"/> and element
        ''' count <paramref name="size"/>.
        ''' </summary>
        ''' <param name="name">Name of the dimension as it appears in the CDF header.</param>
        ''' <param name="size">Number of elements along this dimension.</param>
        Sub New(name As String, size As Long)
            Me.name = name
            Me.size = size
        End Sub

        ''' <summary>
        ''' Creates a dimension whose size equals the length of the given
        ''' <see cref="chars"/> vector. This is used when a single string value
        ''' is stored as a char variable.
        ''' </summary>
        ''' <param name="chrs">The char vector which defines the dimension size.</param>
        Sub New(chrs As chars)
            Me.size = CLng(chrs.Length)
        End Sub

        ''' <summary>
        ''' Returns the dimension in the ``name(size=n)`` display form.
        ''' </summary>
        ''' <returns>The dimension name together with its size.</returns>
        Public Overrides Function ToString() As String
            Return $"{name}(size={size})"
        End Function

        ''' <summary>
        ''' Creates a dimension definition which matches the length of the given
        ''' data vector. When <paramref name="dimName"/> is empty a unique name
        ''' of the form ``sizeof_xxx`` is generated automatically.
        ''' </summary>
        ''' <typeparam name="T">Element type of the data vector.</typeparam>
        ''' <param name="data">The data vector which defines the dimension size.</param>
        ''' <param name="dimName">Optional name of the dimension.</param>
        ''' <returns>The generated dimension metadata.</returns>
        Public Shared Function FromVector(Of T)(data As CDFData(Of T), Optional dimName As String = Nothing) As Dimension
            Dim dimSize As Long = data.Length

            If dimName.StringEmpty Then
                dimName = $"{App.GetNextUniqueName("sizeof_")}_{GetType(T).Name.ToLower}"
            End If

            Return New Dimension With {
                .name = dimName,
                .size = dimSize
            }
        End Function
    End Structure

End Namespace
