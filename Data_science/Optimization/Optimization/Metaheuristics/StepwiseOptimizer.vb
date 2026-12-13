' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Metaheuristics\StepwiseOptimizer.vb
' /********************************************************************************/

Imports System.Threading
Imports Microsoft.VisualBasic.Optimization.Core

Namespace Metaheuristics

    ''' <summary>
    '''用暂停/恢复信号把任意“按代 Record”的算法包装为逐代可推进的优化器。
    ''' </summary>
    ''' <remarks>
    '''调用顺序必须是 <c>Step()</c>后跟 <c>Result()</c>：Step在算法记录下一代后暂停，
    ''' Result读取当前存档并恢复后台线程，从而避免读写竞争。
    ''' </remarks>
    Public Class StepwiseOptimizer(Of T) : Implements IIterativeOptimizer(Of T)

        Private ReadOnly _ctx As AlgorithmContext(Of T)
        Private ReadOnly _name As String
        Private ReadOnly _worker As Thread
        Private ReadOnly _paused As New SemaphoreSlim(0)
        Private ReadOnly _resume As New SemaphoreSlim(0)

        Private _started As Boolean
        Private _done As Boolean
        Private _exception As Exception

        Public Sub New(ctx As AlgorithmContext(Of T), name As String, run As Action)
            _ctx = ctx
            _name = name

            _ctx.OnIteration = Sub(item)
                                   _paused.Release()
                                   _resume.Wait()
                               End Sub

            _worker = New Thread(
                Sub()
                    Try
                        Call run()
                    Catch ex As Exception
                        _exception = ex
                    Finally
                        _done = True
                        _paused.Release()
                    End Try
                End Sub) With {.IsBackground = True}
        End Sub

        Public ReadOnly Property Done As Boolean Implements IIterativeOptimizer(Of T).Done
            Get
                Return _done
            End Get
        End Property

        Public Function AdvanceOne() As Boolean Implements IIterativeOptimizer(Of T).AdvanceOne
            If _exception IsNot Nothing Then Throw _exception

            If Not _started Then
                _started = True
                _worker.Start()
            End If

            If _done Then Return False

            _paused.Wait()

            If _exception IsNot Nothing Then Throw _exception
            If _done Then Return False

            Return True
        End Function

        Public Function Result() As OptimizationResult(Of T) Implements IIterativeOptimizer(Of T).Result
            Dim snapshot As OptimizationResult(Of T) = _ctx.BuildResult(_name)

            If Not _done Then _resume.Release()

            Return snapshot
        End Function

    End Class

End Namespace
