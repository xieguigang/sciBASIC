Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.Jax.Api
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops
Imports std = System.Math

Namespace Tests

    Public Module VMapTests

        Public Sub Run()
            Call Console.WriteLine("== JAX vmap")

            Call TestRowReduce()
            Call TestBroadcastArgument()
            Call TestPytree()
            Call TestVMapGrad()
        End Sub

        Private Sub TestRowReduce()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0, 5.0, 6.0}, {3, 2})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(args(0), Nothing, keepdims:=False)
                                  End Function

            Dim result = DirectCast(Jax.VMap(f).Invoke({x}), JaxArray)

            Call CheckArray("row reduce", {3.0, 7.0, 11.0}, result, 1.0E-10)
        End Sub

        Private Sub TestBroadcastArgument()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0, 5.0, 6.0}, {3, 2})
            Dim w As JaxArray = Jax.Array({2.0, 3.0}, {2})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(Ops.Multiply(args(0), args(1)), Nothing, keepdims:=False)
                                  End Function

            Dim result = DirectCast(Jax.VMap(f, {0, Nothing}).Invoke({x, w}), JaxArray)

            Call CheckArray("broadcast weight", {8.0, 18.0, 28.0}, result, 1.0E-10)
        End Sub

        Private Sub TestPytree()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0}, {2, 2})
            Dim bias As JaxArray = Jax.Array({10.0, 20.0}, {2})
            Dim tree As New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
                {"x", x},
                {"bias", bias}
            }

            Dim f As JaxFunction = Function(args As Object())
                                      Dim input = DirectCast(args(0), Dictionary(Of String, Object))
                                      Dim value = Ops.Add(input("x"), input("bias"))
                                      Return Ops.ReduceSum(value, Nothing, keepdims:=False)
                                  End Function

            Dim result = DirectCast(Jax.VMap(f, {New Object() {Nothing, 0}}).Invoke({tree}), JaxArray)

            Call CheckArray("pytree vmap", {33.0, 37.0}, result, 1.0E-10)
        End Sub

        Private Sub TestVMapGrad()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0, 5.0, 6.0}, {3, 2})
            Dim w As JaxArray = Jax.Array({2.0, 3.0}, {2})

            Dim loss As JaxFunction = Function(args As Object())
                                          Dim value = Ops.ReduceSum(Ops.Multiply(args(0), args(1)), Nothing, keepdims:=False)
                                          Return value
                                      End Function

            Dim perSampleGradient As JaxFunction = Jax.VMap(Jax.Grad(loss, 0), {0, Nothing})
            Dim result = DirectCast(perSampleGradient.Invoke({x, w}), JaxArray)

            ' 每个样本对 x 的梯度是 w，因此堆叠后每行都是 [2, 3]
            Call CheckArray("vmap(grad)", {2.0, 3.0, 2.0, 3.0, 2.0, 3.0}, result, 1.0E-10)
        End Sub

        Private Sub CheckArray(name As String, expected As Double(), actual As JaxArray, tolerance As Double)
            Dim values As Double() = actual.AsDoubleArray()
            Dim maxError As Double = 0.0

            If values.Length <> expected.Length Then
                Call DebugAudit.Test(False, $"{name}: 元素数量不一致 {values.Length} != {expected.Length}")
                Return
            End If

            For i As Integer = 0 To values.Length - 1
                maxError = std.Max(maxError, std.Abs(values(i) - expected(i)))
            Next

            Call DebugAudit.Test(maxError <= tolerance, $"{name}: 最大误差 {maxError:E3}")
            Call DebugAudit.Mark($"[vmap] {name}", $"{maxError:E3}")
        End Sub

    End Module

End Namespace
