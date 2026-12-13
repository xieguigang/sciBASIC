' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  backend/IJaxBackend.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Backend

    Public Class JaxBackendCapabilityException
        Inherits NotSupportedException

        Public Sub New(message As String)
            MyBase.New(message)
        End Sub

    End Class

    Public Class JaxUnsupportedException
        Inherits NotSupportedException

        Public Sub New(message As String)
            MyBase.New(message)
        End Sub

    End Class

    ''' <summary>
    ''' JAX 执行后端的窄接口。形状/广播/轴归一化由 JAX 层负责。
    ''' </summary>
    Public Interface IJaxBackend

        ReadOnly Property Name As String
        ReadOnly Property Devices As IReadOnlyList(Of JaxDevice)

        Function Supports(op As String, dtype As DType, deviceId As Integer) As Boolean

        Function Execute(op As String, args As JaxArray(), attrs As OpAttrs,
                         deviceId As Integer) As JaxArray

        Function Allocate(shape As Integer(), dtype As DType,
                          deviceId As Integer) As JaxArray

        Function ToDevice(value As JaxArray, deviceId As Integer) As JaxArray
        Function ToHost(value As JaxArray, deviceId As Integer) As JaxArray
        Sub Synchronize(deviceId As Integer)

    End Interface

    ''' <summary>
    ''' 预留的 IR lowering 扩展点：后续可把 jaxpr 编译成 .NET delegate 或 ILCuda 内核。
    ''' </summary>
    Public Interface IJaxLowering

        Function CanLower(jaxpr As Jaxpr) As Boolean
        Function Lower(jaxpr As Jaxpr) As Func(Of JaxArray(), JaxArray())

    End Interface

End Namespace
