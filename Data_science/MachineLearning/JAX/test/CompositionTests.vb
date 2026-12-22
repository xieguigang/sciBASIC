Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.Jax.Api
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops
Imports std = System.Math

Namespace Tests

    Public Module CompositionTests

        Public Sub Run()
            Call Console.WriteLine("== JAX transform composition")

            Call TestJitVMapGrad()
            Call TestVMapJitGrad()
            Call TestPMap()
        End Sub

        Private Sub TestJitVMapGrad()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0, 5.0, 6.0}, {3, 2})
            Dim w As JaxArray = Jax.Array({2.0, 3.0}, {2})

            Dim loss As JaxFunction = Function(args As Object())
                                          Return Ops.ReduceSum(Ops.Multiply(args(0), args(1)), Nothing, keepdims:=False)
                                      End Function

            Dim composed As JaxFunction = Jax.Jit(Jax.VMap(Jax.Grad(loss, 0), {0, Nothing}))
            Dim result = DirectCast(composed.Invoke({x, w}), JaxArray)

            Call CheckArray("jit(vmap(grad))", {2.0, 3.0, 2.0, 3.0, 2.0, 3.0}, result, 1.0E-10)
        End Sub

        Private Sub TestVMapJitGrad()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0, 5.0, 6.0}, {3, 2})
            Dim w As JaxArray = Jax.Array({2.0, 3.0}, {2})

            Dim loss As JaxFunction = Function(args As Object())
                                          Return Ops.ReduceSum(Ops.Multiply(args(0), args(1)), Nothing, keepdims:=False)
                                      End Function

            Dim composed As JaxFunction = Jax.VMap(Jax.Jit(Jax.Grad(loss, 0)), {0, Nothing})
            Dim result = DirectCast(composed.Invoke({x, w}), JaxArray)

            Call CheckArray("vmap(jit(grad))", {2.0, 3.0, 2.0, 3.0, 2.0, 3.0}, result, 1.0E-10)
        End Sub

        Private Sub TestPMap()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0}, {2, 2})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(args(0), Nothing, keepdims:=False)
                                  End Function

            Dim result = DirectCast(Jax.PMap(f, {0}).Invoke({x}), JaxArray)

            Call CheckArray("pmap cpu", {3.0, 7.0}, result, 1.0E-10)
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
            Call DebugAudit.Mark($"[compose] {name}", $"{maxError:E3}")
        End Sub

    End Module

End Namespace
