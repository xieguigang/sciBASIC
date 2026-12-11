' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Core\EvaluationBudget.vb
' /********************************************************************************/

Imports System.Diagnostics

Namespace Core

    ''' <summary>评估预算/停止控制。</summary>
    Public Class EvaluationBudget

        Private ReadOnly _watch As Stopwatch = Stopwatch.StartNew()
        Private _stopped As Boolean

        Public Property MaxEvaluations As Integer

        Public ReadOnly Property Evaluations As Long
            Get
                Return _count
            End Get
        End Property

        Public ReadOnly Property Elapsed As Double
            Get
                Return _watch.Elapsed.TotalSeconds
            End Get
        End Property

        Public ReadOnly Property Stopped As Boolean
            Get
                Return _stopped
            End Get
        End Property

        Public Sub New(Optional maxEvaluations As Integer = Integer.MaxValue)
            Me.MaxEvaluations = maxEvaluations
        End Sub

        Public Function TryConsume() As Boolean
            If _stopped OrElse Evaluations >= MaxEvaluations Then Return False

            _count = _count + 1

            Return True
        End Function

        Public Sub RequestStop()
            _stopped = True
        End Sub

        Private _count As Long

    End Class

End Namespace
