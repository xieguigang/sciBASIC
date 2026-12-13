Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.Jax.Api
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops
Imports Microsoft.VisualBasic.MachineLearning.Jax.Transform
Imports std = System.Math

Namespace Tests

    Public Module GradTests

        Public Sub Run()
            Call Console.WriteLine("== JAX autograd")

            Call TestSquare()
            Call TestMultipleArguments()
            Call TestMatMul()
            Call TestPytree()
            Call TestFloat32()
            Call TestVjp()
            Call TestJvp()
        End Sub

        Private Sub TestSquare()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0}, {2, 2})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(Ops.Power(args(0), 2.0), Nothing, keepdims:=False)
                                  End Function

            Dim gradient = DirectCast(Jax.Grad(f).Invoke({x}), JaxArray)
            Dim expected As Double() = {2.0, 4.0, 6.0, 8.0}

            Call CheckArray("square", expected, gradient, 1.0E-10)
        End Sub

        Private Sub TestMultipleArguments()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0}, {3})
            Dim y As JaxArray = Jax.Array({4.0, 5.0, 6.0}, {3})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(Ops.Multiply(args(0), args(1)), Nothing, keepdims:=False)
                                  End Function

            Dim gradients = DirectCast(Jax.Grad(f, 0, 1).Invoke({x, y}), Object())
            Dim gx = DirectCast(gradients(0), JaxArray)
            Dim gy = DirectCast(gradients(1), JaxArray)

            Call CheckArray("mul dx", {4.0, 5.0, 6.0}, gx, 1.0E-10)
            Call CheckArray("mul dy", {1.0, 2.0, 3.0}, gy, 1.0E-10)
        End Sub

        Private Sub TestMatMul()
            Dim a As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0, 5.0, 6.0}, {2, 3})
            Dim b As JaxArray = Jax.Array({7.0, 8.0, 9.0, 10.0, 11.0, 12.0}, {3, 2})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(Ops.MatMul(args(0), args(1)), Nothing, keepdims:=False)
                                  End Function

            Dim gradients = DirectCast(Jax.Grad(f, 0, 1).Invoke({a, b}), Object())
            Dim ga = DirectCast(gradients(0), JaxArray)
            Dim gb = DirectCast(gradients(1), JaxArray)

            Call CheckArray("matmul da", {15.0, 19.0, 23.0, 15.0, 19.0, 23.0}, ga, 1.0E-10)
            Call CheckArray("matmul db", {5.0, 5.0, 7.0, 7.0, 9.0, 9.0}, gb, 1.0E-10)
        End Sub

        Private Sub TestPytree()
            Dim x As JaxArray = Jax.Array({1.0, 2.0}, {2})
            Dim y As JaxArray = Jax.Array({3.0, 4.0}, {2})
            Dim tree As New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
                {"left", x},
                {"right", y}
            }

            Dim f As JaxFunction = Function(args As Object())
                                      Dim input = DirectCast(args(0), Dictionary(Of String, Object))
                                      Return Ops.ReduceSum(Ops.Multiply(input("left"), input("right")), Nothing, keepdims:=False)
                                  End Function

            Dim gradient = DirectCast(Jax.Grad(f).Invoke({tree}), Dictionary(Of String, Object))
            Dim gx = DirectCast(gradient("left"), JaxArray)
            Dim gy = DirectCast(gradient("right"), JaxArray)

            Call CheckArray("pytree dx", {3.0, 4.0}, gx, 1.0E-10)
            Call CheckArray("pytree dy", {1.0, 2.0}, gy, 1.0E-10)
        End Sub

        Private Sub TestFloat32()
            Dim x As JaxArray = Jax.Array(New Single() {1.0F, 2.0F, 3.0F}, {3}, DType.Float32)

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(Ops.Multiply(args(0), args(0)), Nothing, keepdims:=False)
                                  End Function

            Dim gradient = DirectCast(Jax.Grad(f).Invoke({x}), JaxArray)

            Call DebugAudit.Test(gradient.DType = DType.Float32, "float32 梯度应保持 float32")
            Call CheckArray("float32 square", {2.0, 4.0, 6.0}, gradient, 1.0E-5)
        End Sub

        Private Sub TestVjp()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0}, {3})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.Power(args(0), 2.0)
                                  End Function

            Dim result = DirectCast(Jax.Vjp(f).Invoke({x}), VjpResult)
            Dim cotangent As JaxArray = Jax.Array({1.0, 2.0, 3.0}, {3})
            Dim gradient = DirectCast(result.Vjp.Invoke(cotangent), JaxArray)

            Call CheckArray("vjp value", {1.0, 4.0, 9.0}, DirectCast(result.Value, JaxArray), 1.0E-10)
            Call CheckArray("vjp cotangent", {2.0, 8.0, 18.0}, gradient, 1.0E-10)
        End Sub

        Private Sub TestJvp()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0}, {3})
            Dim tangent As JaxArray = Jax.Array({1.0, 1.0, 1.0}, {3})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.Power(args(0), 2.0)
                                  End Function

            Dim result As JvpResult = Jax.Jvp(f, {x}, {tangent})

            Call CheckArray("jvp value", {1.0, 4.0, 9.0}, DirectCast(result.Value, JaxArray), 1.0E-10)
            Call CheckArray("jvp tangent", {2.0, 4.0, 6.0}, DirectCast(result.Tangents, JaxArray), 1.0E-10)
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
            Call DebugAudit.Mark($"[grad] {name}", $"{maxError:E3}")
        End Sub

    End Module

End Namespace
