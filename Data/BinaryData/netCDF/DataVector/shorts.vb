#Region "Microsoft.VisualBasic::a4bfc25b75f9353947564a7550f6125f, Data\BinaryData\netCDF\DataVector\shorts.vb"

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

'   Total Lines: 44
'    Code Lines: 34 (77.27%)
' Comment Lines: 0 (0.00%)
'    - Xml Docs: 0.00%
' 
'   Blank Lines: 10 (22.73%)
'     File Size: 1.56 KB


'     Class shorts
' 
'         Properties: cdfDataType
' 
'         Function: ToFactors, ToFloat, ToInteger, ToLong, ToNumeric
' 
' 
' /********************************************************************************/

#End Region

Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data

Namespace DataVector

    ''' <summary>
    ''' Value vector for the CDF type <see cref="CDFDataTypes.NC_SHORT"/>: an
    ''' array of16-bit signed integers.
    ''' </summary>
    Public Class shorts : Inherits CDFData(Of Short)

        ''' <summary>
        ''' The CDF type code of this vector, always <see cref="CDFDataTypes.NC_SHORT"/>.
        ''' </summary>
        ''' <returns>The NC_SHORT type tag.</returns>
        Public Overrides ReadOnly Property cdfDataType As CDFDataTypes
            Get
                Return CDFDataTypes.NC_SHORT
            End Get
        End Property

        ''' <summary>
        ''' Converts every element of this vector into a <see cref="Double"/> value.
        ''' </summary>
        ''' <returns>The vector as a double array.</returns>
        Public Overrides Function ToNumeric() As Double()
            Return (From i In buffer Select CDbl(i)).ToArray
        End Function

        ''' <summary>
        ''' Converts every element of this vector into a <see cref="Single"/> value.
        ''' </summary>
        ''' <returns>The vector as a single precision array.</returns>
        Public Overrides Function ToFloat() As Single()
            Return (From i In buffer Select CSng(i)).ToArray
        End Function

        ''' <summary>
        ''' Converts every element of this vector into its text representation.
        ''' </summary>
        ''' <returns>The vector as a string array.</returns>
        Public Overrides Function ToFactors() As String()
            Return (From i In buffer Select CStr(i)).ToArray
        End Function

        ''' <summary>
        ''' Converts every element of this vector into an <see cref="Integer"/> value.
        ''' </summary>
        ''' <returns>The vector as an integer array.</returns>
        Public Overrides Function ToInteger() As Integer()
            Return (From i In buffer Select CInt(i)).ToArray
        End Function

        ''' <summary>
        ''' Converts every element of this vector into a <see cref="Long"/> value.
        ''' </summary>
        ''' <returns>The vector as a long integer array.</returns>
        Public Overrides Function ToLong() As Long()
            Return (From i In buffer Select CLng(i)).ToArray
        End Function

        ''' <summary>
        ''' Wraps the given short integer array into a shorts vector without
        ''' copying it.
        ''' </summary>
        ''' <param name="data">The source array.</param>
        ''' <returns>A vector which shares the given array.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Widening Operator CType(data As Short()) As shorts
            Return New shorts With {.buffer = data}
        End Operator

        ''' <summary>
        ''' Widens every element of the given vector into a single precision array.
        ''' </summary>
        ''' <param name="shorts">The vector to convert, may be Nothing.</param>
        ''' <returns>The converted values, or Nothing when the vector is Nothing.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Narrowing Operator CType(shorts As shorts) As Single()
            Return If(shorts Is Nothing, Nothing, shorts.ToFloat)
        End Operator
    End Class
End Namespace
