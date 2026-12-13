Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.Jax.Api
Imports Microsoft.VisualBasic.MachineLearning.Jax.Backend
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Tests

    Public Module BackendTests

        Public Sub Run()
            Call Console.WriteLine("== JAX backend")

            Call TestCpuContextDoesNotMutateGlobalKernel()
            Call TestFloat32Backend()
            Call TestShapeOverflow()
            Call TestPytreeRoundTrip()
        End Sub

        Private Sub TestCpuContextDoesNotMutateGlobalKernel()
            Dim before As Object = Tensor.computeKernel

            Using scope = JaxContext.Use(New CpuSimdBackend())
                Dim x As JaxArray = Jax.Array({1.0, 2.0}, {2})
                Dim y = DirectCast(Ops.Add(x, x), JaxArray)

                Call DebugAudit.Test(y.AsDoubleArray().SequenceEqual({2.0, 4.0}),
                                     "CPU backend 应能执行 IR 标量算子")
                Call DebugAudit.Test(scope.Backend.Name = "CPU-SIMD", "JaxContext 应使用 CPU-SIMD 后端")
            End Using

            Call DebugAudit.Test(ReferenceEquals(before, Tensor.computeKernel),
                                 "JaxContext 不应修改全局 Tensor.computeKernel")
        End Sub

        Private Sub TestFloat32Backend()
            Dim a As JaxArray = JaxArray.Array(New Single() {1.0F, 2.0F, 3.0F, 4.0F}, {2, 2}, DType.Float32)
            Dim b As JaxArray = JaxArray.Array(New Single() {1.0F, 0.0F, 0.0F, 1.0F}, {2, 2}, DType.Float32)
            Dim result = DirectCast(Ops.MatMul(a, b), JaxArray)

            Call DebugAudit.Test(result.DType = DType.Float32, "Float32 matmul 应保持 Float32")
            Call DebugAudit.Test(result.AsSingleArray().SequenceEqual(New Single() {1.0F, 2.0F, 3.0F, 4.0F}),
                                 "Float32 matmul 数值错误")
        End Sub

        Private Sub TestShapeOverflow()
            Call DebugAudit.CheckThrows(Of NotSupportedException)(
                Sub()
                    Call ShapeUtil.SizeOf({Integer.MaxValue, 2})
                End Sub,
                "超过 32 位元素上限时应当失败")
        End Sub

        Private Sub TestPytreeRoundTrip()
            Dim x As JaxArray = Jax.Array({1.0, 2.0}, {2})
            Dim tree As New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
                {"x", x},
                {"meta", New List(Of Object) From {x, x}}
            }

            Dim flat As PyTreeFlatten = PyTree.Flatten(tree)
            Dim restored = DirectCast(PyTree.Unflatten(flat.Leaves, flat.TreeDef),
                                      Dictionary(Of String, Object))

            Call DebugAudit.Test(flat.Leaves.Length = 3, "pytree 应展开为 3 个叶子")
            Call DebugAudit.Test(TypeOf restored("meta") Is List(Of Object), "pytree 列表结构应恢复")
        End Sub

    End Module

End Namespace
