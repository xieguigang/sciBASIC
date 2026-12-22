' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  core/Shape.vb
' /********************************************************************************/

Imports std = System.Math

Namespace Jax.Core

    ''' <summary>
    ''' JAX 形状工具。所有元素总数检查都在进入 Tensor 之前完成。
    ''' </summary>
    Public Module ShapeUtil

        Public Function SizeOf(shape As Integer()) As Integer
            If shape Is Nothing Then
                Return 1
            End If

            Dim total As Long = 1

            For Each size As Integer In shape
                If size < 0 Then
                    Throw New ArgumentException($"形状中存在负数维度：{size}", NameOf(shape))
                End If

                total *= size

                If total > Integer.MaxValue Then
                    Throw New NotSupportedException(
                        $"形状 [{String.Join(", ", shape)}] 共 {total} 个元素，超过 32 位数组容量上限 {Integer.MaxValue}")
                End If
            Next

            Return CInt(total)
        End Function

        Public Function StridesOf(shape As Integer()) As Integer()
            If shape Is Nothing OrElse shape.Length = 0 Then
                Return New Integer() {}
            End If

            Dim strides(shape.Length - 1) As Integer
            Dim distance As Integer = 1

            For d As Integer = shape.Length - 1 To 0 Step -1
                strides(d) = distance
                distance *= shape(d)
            Next

            Return strides
        End Function

        Public Function NormalizeAxis(axis As Integer, rank As Integer) As Integer
            If axis < 0 Then
                axis += rank
            End If

            If axis < 0 OrElse axis >= rank Then
                Throw New ArgumentOutOfRangeException(NameOf(axis),
                    $"轴 {axis} 超出秩 {rank} 的范围")
            End If

            Return axis
        End Function

        Public Function BroadcastShape(a As Integer(), b As Integer()) As Integer()
            Dim rank As Integer = std.Max(a.Length, b.Length)
            Dim result(rank - 1) As Integer

            For i As Integer = 0 To rank - 1
                Dim da As Integer = AxisAt(a, i, rank)
                Dim db As Integer = AxisAt(b, i, rank)

                If da <> db AndAlso da <> 1 AndAlso db <> 1 Then
                    Throw New ArgumentException(
                        $"张量形状 [{ShapeText(a)}] 与 [{ShapeText(b)}] 无法广播")
                End If

                result(i) = std.Max(da, db)
            Next

            Return result
        End Function

        Private Function AxisAt(shape As Integer(), index As Integer, rank As Integer) As Integer
            Dim offset As Integer = rank - shape.Length

            If index < offset Then
                Return 1
            End If

            Return shape(index - offset)
        End Function

        Public Function ShapeText(shape As Integer()) As String
            If shape Is Nothing OrElse shape.Length = 0 Then
                Return "scalar"
            End If

            Return String.Join(", ", shape)
        End Function

    End Module

End Namespace
