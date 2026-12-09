#Region "Microsoft.VisualBasic::5e25a414e198c4afe33956b543b9afe0, Data\BinaryData\netCDF\DataVector\bytes.vb"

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

    '   Total Lines: 39
    '    Code Lines: 30 (76.92%)
    ' Comment Lines: 0 (0.00%)
    '    - Xml Docs: 0.00%
    ' 
    '   Blank Lines: 9 (23.08%)
    '     File Size: 1.32 KB


    '     Class bytes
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
    ''' Value vector for the CDF type <see cref="CDFDataTypes.NC_BYTE"/>: an opaque
    ''' array of8-bit values, used for raw buffers and base64 encoded payloads.
    ''' </summary>
    Public Class bytes : Inherits CDFData(Of Byte)

        ''' <summary>
        ''' The CDF type code of this vector, always <see cref="CDFDataTypes.NC_BYTE"/>.
        ''' </summary>
        ''' <returns>The NC_BYTE type tag.</returns>
        Public Overrides ReadOnly Property cdfDataType As CDFDataTypes
            Get
                Return CDFDataTypes.NC_BYTE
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
        ''' Wraps the given byte array into a <see cref="bytes"/> vector; the array is
        ''' used as the backing buffer and is not copied.
        ''' </summary>
        ''' <param name="data">The source byte array.</param>
        ''' <returns>A vector which shares the given array.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Overloads Shared Widening Operator CType(data As Byte()) As bytes
            Return New bytes With {.buffer = data}
        End Operator
    End Class
End Namespace
