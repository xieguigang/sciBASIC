#Region "Microsoft.VisualBasic::9b8de9195d0425611e18af75a16a5ede, Data\BinaryData\netCDF\DataVector\CDFData.vb"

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

    '   Total Lines: 127
    '    Code Lines: 97 (76.38%)
    ' Comment Lines: 12 (9.45%)
    '    - Xml Docs: 75.00%
    ' 
    '   Blank Lines: 18 (14.17%)
    '     File Size: 5.82 KB


    '     Class CDFData
    ' 
    '         Properties: genericValue, ICDFDataVector_length
    ' 
    '         Function: GetBuffer, ToString
    ' 
    ' 
    ' /********************************************************************************/

#End Region

Imports System.Text
Imports Microsoft.VisualBasic.ComponentModel.Ranges.Model
Imports Microsoft.VisualBasic.DataStorage.netCDF.Components
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data
Imports Microsoft.VisualBasic.Language
Imports Microsoft.VisualBasic.Language.Vectorization
Imports Microsoft.VisualBasic.Linq
Imports Microsoft.VisualBasic.Net.Http
Imports Microsoft.VisualBasic.Scripting.Runtime

Namespace DataVector

    ''' <summary>
    '''  存储在CDF文件之中的数据的统一接口模块
    ''' </summary>
    Public MustInherit Class CDFData(Of T) : Inherits Vector(Of T)
        Implements ICDFDataVector
        Implements ICTypeVector

        ''' <summary>
		''' CDF data type of this vector, which is supplied by every concrete
		''' implementation and decides how the values are stored in the file.
		''' </summary>
		''' <returns>The CDF type tag of the vector elements.</returns>
		Public MustOverride ReadOnly Property cdfDataType As CDFDataTypes Implements ICDFDataVector.cdfDataType

        ''' <summary>
		''' The strongly typed CLR array which backs this vector; the concrete
		''' implementation exposes its internal buffer through this property.
		''' </summary>
		''' <returns>The raw data array of the vector.</returns>
		Public ReadOnly Property genericValue As Array Implements ICDFDataVector.genericValue
            Get
                Return buffer
            End Get
        End Property

        ''' <summary>
		''' Explicit implementation of the interface member, which returns the
		''' number of elements inside the backing buffer.
		''' </summary>
		''' <returns>The element count of the vector.</returns>
		Private ReadOnly Property ICDFDataVector_length As Integer Implements ICDFDataVector.length
            Get
                Return buffer.Length
            End Get
        End Property

        ''' <summary>
		''' Gets or sets one element of this vector by its position.
		''' </summary>
		''' <param name="i">Zero based index of the element.</param>
		''' <returns>The element at the given index.</returns>
		Default Public Overloads Property Item(i As Integer) As T
            Get
                Return buffer(i)
            End Get
            Set(value As T)
                buffer(i) = value
            End Set
        End Property

        ''' <summary>
		''' Gets or sets one element of this vector by its position, using the
		''' <see cref="i32"/> index wrapper of the language runtime.
		''' </summary>
		''' <param name="i">Zero based index of the element.</param>
		''' <returns>The element at the given index.</returns>
		Default Public Overloads Property Item(i As i32) As T
            Get
                Return buffer(i)
            End Get
            Set(value As T)
                buffer(i) = value
            End Set
        End Property

        ''' <summary>
        ''' get vector parts by range
        ''' </summary>
        ''' <param name="rangeMin">the start index</param>
        ''' <param name="rangeMax">the ends index</param>
        ''' <returns></returns>
        Default Public Overloads ReadOnly Property Item(rangeMin As Integer, rangeMax As Integer) As T()
            Get
                Dim size As Integer = rangeMax - rangeMin
                Dim vec As T() = New T(size - 1) {}

                Call System.Array.ConstrainedCopy(buffer, rangeMin, vec, Scan0, size)

                Return vec
            End Get
        End Property

        ''' <summary>
		''' Builds a short display summary of the vector: the CDF type code, the
		''' value range for numeric data, the truncated value list and the length.
		''' </summary>
		''' <returns>A one line description of the vector content.</returns>
		Public Overrides Function ToString() As String
            Dim stringify$
            Dim range As DoubleRange = Nothing
            Dim rangeStr$

            Select Case cdfDataType
                Case CDFDataTypes.NC_BYTE : stringify = DirectCast(genericValue, Byte()).ToBase64String
                Case CDFDataTypes.NC_CHAR : stringify = DirectCast(genericValue, Char()).CharString
                Case CDFDataTypes.NC_DOUBLE : stringify = DirectCast(genericValue, Double()).Select(Function(d) d.ToString("G3")).JoinBy(",")
                Case CDFDataTypes.NC_FLOAT : stringify = DirectCast(genericValue, Single()).Select(Function(d) d.ToString("G3")).JoinBy(",")
                Case CDFDataTypes.NC_INT : stringify = DirectCast(genericValue, Integer()).JoinBy(",")
                Case CDFDataTypes.NC_SHORT : stringify = DirectCast(genericValue, Short()).JoinBy(",")
                Case CDFDataTypes.NC_INT64 : stringify = DirectCast(genericValue, Long()).JoinBy(",")
                Case CDFDataTypes.BOOLEAN : stringify = DirectCast(genericValue, Boolean()).Select(Function(b) If(b, 1, 0)).JoinBy(",")
                Case Else
                    Return "invalid!"
            End Select

            Select Case cdfDataType
                Case CDFDataTypes.NC_BYTE : range = DirectCast(genericValue, Byte()).Select(Function(b) CDbl(b)).ToArray
                Case CDFDataTypes.NC_DOUBLE : range = DirectCast(genericValue, Double()).ToArray
                Case CDFDataTypes.NC_FLOAT : range = DirectCast(genericValue, Single()).Select(Function(d) CDbl(d)).ToArray
                Case CDFDataTypes.NC_INT : range = DirectCast(genericValue, Integer()).Select(Function(i) CDbl(i)).ToArray
                Case CDFDataTypes.NC_SHORT : range = DirectCast(genericValue, Short()).Select(Function(s) CDbl(s)).ToArray
                Case CDFDataTypes.NC_INT64 : range = DirectCast(genericValue, Long()).Select(Function(l) CDbl(l)).ToArray
                Case Else
                    ' do nothing
            End Select

            If Not range Is Nothing Then
                rangeStr = $"; min:{range.Min}, max:{range.Max}"
            Else
                rangeStr = $""
            End If
            If (stringify.Length > 50) Then
                stringify = stringify.Substring(0, 50)
            End If
            If (cdfDataType <> CDFDataTypes.undefined) Then
                stringify &= $" (length: ${Me.Length})"
            End If

            Return $"[{cdfDataType}{range}] {stringify}"
        End Function

        
            ''' <summary>
		''' Converts the whole vector into the big-endian byte block which is
		''' written into the data section of a CDF file.
		''' </summary>
		''' <param name="encoding">Text encoding used for char and string data.</param>
		''' <returns>The binary block of this vector.</returns>
		Public Function GetBuffer(encoding As Encoding) As Byte() Implements ICDFDataVector.GetBuffer
		' Delegate to the shared big-endian conversion so every CDF type
            ' (including the extended unsigned / 64-bit types) is supported.
            Return Utils.ToBigEndianBytes(Me.genericValue, Me.cdfDataType, encoding)
        End Function

        ''' <summary>
		''' Converts the elements of this vector into double precision values.
		''' </summary>
		''' <returns>The vector as a double array.</returns>
		Public MustOverride Function ToNumeric() As Double() Implements ICTypeVector.ToNumeric
        ''' <summary>
		''' Converts the elements of this vector into single precision values.
		''' </summary>
		''' <returns>The vector as a single precision array.</returns>
		Public MustOverride Function ToFloat() As Single() Implements ICTypeVector.ToFloat
        ''' <summary>
		''' Converts the elements of this vector into their text representation.
		''' </summary>
		''' <returns>The vector as a string array.</returns>
		Public MustOverride Function ToFactors() As String() Implements ICTypeVector.ToFactors
        ''' <summary>
		''' Converts the elements of this vector into32-bit integer values.
		''' </summary>
		''' <returns>The vector as an integer array.</returns>
		Public MustOverride Function ToInteger() As Integer() Implements ICTypeVector.ToInteger
        ''' <summary>
		''' Converts the elements of this vector into64-bit integer values.
		''' </summary>
		''' <returns>The vector as a long integer array.</returns>
		Public MustOverride Function ToLong() As Long() Implements ICTypeVector.ToLong

    End Class
End Namespace
