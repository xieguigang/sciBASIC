' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Core\IIterativeOptimizer.vb
' /********************************************************************************/

Namespace Core

    ''' <summary>可逐代推进的优化器。</summary>
    Public Interface IIterativeOptimizer(Of T)

        ReadOnly Property Done As Boolean

        ''' <summary>推进一代；返回 False表示已完成。</summary>
        Function AdvanceOne() As Boolean

        ''' <summary>读取当前结果；调用后允许后台继续推进。</summary>
        Function Result() As OptimizationResult(Of T)

    End Interface

End Namespace
