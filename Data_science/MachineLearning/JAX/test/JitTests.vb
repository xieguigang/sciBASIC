Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.Jax.Api
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops
Imports std = System.Math

Namespace Tests

    Public Module JitTests

        Public Sub Run()
            Call Console.WriteLine("== JAX jit")

            Call TestCacheAndReuse()
            Call TestShapeRecompile()
            Call TestJitGrad()
        End Sub

        Private Sub TestCacheAndReuse()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0, 5.0, 6.0}, {3, 2})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(args(0), 1, keepdims:=False)
                                  End Function

            Dim compiled = Jax.JitCompiled(f)
            Dim eager = DirectCast(f.Invoke({x}), JaxArray)

            For i As Integer = 0 To 4
                Dim result = DirectCast(compiled.Invoke({x}), JaxArray)
                Call CheckArray($"jit reuse {i}", eager.AsDoubleArray(), result, 1.0E-10)
            Next

            Call DebugAudit.Test(compiled.CompileCount = 1,
                                 $"同签名应只编译一次，实际 {compiled.CompileCount}")
            Call DebugAudit.Test(compiled.CacheHitCount = 4,
                                 $"同签名应命中缓存 4 次，实际 {compiled.CacheHitCount}")
            Call DebugAudit.Mark("[jit] cache", $"{compiled.CompileCount}/{compiled.CacheHitCount}")
        End Sub

        Private Sub TestShapeRecompile()
            Dim a As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0}, {2, 2})
            Dim b As JaxArray = Jax.Array({1.0, 2.0, 3.0, 4.0, 5.0, 6.0}, {3, 2})

            Dim f As JaxFunction = Function(args As Object())
                                      Return Ops.ReduceSum(args(0), 1, keepdims:=False)
                                  End Function

            Dim compiled = Jax.JitCompiled(f)

            Call compiled.Invoke({a})
            Call compiled.Invoke({b})

            Call DebugAudit.Test(compiled.CompileCount = 2,
                                 $"shape 改变应重新编译，实际 {compiled.CompileCount}")
        End Sub

        Private Sub TestJitGrad()
            Dim x As JaxArray = Jax.Array({1.0, 2.0, 3.0}, {3, 1})

            Dim loss As JaxFunction = Function(args As Object())
                                          Dim squared = Ops.Power(args(0), 2.0)
                                          Return Ops.ReduceSum(squared, Nothing, keepdims:=False)
                                      End Function

            Dim jittedGrad As JaxFunction = Jax.Jit(Jax.Grad(loss))
            Dim gradient = DirectCast(jittedGrad.Invoke({x}), JaxArray)

            Call CheckArray("jit(grad)", {2.0, 4.0, 6.0}, gradient, 1.0E-10)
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
        End Sub

    End Module

End Namespace
