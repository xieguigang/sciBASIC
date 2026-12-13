' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  backend/CpuSimdBackend.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute

Namespace Jax.Backend

    ''' <summary>
    ''' 默认 CPU parallel + SIMD 后端。直接持有内核实例，不修改全局 Tensor.computeKernel。
    ''' </summary>
    Public NotInheritable Class CpuSimdBackend
        Inherits TensorComputeBackend

        Public Sub New()
            MyBase.New("CPU-SIMD", SIMDTensor.Default, SIMDTensorF.Default)
        End Sub

    End Class

    ''' <summary>
    ''' 单逻辑设备 CPU mesh；WorkerCount 仅用于 pmap 的分片调度。
    ''' </summary>
    Public NotInheritable Class SingleCpuMesh
        Implements IDeviceMesh

        Private ReadOnly _devices As IReadOnlyList(Of JaxDevice) =
            New JaxDevice() {New JaxDevice(0, "CPU", True)}

        Public ReadOnly Property Devices As IReadOnlyList(Of JaxDevice) Implements IDeviceMesh.Devices
            Get
                Return _devices
            End Get
        End Property

        Public ReadOnly Property WorkerCount As Integer Implements IDeviceMesh.WorkerCount
            Get
                Return System.Environment.ProcessorCount
            End Get
        End Property

    End Class

End Namespace
