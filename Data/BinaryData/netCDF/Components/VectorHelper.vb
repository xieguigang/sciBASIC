#Region "Microsoft.VisualBasic::9fcc6cde8dfa4588108ec227a29a31ed, Data\BinaryData\netCDF\Components\VectorHelper.vb"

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

'   Total Lines: 59
'    Code Lines: 53 (89.83%)
' Comment Lines: 0 (0.00%)
'    - Xml Docs: 0.00%
' 
'   Blank Lines: 6 (10.17%)
'     File Size: 2.58 KB


'     Module VectorHelper
' 
'         Function: FromAny, vectorAuto
' 
' 
' /********************************************************************************/

#End Region

Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.DataStorage.netCDF.Data
Imports Microsoft.VisualBasic.DataStorage.netCDF.DataVector
Imports Microsoft.VisualBasic.Linq
Imports Microsoft.VisualBasic.Scripting.Runtime

Namespace Components

    ''' <summary>
    ''' Factory helpers which wrap a raw CLR array into the
    ''' <see cref="ICDFDataVector"/> implementation which matches its
    ''' <see cref="CDFDataTypes"/> data type.
    ''' </summary>
    <HideModuleName>
    Public Module VectorHelper

        ''' <summary>
        ''' Wraps the raw array <paramref name="data"/> into the CDF data vector
        ''' implementation which matches <paramref name="type"/>.
        ''' </summary>
        ''' <param name="data">The raw data which was read from the file.</param>
        ''' <param name="type">CDF data type of the variable.</param>
        ''' <returns>The strongly typed data vector.</returns>
        ''' <exception cref="NotImplementedException">
        ''' Thrown when <paramref name="type"/> has no vector implementation.
        ''' </exception>
        Public Function FromAny(data As Array, type As CDFDataTypes) As ICDFDataVector
            Select Case type
                Case CDFDataTypes.NC_BYTE, CDFDataTypes.NC_UBYTE
                    Dim bytes As Byte()

                    If TypeOf data Is Byte() Then
                        bytes = data
                    ElseIf data.AsObjectEnumerator.All(Function(obj) TypeOf obj Is Byte()) Then
                        bytes = data.AsObjectEnumerator _
                            .Select(Function(obj)
                                        Return DirectCast(obj, Byte())(Scan0)
                                    End Function) _
                            .ToArray
                    Else
                        bytes = data.As(Of Byte).ToArray
                    End If

                    Return CType(bytes, bytes)
                Case CDFDataTypes.BOOLEAN
                    Return CType(data.vectorAuto(Of Boolean), flags)
                Case CDFDataTypes.NC_CHAR, CDFDataTypes.NC_STRING
                    Return CType(data.vectorAuto(Of Char), chars)
                Case CDFDataTypes.NC_DOUBLE
                    Return CType(data.vectorAuto(Of Double), doubles)
                Case CDFDataTypes.NC_FLOAT
                    Return CType(data.vectorAuto(Of Single), floats)
                Case CDFDataTypes.NC_INT, CDFDataTypes.NC_USHORT
                    Return CType(data.vectorAuto(Of Integer), integers)
                Case CDFDataTypes.NC_SHORT
                    Return CType(data.vectorAuto(Of Short), shorts)
                Case CDFDataTypes.NC_INT64, CDFDataTypes.NC_UINT, CDFDataTypes.NC_UINT64
                    Return CType(data.vectorAuto(Of Long), longs)
                Case Else
                    Throw New NotImplementedException(type.Description)
            End Select
        End Function

        ''' <summary>
        ''' Returns <paramref name="data"/> as a <typeparamref name="T"/> array
        ''' without copying, when the array already has the required element type.
        ''' </summary>
        ''' <typeparam name="T">Element type of the returned vector.</typeparam>
        ''' <param name="data">The source array.</param>
        ''' <returns>The data as a strongly typed vector.</returns>
        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        <Extension>
        Private Function vectorAuto(Of T)(data As Array) As T()
            If TypeOf data Is T() Then
                Return DirectCast(data, T())
            Else
                Return data.As(Of T).ToArray
            End If
        End Function
    End Module
End Namespace
