' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Core\ISearchSpace.vb
' /********************************************************************************/

Namespace Core

    ''' <summary>离散/连续解的搜索空间抽象。</summary>
    Public Interface ISearchSpace(Of T)

        Function Sample(rnd As Random) As T

        Function Mutate(solution As T, rnd As Random) As T

        Function Crossover(a As T, b As T, rnd As Random) As IEnumerable(Of T)

        ''' <summary>随机邻域（SA/Tabu用）。</summary>
        Function Neighbors(solution As T, rnd As Random) As IEnumerable(Of T)

        ''' <summary>完整邻域枚举（Beam/SSM用）；实现方可以限制上限。</summary>
        Function EnumerateNeighborhood(solution As T) As IEnumerable(Of T)

    End Interface

End Namespace
