' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ir/Tracer.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core

Namespace Jax.IR

    ''' <summary>
    ''' 追踪期的抽象值。
    ''' </summary>
    Public NotInheritable Class Tracer

        Public Sub New(context As TraceContext, value As Var)
            Me.Context = context
            Me.Var = value
        End Sub

        Public ReadOnly Property Context As TraceContext
        Public ReadOnly Property Var As Var

        Public ReadOnly Property Aval As Aval
            Get
                Return Var.Aval
            End Get
        End Property

        Public Shared Function TryGet(value As Object) As Tracer
            Return TryCast(value, Tracer)
        End Function

        Public Shared Function Any(args As Object()) As Boolean
            For Each value As Object In args
                If TypeOf value Is Tracer Then Return True
            Next

            Return False
        End Function

        Public Shared Function First(args As Object()) As Tracer
            For Each value As Object In args
                Dim t As Tracer = TryCast(value, Tracer)

                If t IsNot Nothing Then Return t
            Next

            Return Nothing
        End Function

        Public Overrides Function ToString() As String
            Return $"Tracer({Var})"
        End Function

    End Class

End Namespace
