#Region "Microsoft.VisualBasic::086a8183d3ce555bb7625c6a67d68b7b, Data\BinaryData\netCDF\DataVector\chars.vb"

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

'   Total Lines: 85
'    Code Lines: 55 (64.71%)
' Comment Lines: 14 (16.47%)
'    - Xml Docs: 100.00%
' 
'   Blank Lines: 16 (18.82%)
'     File Size: 3.10 KB


'     Class chars
' 
'         Properties: cdfDataType
' 
'         Constructor: (+3 Overloads) Sub New
'         Function: LoadJSON, ToFactors, ToFloat, ToInteger, ToLong
'                   ToNumeric
' 
' 
' /********************************************************************************/

#End Region

Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data
Imports Microsoft.VisualBasic.Serialization.JSON

Namespace DataVector

    ''' <summary>
    ''' A single string value is a char vector
    ''' </summary>
    Public Class chars : Inherits CDFData(Of Char)

        ''' <summary>
        ''' The CDF type code of this vector, always <see cref="CDFDataTypes.NC_CHAR"/>.
        ''' </summary>
        ''' <returns>The NC_CHAR type tag.</returns>
        Public Overrides ReadOnly Property cdfDataType As CDFDataTypes
            Get
                Return CDFDataTypes.NC_CHAR
            End Get
        End Property

        ''' <summary>
        ''' Creates a char vector from the characters of the given string.
        ''' </summary>
        ''' <param name="str">The text which becomes the vector buffer.</param>
        Sub New(str As String)
            buffer = str.ToArray
        End Sub

        ''' <summary>
        ''' Creates an empty char vector.
        ''' </summary>
        Sub New()
        End Sub

        ''' <summary>
        ''' This constructor function will convert the given string 
        ''' collection <paramref name="strs"/> into json string and 
        ''' then get the char vector data for save into cdf file.
        ''' </summary>
        ''' <param name="strs"></param>
        Sub New(strs As IEnumerable(Of String))
            buffer = strs.ToArray _
                .GetJson _
                .ToArray
        End Sub

        ''' <summary>
        ''' Parses every character of this vector as a <see cref="Double"/> number.
        ''' </summary>
        ''' <returns>The parsed numeric values.</returns>
        Public Overrides Function ToNumeric() As Double()
            Return (From i In buffer Select Double.Parse(i.ToString)).ToArray
        End Function

        ''' <summary>
        ''' Parses every character of this vector as a <see cref="Single"/> number.
        ''' </summary>
        ''' <returns>The parsed single precision values.</returns>
        Public Overrides Function ToFloat() As Single()
            Return (From i In buffer Select Single.Parse(i.ToString)).ToArray
        End Function

        ''' <summary>
        ''' Returns every character of this vector as a single character string.
        ''' </summary>
        ''' <returns>The characters as a string array.</returns>
        Public Overrides Function ToFactors() As String()
            Return (From i In buffer Select CStr(i)).ToArray
        End Function

        ''' <summary>
        ''' Parses every character of this vector as an <see cref="Integer"/> number.
        ''' </summary>
        ''' <returns>The parsed integer values.</returns>
        Public Overrides Function ToInteger() As Integer()
            Return (From i In buffer Select Integer.Parse(i.ToString)).ToArray
        End Function

        ''' <summary>
        ''' Parses every character of this vector as a <see cref="Long"/> number.
        ''' </summary>
        ''' <returns>The parsed long integer values.</returns>
        Public Overrides Function ToLong() As Long()
            Return (From i In buffer Select Long.Parse(i.ToString)).ToArray
        End Function

        ''' <summary>
        ''' treat the char data in this vector as the json string, and the load string vector from the json string
        ''' </summary>
        ''' <typeparam name="T"></typeparam>
        ''' <returns></returns>
        Public Function LoadJSON(Of T)(Optional strict As Boolean = True) As T
            Return New String(buffer).LoadJSON(Of T)(throwEx:=strict)
        End Function

        ''' <summary>
        ''' Creates a char vector from the characters of the given string.
        ''' </summary>
        ''' <param name="data">The source string.</param>
        ''' <returns>A char vector holding the string content.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Widening Operator CType(data As String) As chars
            Return New chars With {.buffer = data.ToArray}
        End Operator

        ''' <summary>
        ''' Wraps the given character array into a char vector without copying it.
        ''' </summary>
        ''' <param name="data">The source character array.</param>
        ''' <returns>A vector which shares the given array.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Widening Operator CType(data As Char()) As chars
            Return New chars With {.buffer = data}
        End Operator

        ''' <summary>
        ''' Gets the whole buffer of a char vector as one string.
        ''' </summary>
        ''' <param name="chars">The char vector to read.</param>
        ''' <returns>The string content of the vector.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Narrowing Operator CType(chars As chars) As String
            Return New String(chars.buffer)
        End Operator

        ''' <summary>
        ''' Serializes a string array into its JSON text and stores the JSON
        ''' characters as the buffer of the new vector.
        ''' </summary>
        ''' <param name="vec">The string array to store.</param>
        ''' <returns>A char vector holding the JSON text of the array.</returns>
        Public Overloads Shared Widening Operator CType(vec As String()) As chars
            Return New chars(vec)
        End Operator
    End Class
End Namespace
