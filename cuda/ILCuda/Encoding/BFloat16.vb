' ---------------------------------------------------------------------------
'  Encoding/BFloat16.vb
'
'  16 位浮点表示：BFloat16 与 IEEE 754 binary16（Float16）。
'
'  两者都以 16 位原始位模式存储（2 字节），可直接放进 DeviceBuffer(Of T)
'  作为 GPU 核的 16 位缓冲区；FromSingle / ToSingle 与 Kernels\ai_accel.cu
'  中的转换保持相同的 round-to-nearest-even 规则（支持次正规数、Inf 与 NaN）。
' ---------------------------------------------------------------------------

Imports System.Runtime.InteropServices

Namespace Precision

    ''' <summary>
    ''' brain floating point（1 符号位 + 8 指数位 + 7 尾数位），高 16 位与
    ''' IEEE 754 float32 相同，适合 GPU Tensor Core 与权重压缩。
    ''' </summary>
    <StructLayout(LayoutKind.Sequential)>
    Public Structure BFloat16 : Implements IEquatable(Of BFloat16)

        ''' <summary>16 位原始位模式</summary>
        Public Raw As UShort

        ''' <summary>由单精度浮点按 round-to-nearest-even 舍入为 bf16</summary>
        Public Shared Function FromSingle(value As Single) As BFloat16
            Dim bits As UInteger = BitConverter.SingleToUInt32Bits(value)
            Dim lsb As UInteger = (bits >> 16) And 1UI

            bits += &H7FFFUI + lsb

            Dim result As BFloat16
            result.Raw = CUShort(bits >> 16)
            Return result
        End Function

        ''' <summary>由双精度浮点转换（先窄化为单精度）</summary>
        Public Shared Function FromDouble(value As Double) As BFloat16
            Return FromSingle(CSng(value))
        End Function

        ''' <summary>由原始位模式构造</summary>
        Public Shared Function FromBits(raw As UShort) As BFloat16
            Dim result As BFloat16
            result.Raw = raw
            Return result
        End Function

        ''' <summary>转换为单精度浮点</summary>
        Public Function ToSingle() As Single
            Return BitConverter.UInt32BitsToSingle(CUInt(Raw) << 16)
        End Function

        ''' <summary>转换为双精度浮点</summary>
        Public Function ToDouble() As Double
            Return CDbl(ToSingle())
        End Function

        ''' <summary>是否为 NaN</summary>
        Public ReadOnly Property IsNaN As Boolean
            Get
                Return (Raw And &H7FFFUS) > &H7F80US
            End Get
        End Property

        ''' <summary>是否为无穷大</summary>
        Public ReadOnly Property IsInfinity As Boolean
            Get
                Return (Raw And &H7FFFUS) = &H7F80US
            End Get
        End Property

        Public Overloads Function Equals(other As BFloat16) As Boolean Implements IEquatable(Of BFloat16).Equals
            ' NaN 相等判断对位模式：只有完全相同位模式（含静默/符号）才视作相等
            If IsNaN AndAlso other.IsNaN Then Return Raw = other.Raw
            Return ToSingle() = other.ToSingle()
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            If TypeOf obj Is BFloat16 Then Return Equals(DirectCast(obj, BFloat16))
            Return False
        End Function

        Public Overrides Function GetHashCode() As Integer
            Return Raw.GetHashCode()
        End Function

        Public Overrides Function ToString() As String
            Return ToSingle().ToString("G7", Globalization.CultureInfo.InvariantCulture)
        End Function

        Public Shared Operator =(a As BFloat16, b As BFloat16) As Boolean
            Return a.Equals(b)
        End Operator

        Public Shared Operator <>(a As BFloat16, b As BFloat16) As Boolean
            Return Not a.Equals(b)
        End Operator

    End Structure

    ''' <summary>
    ''' IEEE 754 binary16（1 符号位 + 5 指数位 + 10 尾数位）。
    ''' </summary>
    <StructLayout(LayoutKind.Sequential)>
    Public Structure Float16 : Implements IEquatable(Of Float16)

        ''' <summary>16 位原始位模式</summary>
        Public Raw As UShort

        ''' <summary>由单精度浮点按 round-to-nearest-even 舍入为 fp16</summary>
        Public Shared Function FromSingle(value As Single) As Float16
            Dim bits As UInteger = BitConverter.SingleToUInt32Bits(value)
            Dim sign As UInteger = (bits >> 16) And &H8000UI
            Dim exp As UInteger = (bits >> 23) And &HFFUI
            Dim mant As UInteger = bits And &H7FFFFFUI
            Dim half As UInteger

            If exp = &HFFUI Then
                ' Inf / NaN
                If mant = 0UI Then
                    half = sign Or &H7C00UI
                Else
                    half = sign Or &H7E00UI Or ((mant >> 13) And &H3FFUI)
                End If
            Else
                Dim unbiased As Integer = CInt(exp) - 127

                If unbiased > 15 Then
                    half = sign Or &H7C00UI
                ElseIf unbiased >= -14 Then
                    ' 正规数
                    Dim m As UInteger = mant Or &H800000UI
                    Dim halfMant As UInteger = m >> 13
                    Dim roundBit As UInteger = (m >> 12) And 1UI
                    Dim sticky As UInteger = m And &HFFFUI

                    If roundBit = 1UI AndAlso (sticky <> 0UI OrElse (halfMant And 1UI) = 1UI) Then
                        halfMant += 1UI
                    End If

                    Dim halfExp As UInteger = CUInt(unbiased + 15)

                    If halfMant >= &H800UI Then
                        halfMant = 0UI
                        halfExp += 1UI
                    End If

                    If halfExp >= 31UI Then
                        half = sign Or &H7C00UI
                    Else
                        half = sign Or (halfExp << 10) Or (halfMant And &H3FFUI)
                    End If
                ElseIf unbiased >= -24 Then
                    ' 次正规数
                    Dim m As UInteger = mant Or &H800000UI
                    Dim shift As Integer = -unbiased - 1
                    Dim halfMant As UInteger = m >> shift
                    Dim roundBit As UInteger = (m >> (shift - 1)) And 1UI
                    Dim sticky As UInteger = m And ((1UI << (shift - 1)) - 1UI)

                    If roundBit = 1UI AndAlso (sticky <> 0UI OrElse (halfMant And 1UI) = 1UI) Then
                        halfMant += 1UI
                    End If

                    If halfMant >= &H400UI Then
                        ' 进位成最小正规数
                        half = sign Or &H0400UI
                    Else
                        half = sign Or (halfMant And &H3FFUI)
                    End If
                Else
                    ' 下溢为带符号的 0
                    half = sign
                End If
            End If

            Dim result As Float16
            result.Raw = CUShort(half)
            Return result
        End Function

        ''' <summary>由双精度浮点转换（先窄化为单精度）</summary>
        Public Shared Function FromDouble(value As Double) As Float16
            Return FromSingle(CSng(value))
        End Function

        ''' <summary>由原始位模式构造</summary>
        Public Shared Function FromBits(raw As UShort) As Float16
            Dim result As Float16
            result.Raw = raw
            Return result
        End Function

        ''' <summary>转换为单精度浮点</summary>
        Public Function ToSingle() As Single
            Dim sign As UInteger = (CUInt(Raw And &H8000US)) << 16
            Dim exp As UInteger = (CUInt(Raw) >> 10) And &H1FUI
            Dim mant As UInteger = CUInt(Raw) And &H3FFUI
            Dim bits As UInteger

            If exp = 31UI Then
                bits = sign Or &H7F800000UI Or (mant << 13)
            ElseIf exp = 0UI Then
                If mant = 0UI Then
                    bits = sign
                Else
                    Dim k As Integer = 0
                    Dim m As UInteger = mant

                    While (m And &H400UI) = 0UI
                        m <<= 1
                        k += 1
                    End While

                    Dim sExp As UInteger = CUInt(113 - k)
                    Dim sMant As UInteger = (m And &H3FFUI) << 13
                    bits = sign Or (sExp << 23) Or sMant
                End If
            Else
                bits = sign Or ((exp + 112UI) << 23) Or (mant << 13)
            End If

            Return BitConverter.UInt32BitsToSingle(bits)
        End Function

        ''' <summary>转换为双精度浮点</summary>
        Public Function ToDouble() As Double
            Return CDbl(ToSingle())
        End Function

        Public ReadOnly Property IsNaN As Boolean
            Get
                Return (Raw And &H7FFFUS) > &H7C00US
            End Get
        End Property

        Public ReadOnly Property IsInfinity As Boolean
            Get
                Return (Raw And &H7FFFUS) = &H7C00US
            End Get
        End Property

        Public Overloads Function Equals(other As Float16) As Boolean Implements IEquatable(Of Float16).Equals
            If IsNaN AndAlso other.IsNaN Then Return Raw = other.Raw
            Return ToSingle() = other.ToSingle()
        End Function

        Public Overrides Function Equals(obj As Object) As Boolean
            If TypeOf obj Is Float16 Then Return Equals(DirectCast(obj, Float16))
            Return False
        End Function

        Public Overrides Function GetHashCode() As Integer
            Return Raw.GetHashCode()
        End Function

        Public Overrides Function ToString() As String
            Return ToSingle().ToString("G7", Globalization.CultureInfo.InvariantCulture)
        End Function

        Public Shared Operator =(a As Float16, b As Float16) As Boolean
            Return a.Equals(b)
        End Operator

        Public Shared Operator <>(a As Float16, b As Float16) As Boolean
            Return Not a.Equals(b)
        End Operator

    End Structure

End Namespace
