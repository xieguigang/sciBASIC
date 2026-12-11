' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Estimation\IDistributionModel.vb
' /********************************************************************************/

Namespace Estimation

    ''' <summary>可拟合/采样的分布模型（EDA用）。</summary>
    Public Interface IDistributionModel(Of T)
        Sub Fit(elites As IReadOnlyList(Of T))
        Function Sample(rnd As Random, count As Integer) As IEnumerable(Of T)
    End Interface

End Namespace
