' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ops/Broadcast.vb
' /********************************************************************************/

Namespace Jax.Ops

    ''' <summary>
    ''' JAX 层广播工具。后端要求操作数同形，因此广播在这里显式物化。
    ''' </summary>
    Public Module Broadcast

        Public Function BroadcastTo(value As Core.JaxArray, shape As Integer()) As Core.JaxArray
            If value.Shape.SequenceEqual(shape) Then
                Return value
            End If

            Dim sourceShape As Integer() = value.Shape

            If shape.Length < sourceShape.Length Then
                Throw New ArgumentException(
                    $"无法把形状 [{Core.ShapeUtil.ShapeText(sourceShape)}] 广播到更低秩的 " &
                    $"[{Core.ShapeUtil.ShapeText(shape)}]")
            End If

            Dim total As Integer = Core.ShapeUtil.SizeOf(shape)
            Dim strides As Integer() = Core.ShapeUtil.StridesOf(sourceShape)
            Dim offset As Integer = shape.Length - sourceShape.Length
            Dim coords(shape.Length - 1) As Integer

            If value.DType = Core.DType.Float32 Then
                Dim source As Single() = value.AsSingleArray()
                Dim result(total - 1) As Single

                For i As Integer = 0 To total - 1
                    Dim rest As Integer = i

                    For d As Integer = shape.Length - 1 To 0 Step -1
                        coords(d) = rest Mod shape(d)
                        rest \= shape(d)
                    Next

                    Dim sourceIndex As Integer = 0

                    For d As Integer = 0 To sourceShape.Length - 1
                        Dim c As Integer = If(sourceShape(d) = 1, 0, coords(offset + d))
                        sourceIndex += c * strides(d)
                    Next

                    result(i) = source(sourceIndex)
                Next

                Return Core.JaxArray.Array(result, shape, Core.DType.Float32, value.DeviceId)
            Else
                Dim source As Double() = value.AsDoubleArray()
                Dim result(total - 1) As Double

                For i As Integer = 0 To total - 1
                    Dim rest As Integer = i

                    For d As Integer = shape.Length - 1 To 0 Step -1
                        coords(d) = rest Mod shape(d)
                        rest \= shape(d)
                    Next

                    Dim sourceIndex As Integer = 0

                    For d As Integer = 0 To sourceShape.Length - 1
                        Dim c As Integer = If(sourceShape(d) = 1, 0, coords(offset + d))
                        sourceIndex += c * strides(d)
                    Next

                    result(i) = source(sourceIndex)
                Next

                Return Core.JaxArray.Array(result, shape, Core.DType.Float64, value.DeviceId)
            End If
        End Function

        Public Function SumToShape(gradient As Core.JaxArray, shape As Integer()) As Core.JaxArray
            If gradient.Shape.SequenceEqual(shape) Then
                Return gradient
            End If

            Dim sourceShape As Integer() = gradient.Shape
            Dim rank As Integer = sourceShape.Length

            If shape.Length > rank Then
                Throw New ArgumentException(
                    $"无法把形状 [{Core.ShapeUtil.ShapeText(sourceShape)}] 的梯度归约到更高秩的 " &
                    $"[{Core.ShapeUtil.ShapeText(shape)}]")
            End If

            Dim total As Integer = Core.ShapeUtil.SizeOf(shape)
            Dim targetStrides As Integer() = Core.ShapeUtil.StridesOf(shape)
            Dim offset As Integer = rank - shape.Length
            Dim coords(rank - 1) As Integer

            If gradient.DType = Core.DType.Float32 Then
                Dim result(total - 1) As Single
                Dim source As Single() = gradient.AsSingleArray()

                For i As Integer = 0 To source.Length - 1
                    Dim rest As Integer = i

                    For d As Integer = rank - 1 To 0 Step -1
                        coords(d) = rest Mod sourceShape(d)
                        rest \= sourceShape(d)
                    Next

                    Dim targetIndex As Integer = 0

                    For d As Integer = 0 To shape.Length - 1
                        Dim c As Integer = If(shape(d) = 1, 0, coords(offset + d))
                        targetIndex += c * targetStrides(d)
                    Next

                    result(targetIndex) += source(i)
                Next

                Return Core.JaxArray.Array(result, shape, Core.DType.Float32, gradient.DeviceId)
            Else
                Dim result(total - 1) As Double
                Dim source As Double() = gradient.AsDoubleArray()

                For i As Integer = 0 To source.Length - 1
                    Dim rest As Integer = i

                    For d As Integer = rank - 1 To 0 Step -1
                        coords(d) = rest Mod sourceShape(d)
                        rest \= sourceShape(d)
                    Next

                    Dim targetIndex As Integer = 0

                    For d As Integer = 0 To shape.Length - 1
                        Dim c As Integer = If(shape(d) = 1, 0, coords(offset + d))
                        targetIndex += c * targetStrides(d)
                    Next

                    result(targetIndex) += source(i)
                Next

                Return Core.JaxArray.Array(result, shape, Core.DType.Float64, gradient.DeviceId)
            End If
        End Function

    End Module

End Namespace
