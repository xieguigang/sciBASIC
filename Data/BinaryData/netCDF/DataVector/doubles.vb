#Region "Microsoft.VisualBasic::8eba80625d10d9d461ad17e972db165a, Data\BinaryData\netCDF\DataVector\doubles.vb"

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

    '   Total Lines: 46
    '    Code Lines: 35 (76.09%)
    ' Comment Lines: 0 (0.00%)
    '    - Xml Docs: 0.00%
    ' 
    '   Blank Lines: 11 (23.91%)
    '     File Size: 1.47 KB


    '     Class doubles
    ' 
    '         Properties: cdfDataType
    ' 
    '         Constructor: (+2 Overloads) Sub New
    '         Function: ToFactors, ToFloat, ToInteger, ToLong, ToNumeric
    ' 
    ' 
    ' /********************************************************************************/

#End Region

Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data

Namespace DataVector

    ''' <summary>
	''' Value vector for the CDF type <see cref="CDFDataTypes.NC_DOUBLE"/>: an array
	''' of IEEE double precision numbers.
	''' </summary>
	Public Class doubles : Inherits CDFData(Of Double)

        ''' <summary>
		''' The CDF type code of this vector, always <see cref="CDFDataTypes.NC_DOUBLE"/>.
		''' </summary>
		''' <returns>The NC_DOUBLE type tag.</returns>
		Public Overrides ReadOnly Property cdfDataType As CDFDataTypes
            Get
                Return CDFDataTypes.NC_DOUBLE
            End Get
        End Property

        ''' <summary>
		''' Creates an empty double precision vector.
		''' </summary>
		Sub New()
        End Sub

        ''' <summary>
		''' Creates a double precision vector which copies all values of the given
		''' sequence.
		''' </summary>
		''' <param name="f64">The values which become the vector buffer.</param>
		Sub New(f64 As IEnumerable(Of Double))
            buffer = f64.ToArray
        End Sub

        ''' <summary>
		''' Returns the elements of this vector as a double array.
		''' </summary>
		''' <returns>The vector as a double array.</returns>
		Public Overrides Function ToNumeric() As Double()
            Return (From i In buffer Select CDbl(i)).ToArray
        End Function

        ''' <summary>
		''' Narrows every element of this vector into a <see cref="Single"/> value.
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
		''' Converts every element of this vector into an <see cref="Integer"/> value;
		''' the fractional part is rounded by the VB conversion rules.
		''' </summary>
		''' <returns>The vector as an integer array.</returns>
		Public Overrides Function ToInteger() As Integer()
            Return (From i In buffer Select CInt(i)).ToArray
        End Function

        ''' <summary>
		''' Converts every element of this vector into a <see cref="Long"/> value;
		''' the fractional part is rounded by the VB conversion rules.
		''' </summary>
		''' <returns>The vector as a long integer array.</returns>
		Public Overrides Function ToLong() As Long()
            Return (From i In buffer Select CLng(i)).ToArray
        End Function

        ''' <summary>
        ''' Wraps the given double precision array into a doubles vector without
        ''' copying it.
        ''' </summary>
        ''' <param name="data">The source array.</param>
        ''' <returns>A vector which shares the given array.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Widening Operator CType(data As Double()) As doubles
            Return New doubles With {.buffer = data}
        End Operator
    End Class
End Namespace
