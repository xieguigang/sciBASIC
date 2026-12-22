' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  Jax.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Transform

Namespace Jax.Api

    ''' <summary>
    ''' JAX 风格公共入口。内部类型位于 <c>Jax.Core</c> / <c>Jax.IR</c> / <c>Jax.Ops</c>。
    ''' </summary>
    Public Module Jax

        Public Function Grad(f As JaxFunction, ParamArray argnums As Integer()) As JaxFunction
            Return GradTransform.Apply(f, argnums)
        End Function

        Public Function Vjp(f As JaxFunction, ParamArray argnums As Integer()) As JaxFunction
            Return VjpTransform.Apply(f, argnums)
        End Function

        Public Function Jvp(f As JaxFunction, primals As Object(), tangents As Object()) As JvpResult
            Return JvpTransform.Apply(f, primals, tangents)
        End Function

        Public Function VMap(f As JaxFunction,
                             Optional inAxes As Object() = Nothing,
                             Optional outAxis As Integer = 0) As JaxFunction
            Return VMapTransform.Apply(f, inAxes, outAxis)
        End Function

        Public Function Jit(f As JaxFunction) As JaxFunction
            Return JitTransform.Apply(f)
        End Function

        Public Function JitCompiled(f As JaxFunction) As CompiledFunction
            Return JitTransform.Compile(f)
        End Function

        ''' <summary>
        ''' 单逻辑设备的 CPU 并行 map；首期不实现多 GPU 集合通信。
        ''' </summary>
        Public Function PMap(f As JaxFunction,
                             Optional inAxes As Object() = Nothing,
                             Optional outAxis As Integer = 0) As JaxFunction
            Return VMapTransform.Apply(f, inAxes, outAxis)
        End Function

        Public Function Scalar(value As Double, Optional dtype As DType = DType.Float64) As JaxArray
            Return JaxArray.Scalar(value, dtype)
        End Function

        Public Function Array(data As Double(), shape As Integer(),
                              Optional dtype As DType = DType.Float64) As JaxArray
            Return JaxArray.Array(data, shape, dtype)
        End Function

        Public Function Array(data As Single(), shape As Integer(),
                              Optional dtype As DType = DType.Float32) As JaxArray
            Return JaxArray.Array(data, shape, dtype)
        End Function

    End Module

End Namespace
