#Region "Microsoft.VisualBasic::0e2730af092c6d4d943b6700f18e767b, Data\BinaryData\netCDF\Components\attribute.vb"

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

'   Total Lines: 101
'    Code Lines: 70 (69.31%)
' Comment Lines: 18 (17.82%)
'    - Xml Docs: 100.00%
' 
'   Blank Lines: 13 (12.87%)
'     File Size: 4.33 KB


'     Class attribute
' 
'         Properties: name, type, value
' 
'         Constructor: (+3 Overloads) Sub New
'         Function: getBytes, getObjectValue, ToString
' 
' 
' /********************************************************************************/

#End Region

Imports System.Xml.Serialization
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data
Imports Microsoft.VisualBasic.Net.Http
Imports Microsoft.VisualBasic.Text

Namespace Components

    ''' <summary>
    ''' 属对象性,主要是记录一些注解信息
    ''' </summary>
    Public Class attribute

        ''' <summary>
        ''' String with the name of the attribute
        ''' </summary>
        ''' <returns></returns>
        <XmlAttribute> Public Property name As String
        ''' <summary>
        ''' String with the type of the attribute
        ''' </summary>
        ''' <returns></returns>
        <XmlAttribute> Public Property type As CDFDataTypes
        ''' <summary>
        ''' A number or string with the value of the attribute.
        ''' (如果是bytes数组, 则应该编码为base64字符串之后赋值到这个属性, 
        ''' 并且类型应该设置为<see cref="CDFDataTypes.NC_CHAR"/>, 因为在
        ''' 属性这里不接受数组类型)
        ''' </summary>
        ''' <returns></returns>
        <XmlText>
        Public Property value As String

        ''' <summary>
        ''' Creates an empty attribute; this parameterless constructor is required
        ''' by the XML serializer.
        ''' </summary>
        Sub New()
        End Sub

        ''' <summary>
        ''' Creates an attribute with an explicit <see cref="CDFDataTypes"/> value
        ''' type. The value is kept as a literal string and is parsed back on
        ''' demand by <see cref="getObjectValue"/>.
        ''' </summary>
        ''' <param name="name">Name of the attribute.</param>
        ''' <param name="value">Literal text of the attribute value.</param>
        ''' <param name="type">CDF data type of the value.</param>
        Sub New(name$, value$, type As CDFDataTypes)
            Me.name = name
            Me.value = value
            Me.type = type
        End Sub

        ''' <summary>
        ''' Creates a text attribute of type <see cref="CDFDataTypes.NC_CHAR"/>.
        ''' </summary>
        ''' <param name="name">Name of the attribute.</param>
        ''' <param name="chars">Text value of the attribute.</param>
        Sub New(name As String, chars As String)
            Call Me.New(name, chars, type:=CDFDataTypes.NC_CHAR)
        End Sub

        ''' <summary>
        ''' Parses <see cref="value"/> into a CLR object according to
        ''' <see cref="type"/>: numbers are converted into their own numeric type,
        ''' text stays a <see cref="String"/> and <see cref="CDFDataTypes.BOOLEAN"/>
        ''' becomes a <see cref="Boolean"/>.
        ''' </summary>
        ''' <returns>The typed attribute value.</returns>
        ''' <exception cref="NotSupportedException">
        ''' Thrown when <see cref="type"/> has no numeric or text representation.
        ''' </exception>
        Public Function getObjectValue() As Object
            Select Case type
                Case CDFDataTypes.NC_BYTE, CDFDataTypes.NC_UBYTE : Return Byte.Parse(value)
                Case CDFDataTypes.NC_CHAR, CDFDataTypes.NC_STRING : Return value
                Case CDFDataTypes.NC_DOUBLE : Return Double.Parse(value)
                Case CDFDataTypes.NC_FLOAT : Return Single.Parse(value)
                Case CDFDataTypes.NC_INT : Return Integer.Parse(value)
                Case CDFDataTypes.NC_SHORT : Return Short.Parse(value)
                Case CDFDataTypes.NC_USHORT : Return UShort.Parse(value)
                Case CDFDataTypes.NC_INT64 : Return Long.Parse(value)
                Case CDFDataTypes.NC_UINT : Return UInteger.Parse(value)
                Case CDFDataTypes.NC_UINT64 : Return ULong.Parse(value)
                Case CDFDataTypes.BOOLEAN

                    If value.IsPattern("\d+") Then
                        Return Long.Parse(value) <> 0
                    Else
                        Return value.ParseBoolean
                    End If

                Case Else
                    Throw New NotSupportedException
            End Select
        End Function

        ''' <summary>
        ''' Encodes the attribute value as big-endian bytes, ready to be written
        ''' into the attribute section of a CDF file.
        ''' </summary>
        ''' <param name="base64Bytes">
        ''' Only for <see cref="CDFDataTypes.NC_CHAR"/> values: when true the value
        ''' is decoded as a base64 string, otherwise it is encoded as UTF-8 text.
        ''' </param>
        ''' <returns>The binary representation of the attribute value.</returns>
        ''' <exception cref="NotSupportedException">
        ''' Thrown when <see cref="type"/> cannot be encoded as bytes.
        ''' </exception>
        Public Function getBytes(Optional base64Bytes As Boolean = False) As Byte()
            Select Case type
                Case CDFDataTypes.NC_BYTE, CDFDataTypes.NC_UBYTE : Return {Byte.Parse(value)}
                Case CDFDataTypes.NC_CHAR
                    If base64Bytes Then
                        Return value.Base64RawBytes
                    Else
                        Return UTF8WithoutBOM.GetBytes(value)
                    End If
                Case CDFDataTypes.NC_STRING
                    Return UTF8WithoutBOM.GetBytes(value)
                Case CDFDataTypes.NC_DOUBLE : Return BitConverter.GetBytes(Double.Parse(value))
                Case CDFDataTypes.NC_FLOAT : Return BitConverter.GetBytes(Single.Parse(value))
                Case CDFDataTypes.NC_INT : Return BitConverter.GetBytes(Integer.Parse(value))
                Case CDFDataTypes.NC_SHORT : Return BitConverter.GetBytes(Short.Parse(value))
                Case CDFDataTypes.NC_USHORT : Return BitConverter.GetBytes(UShort.Parse(value))
                Case CDFDataTypes.NC_INT64 : Return BitConverter.GetBytes(Long.Parse(value))
                Case CDFDataTypes.NC_UINT : Return BitConverter.GetBytes(UInteger.Parse(value))
                Case CDFDataTypes.NC_UINT64 : Return BitConverter.GetBytes(ULong.Parse(value))

                Case Else
                    Throw New NotSupportedException
            End Select
        End Function

        ''' <summary>
        ''' Returns a CDL-like ``Dim name As type = value`` description of the
        ''' attribute.
        ''' </summary>
        ''' <returns>The attribute name, type and value.</returns>
        Public Overrides Function ToString() As String
            Return $"Dim {name} As {type.Description} = {value}"
        End Function
    End Class

End Namespace
