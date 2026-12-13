' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  backend/JaxDevice.vb
' /********************************************************************************/

Namespace Jax.Backend

    Public NotInheritable Class JaxDevice

        Public Sub New(id As Integer, name As String, isCpu As Boolean)
            Me.Id = id
            Me.Name = name
            Me.IsCpu = isCpu
        End Sub

        Public ReadOnly Property Id As Integer
        Public ReadOnly Property Name As String
        Public ReadOnly Property IsCpu As Boolean

        Public Overrides Function ToString() As String
            Return $"{Name}#{Id}"
        End Function

    End Class

    Public Enum ReduceOp
        Sum
        Mean
        Max
        Min
    End Enum

    Public Interface IDeviceMesh
        ReadOnly Property Devices As IReadOnlyList(Of JaxDevice)
        ReadOnly Property WorkerCount As Integer
    End Interface

    Public Interface ICollectiveOps
        Sub AllReduce(value As Core.JaxArray, op As ReduceOp, mesh As IDeviceMesh)
        Sub AllGather(value As Core.JaxArray, mesh As IDeviceMesh)
        Sub ReduceScatter(value As Core.JaxArray, op As ReduceOp, mesh As IDeviceMesh)
    End Interface

End Namespace
