#Region "Microsoft.VisualBasic::81a5c2d22a24481ea46d0f46e0f319a9, Data\BinaryData\netCDF\DataVector\integers.vb"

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


    '     Class integers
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
	''' Value vector for the CDF type <see cref="CDFDataTypes.NC_INT"/>: an array
	''' of32-bit signed integers.
	''' </summary>
	Public Class integers : Inherits CDFData(Of Integer)

        ''' <summary>
		''' The CDF type code of this vector, always <see cref="CDFDataTypes.NC_INT"/>.
		''' </summary>
		''' <returns>The NC_INT type tag.</returns>
		Public Overrides ReadOnly Property cdfDataType As CDFDataTypes
            Get
                Return CDFDataTypes.NC_INT
            End Get
        End Property

        ''' <summary>
		''' Creates an empty integer vector.
		''' </summary>
		Sub New()
        End Sub

        ''' <summary>
		''' Creates an integer vector which copies all values of the given sequence.
		''' </summary>
		''' <param name="data">The values which become the vector buffer.</param>
		Sub New(data As IEnumerable(Of Integer))
            buffer = data.ToArray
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
		''' Returns the elements of this vector as an integer array.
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
        ''' Wraps the given integer array into an integers vector without copying it.
        ''' </summary>
        ''' <param name="data">The source array.</param>
        ''' <returns>A vector which shares the given array.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Widening Operator CType(data As Integer()) As integers
            Return New integers With {.buffer = data}
        End Operator
    End Class
End Namespace
