' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  core/JaxContext.vb
' /********************************************************************************/

Imports System.Threading
Imports Microsoft.VisualBasic.MachineLearning.Jax.Backend

Namespace Jax.Core

    ''' <summary>
    ''' 显式 JAX 执行上下文。所有变换和解释器通过它取得后端与设备网格。
    ''' </summary>
    Public NotInheritable Class JaxContext
        Implements IDisposable

        Private Shared ReadOnly _current As New AsyncLocal(Of JaxContext)()
        Private Shared ReadOnly _default As New Lazy(Of JaxContext)(
            Function() New JaxContext(New CpuSimdBackend(), New SingleCpuMesh()))

        Private ReadOnly _backend As IJaxBackend
        Private ReadOnly _mesh As IDeviceMesh
        Private _previous As JaxContext
        Private _disposed As Boolean

        Public Sub New(backend As IJaxBackend, Optional mesh As IDeviceMesh = Nothing)
            If backend Is Nothing Then Throw New ArgumentNullException(NameOf(backend))

            _backend = backend
            _mesh = If(mesh, New SingleCpuMesh())
        End Sub

        Public ReadOnly Property Backend As IJaxBackend
            Get
                Return _backend
            End Get
        End Property

        Public ReadOnly Property DeviceMesh As IDeviceMesh
            Get
                Return _mesh
            End Get
        End Property

        Public Shared ReadOnly Property [Default] As JaxContext
            Get
                Return _default.Value
            End Get
        End Property

        Public Shared ReadOnly Property Current As JaxContext
            Get
                Return If(_current.Value, [Default])
            End Get
        End Property

        Public Shared Function Use(backend As IJaxBackend,
                                   Optional mesh As IDeviceMesh = Nothing) As JaxContext
            Dim scope As New JaxContext(backend, mesh)
            scope._previous = _current.Value
            _current.Value = scope

            Return scope
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True

            If ReferenceEquals(_current.Value, Me) Then
                _current.Value = _previous
            End If
        End Sub

    End Class

End Namespace
