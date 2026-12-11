' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Core\IObjectiveFunction.vb
' /********************************************************************************/

Namespace Core

    ''' <summary>目标向量求值接口；全部按最小化处理。</summary>
    Public Interface IObjectiveFunction(Of T)

        ReadOnly Property Objectives As Integer

        Function Evaluate(solution As T) As Double()

    End Interface

End Namespace
