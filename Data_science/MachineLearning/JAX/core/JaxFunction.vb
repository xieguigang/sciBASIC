' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  core/JaxFunction.vb
' /********************************************************************************/

Namespace Jax.Core

    ''' <summary>
    ''' JAX 风格函数：每个参数和返回值都可以是 pytree。
    ''' </summary>
    Public Delegate Function JaxFunction(args As Object()) As Object

End Namespace
