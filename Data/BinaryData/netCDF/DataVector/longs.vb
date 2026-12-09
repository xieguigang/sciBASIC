#Region "Microsoft.VisualBasic::ecb9f009a7093f9d7a9d071928f285b8, Data\BinaryData\netCDF\DataVector\longs.vb"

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
    '    Code Lines: 41 (75.93%)
    ' Comment Lines: 0 (0.00%)
    '    - Xml Docs: 0.00%
    ' 
    '   Blank Lines: 13 (24.07%)
    '     File Size: 1.73 KB


    '     Class longs
    ' 
    '         Properties: cdfDataType
    ' 
    '         Constructor: (+4 Overloads) Sub New
    '         Function: ToFactors, ToFloat, ToInteger, ToLong, ToNumeric
    ' 
    ' 
    ' /********************************************************************************/

#End Region

Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data

Namespace DataVector

    ''' <summary>
	''' Value vector for the CDF type <see cref="CDFDataTypes.NC_INT64"/>: an array
	''' of64-bit signed integers. It is also the storage vector of the extended
	''' unsigned types, whose values are widened into a <see cref="Long"/>.
	''' </summary>
	Public Class longs : Inherits CDFData(Of Long)

        ''' <summary>
		''' The CDF type code of this vector, always <see cref="CDFDataTypes.NC_INT64"/>.
		''' </summary>
		''' <returns>The NC_INT64 type tag.</returns>
		Public Overrides ReadOnly Property cdfDataType As CDFDataTypes
            Get
                Return CDFDataTypes.NC_INT64
            End Get
        End Property

        ''' <summary>
		''' Creates an empty long integer vector.
		''' </summary>
		Sub New()
        End Sub

        ''' <summary>
		''' Creates a long integer vector which copies all values of the given sequence.
		''' </summary>
		''' <param name="i64">The64-bit values which become the vector buffer.</param>
		Sub New(i64 As IEnumerable(Of Long))
            buffer = i64.ToArray
        End Sub

        ''' <summary>
		''' Creates a long integer vector from unsigned32-bit values, which are
		''' widened into <see cref="Long"/>.
		''' </summary>
		''' <param name="iu32">The unsigned values to convert.</param>
		Sub New(iu32 As IEnumerable(Of UInteger))
            Call Me.New(From i As UInteger In iu32 Select CLng(i))
        End Sub

        ''' <summary>
		''' Creates a long integer vector from32-bit values, which are widened into
		''' <see cref="Long"/>.
		''' </summary>
		''' <param name="i32">The32-bit values to convert.</param>
		Sub New(i32 As IEnumerable(Of Integer))
            Call Me.New(From i As Integer In i32 Select CLng(i))
        End Sub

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
		''' Narrows every element of this vector into an <see cref="Integer"/> value.
		''' </summary>
		''' <returns>The vector as an integer array.</returns>
		Public Overrides Function ToInteger() As Integer()
            Return (From i In buffer Select CInt(i)).ToArray
        End Function

        ''' <summary>
		''' Returns the elements of this vector as a long integer array.
		''' </summary>
		''' <returns>The vector as a long integer array.</returns>
		Public Overrides Function ToLong() As Long()
            Return (From i In buffer Select CLng(i)).ToArray
        End Function

        ''' <summary>
        ''' Wraps the given long integer array into a longs vector without copying it.
        ''' </summary>
        ''' <param name="data">The source array.</param>
        ''' <returns>A vector which shares the given array.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Widening Operator CType(data As Long()) As longs
            Return New longs With {.buffer = data}
        End Operator
    End Class
End Namespace
