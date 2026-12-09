#Region "Microsoft.VisualBasic::1df64891161ef7802d40f3b978029134, Data\BinaryData\netCDF\Components\variable.vb"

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

'   Total Lines: 105
'    Code Lines: 45 (42.86%)
' Comment Lines: 50 (47.62%)
'    - Xml Docs: 98.00%
' 
'   Blank Lines: 10 (9.52%)
'     File Size: 3.67 KB


'     Class variable
' 
'         Properties: attributes, dimensionality, dimensions, name, offset
'                     record, size, type, value
' 
'         Function: FindAttribute, GetRegion, ToString
' 
'     Enum dimensionality
' 
' 
'  
' 
' 
' 
' 
' /********************************************************************************/

#End Region

Imports System.Runtime.CompilerServices
Imports System.Xml.Serialization
Imports Microsoft.VisualBasic.Data.IO
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data

Namespace Components

    ''' <summary>
    ''' 变量对象,CDF文件之中的实验数据之类的数据都是保存于这个对象之中的
    ''' </summary>
    Public Class variable

        ''' <summary>
        ''' String with the name of the variable
        ''' </summary>
        ''' <returns></returns>
        <XmlAttribute> Public Property name As String
        ''' <summary>
        ''' Array with the dimension IDs of the variable.
        ''' (<see cref="Header.dimensions"/>)
        ''' </summary>
        ''' <returns></returns>
        ''' <remarks>
        ''' Dimension ID (index into dim_list) for variable
        ''' shape. We say this Is a "record variable" if And only
        ''' if the first dimension Is the record dimension.
        ''' </remarks>
        <XmlAttribute> Public Property dimensions As Integer()

        ''' <summary>
        ''' The rank of the variable, which is derived from the number of entries
        ''' inside <see cref="dimensions"/>.
        ''' </summary>
        ''' <returns>The dimensionality of the variable.</returns>
        Public ReadOnly Property dimensionality As dimensionality
            Get
                If dimensions.IsNullOrEmpty Then
                    Return dimensionality.scalar
                ElseIf dimensions.Length = 1 Then
                    Return dimensionality.vector
                Else
                    Return dimensionality.matrix
                End If
            End Get
        End Property

        ''' <summary>
        ''' Array with the attributes of the variable
        ''' </summary>
        ''' <returns></returns>
        Public Property attributes As attribute()
        ''' <summary>
        ''' String with the type of the variable
        ''' </summary>
        ''' <returns></returns>
        <XmlAttribute> Public Property type As CDFDataTypes
        ''' <summary>
        ''' Number with the size of the variable.(在文件之中的数据字节大小)
        ''' </summary>
        ''' <returns></returns>
        ''' <remarks>
        ''' Variable size. If not a record variable, the amount
        ''' of space in bytes allocated to the variable's data.
        ''' </remarks>
        <XmlAttribute> Public Property size As Long
        ''' <summary>
        ''' Number with the offset where of the variable begins
        ''' </summary>
        ''' <returns></returns>
        <XmlAttribute> Public Property offset As Long
        ''' <summary>
        ''' True if Is a record variable, false otherwise
        ''' </summary>
        ''' <returns></returns>
        <XmlAttribute> Public Property record As Boolean

        ''' <summary>
        ''' 惰性求值的属性
        ''' </summary>
        ''' <returns></returns>
        Public Property value As ICDFDataVector

        ''' <summary>
        ''' Finds one variable attribute by its name.
        ''' </summary>
        ''' <param name="name">Name of the attribute to look for.</param>
        ''' <returns>The attribute metadata, or ``Nothing`` if it does not exist.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Function FindAttribute(name As String) As attribute
            Return attributes.FirstOrDefault(Function(a) a.name = name)
        End Function

        ''' <summary>
        ''' Gets the byte region of the file where the data of this variable is
        ''' stored.
        ''' </summary>
        ''' <returns>The data region defined by <see cref="offset"/> and <see cref="size"/>.</returns>
        Public Function GetRegion() As BufferRegion
            Return New BufferRegion With {
                .position = offset,
                .size = size
            }
        End Function

        ''' <summary>
        ''' Returns a CDL-like ``Dim name[offset=x] As type`` description of the
        ''' variable.
        ''' </summary>
        ''' <returns>The variable name, its offset and its type.</returns>
        Public Overrides Function ToString() As String
            Return $"Dim {name}[offset={offset}] As {type.Description}"
        End Function
    End Class

    ''' <summary>
    ''' dimensionality (rank) of the variable
    ''' 
    ''' 0 for scalar, 1 for vector, 2 for matrix
    ''' </summary>
    Public Enum dimensionality

        ''' <summary>
        ''' Scalar variable: the rank is0, the variable has no dimensions.
        ''' </summary>
        scalar = 0
        ''' <summary>
        ''' Vector variable: the rank is1, the variable has one dimension.
        ''' </summary>
        vector = 1
        ''' <summary>
        ''' Matrix variable: the rank is2, the variable has two or more dimensions.
        ''' </summary>
        matrix = 2
    End Enum
End Namespace
