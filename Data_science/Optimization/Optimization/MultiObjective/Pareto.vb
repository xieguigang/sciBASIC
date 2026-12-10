' /********************************************************************************/
'  Microsoft.VisualBasic.Optimization
'  MultiObjective\Pareto.vb
' /********************************************************************************/

Imports System.Linq
Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.Optimization.Core
Imports std = System.Math

Namespace MultiObjective

    ''' <summary>支配关系、非支配排序与拥挤度（全部最小化）。</summary>
    Public Module ParetoSorting

        Public Const NaNValue As Double = Double.MaxValue / 4

        Public Function GetObjectiveValue(value As Double) As Double
            If Double.IsNaN(value) Then Return NaNValue

            Return value
        End Function

        <Extension>
        Public Function Dominates(a As Double(), b As Double()) As Boolean
            If a Is Nothing Then Throw New ArgumentNullException(NameOf(a))
            If b Is Nothing Then Throw New ArgumentNullException(NameOf(b))
            If a.Length <> b.Length Then Throw New ArgumentException("目标向量长度不一致")

            Dim strictlyBetter As Boolean = False

            For i As Integer = 0 To a.Length - 1
                Dim va As Double = GetObjectiveValue(a(i))
                Dim vb As Double = GetObjectiveValue(b(i))

                If va > vb Then Return False
                If va < vb Then strictlyBetter = True
            Next

            Return strictlyBetter
        End Function

        ''' <summary>返回按 rank 升序排列的前沿集合；每个元素是解的下标数组。</summary>
        Public Function FastNonDominatedSort(objectives As Double()()) As List(Of Integer())
            If objectives Is Nothing Then Throw New ArgumentNullException(NameOf(objectives))

            Dim n As Integer = objectives.Length
            Dim dominates As New List(Of List(Of Integer))(n)

            For i As Integer = 0 To n - 1
                dominates.Add(New List(Of Integer)())
            Next

            Dim count(n - 1) As Integer

            For p As Integer = 0 To n - 1
                For q As Integer = 0 To n - 1
                    If p = q Then Continue For

                    If objectives(p).Dominates(objectives(q)) Then
                        dominates(p).Add(q)
                    ElseIf objectives(q).Dominates(objectives(p)) Then
                        count(p) += 1
                    End If
                Next
            Next

            Dim fronts As New List(Of Integer())
            Dim current As New List(Of Integer)

            For i As Integer = 0 To n - 1
                If count(i) = 0 Then current.Add(i)
            Next

            While current.Count > 0
                fronts.Add(current.ToArray())

                Dim nextLevel As New List(Of Integer)

                For Each p As Integer In current
                    For Each q As Integer In dominates(p)
                        count(q) -= 1

                        If count(q) = 0 Then nextLevel.Add(q)
                    Next
                Next

                current = nextLevel
            End While

            Return fronts
        End Function

        Public Function CrowdingDistance(objectives As Double()(), front As Integer()) As Double()
            Dim n As Integer = front.Length
            Dim distance(objectives.Length - 1) As Double

            If n = 0 Then Return distance
            If n <= 2 Then
                For Each index As Integer In front
                    distance(index) = Double.PositiveInfinity
                Next
                Return distance
            End If

            Dim m As Integer = objectives(0).Length

            For objective As Integer = 0 To m - 1
                Dim order As Integer() = front _
                    .OrderBy(Function(index) GetObjectiveValue(objectives(index)(objective))) _
                    .ToArray()

                distance(order(0)) = Double.PositiveInfinity
                distance(order(n - 1)) = Double.PositiveInfinity

                Dim min As Double = GetObjectiveValue(objectives(order(0))(objective))
                Dim max As Double = GetObjectiveValue(objectives(order(n - 1))(objective))
                Dim range As Double = max - min

                If range <= 0 Then Continue For

                For i As Integer = 1 To n - 2
                    Dim nextValue As Double = GetObjectiveValue(objectives(order(i + 1))(objective))
                    Dim prevValue As Double = GetObjectiveValue(objectives(order(i - 1))(objective))

                    distance(order(i)) += (nextValue - prevValue) / range
                Next
            Next

            Return distance
        End Function

    End Module

    ''' <summary>标量化函数（全部最小化）。</summary>
    Public Module Scalarization

        Public Function WeightedSum(objectives As Double(), weights As Double()) As Double
            Dim sum As Double = 0

            For i As Integer = 0 To objectives.Length - 1
                sum += weights(i) * objectives(i)
            Next

            Return sum
        End Function

        Public Function Tchebycheff(objectives As Double(), weights As Double(), ideal As Double()) As Double
            Dim value As Double = Double.NegativeInfinity

            For i As Integer = 0 To objectives.Length - 1
                Dim delta As Double = std.Abs(objectives(i) - ideal(i)) * weights(i)

                If delta > value Then value = delta
            Next

            Return value
        End Function

        Public Function AugmentedTchebycheff(objectives As Double(), weights As Double(),
                                             ideal As Double(), Optional rho As Double = 0.001) As Double
            Dim maxValue As Double = Tchebycheff(objectives, weights, ideal)
            Dim sum As Double = 0

            For i As Integer = 0 To objectives.Length - 1
                sum += std.Abs(objectives(i) - ideal(i))
            Next

            Return maxValue + rho * sum
        End Function

        ''' <summary>惩罚边界交集（PBI）。</summary>
        Public Function PBI(objectives As Double(), weights As Double(), ideal As Double(),
                            Optional theta As Double = 5.0) As Double
            Dim diff(objectives.Length - 1) As Double
            Dim norm As Double = 0

            For i As Integer = 0 To diff.Length - 1
                diff(i) = objectives(i) - ideal(i)
                norm += weights(i) * weights(i)
            Next

            norm = std.Sqrt(norm)

            Dim projection As Double = 0

            For i As Integer = 0 To diff.Length - 1
                projection += diff(i) * weights(i) / norm
            Next

            Dim perpendicular As Double = 0

            For i As Integer = 0 To diff.Length - 1
                Dim value As Double = diff(i) - projection * weights(i) / norm
                perpendicular += value * value
            Next

            Return projection + theta * std.Sqrt(perpendicular)
        End Function

    End Module

    ''' <summary>权重向量生成。</summary>
    Public Module WeightVectors

        ''' <summary>Das-Dennis 单纯形格点；返回归一化权重向量。</summary>
        Public Function SimplexLattice(objectives As Integer, divisions As Integer) As List(Of Double())
            If objectives <= 0 OrElse divisions <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(objectives))
            End If

            Dim result As New List(Of Double())()
            Dim buffer(objectives - 1) As Double

            Call lattice(result, buffer, 0, divisions, divisions, objectives)

            Return result
        End Function

        Private Sub lattice(result As List(Of Double()), buffer As Double(),
                            index As Integer, remaining As Integer,
                            divisions As Integer, objectives As Integer)
            If index = objectives - 1 Then
                buffer(index) = remaining

                Dim vector(objectives - 1) As Double

                For i As Integer = 0 To objectives - 1
                    vector(i) = buffer(i) / divisions
                Next

                result.Add(vector)
                Return
            End If

            For i As Integer = 0 To remaining
                buffer(index) = i
                Call lattice(result, buffer, index + 1, remaining - i, divisions, objectives)
            Next
        End Sub

        ''' <summary>随机 Dirichlet 权重（指数分布归一化）。</summary>
        Public Function Random(objectives As Integer, count As Integer, rnd As Random) As List(Of Double())
            If objectives <= 0 OrElse count <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(objectives))
            End If

            Dim result As New List(Of Double())()

            For i As Integer = 1 To count
                Dim vector(objectives - 1) As Double
                Dim sum As Double = 0

                For j As Integer = 0 To objectives - 1
                    vector(j) = -std.Log(std.Max(rnd.NextDouble(), 1.0E-12))
                    sum += vector(j)
                Next

                For j As Integer = 0 To objectives - 1
                    vector(j) /= sum
                Next

                result.Add(vector)
            Next

            Return result
        End Function

    End Module

    ''' <summary>目标归一化。</summary>
    Public Class ObjectiveNormalizer

        Public Property Minimum As Double()
        Public Property Maximum As Double()

        Public Sub Fit(points As IEnumerable(Of Double()))
            Dim list As Double()() = points.ToArray()

            Minimum = New Double(list(0).Length - 1) {}
            Maximum = New Double(list(0).Length - 1) {}

            For i As Integer = 0 To Minimum.Length - 1
                Minimum(i) = list.Select(Function(p) p(i)).Min()
                Maximum(i) = list.Select(Function(p) p(i)).Max()
            Next
        End Sub

        Public Function Normalize(point As Double()) As Double()
            Dim result(point.Length - 1) As Double

            For i As Integer = 0 To point.Length - 1
                Dim range As Double = Maximum(i) - Minimum(i)

                result(i) = If(range <= 0, 0.0, (point(i) - Minimum(i)) / range)
            Next

            Return result
        End Function

    End Class

    ''' <summary>超体积（最小化；参考点必须被所有点支配）。</summary>
    Public Module Hypervolume

        Public Function Compute(points As Double()(), reference As Double(),
                                Optional samples As Integer = 4096, Optional seed As Integer = 42) As Double
            If points Is Nothing OrElse points.Length = 0 Then Return 0.0

            Dim m As Integer = reference.Length

            If m = 2 Then Return compute2D(points, reference)
            If m = 3 Then Return compute3D(points, reference)

            Return computeMonteCarlo(points, reference, samples, seed)
        End Function

        Public Function Contribution(points As Double()(), index As Integer, reference As Double(),
                                     Optional samples As Integer = 4096, Optional seed As Integer = 42) As Double
            Dim all As Double = Compute(points, reference, samples, seed)
            Dim rest As New List(Of Double())()

            For i As Integer = 0 To points.Length - 1
                If i <> index Then rest.Add(points(i))
            Next

            Dim without As Double = Compute(rest.ToArray(), reference, samples, seed)

            Return std.Max(0.0, all - without)
        End Function

        Private Function compute2D(points As Double()(), reference As Double()) As Double
            Dim list As Double()() = points _
                .Where(Function(p) p(0) <= reference(0) AndAlso p(1) <= reference(1)) _
                .OrderBy(Function(p) p(0)) _
                .ToArray()

            If list.Length = 0 Then Return 0.0

            Dim area As Double = 0
            Dim bestY As Double = reference(1)

            For Each p As Double() In list
                If p(1) >= bestY Then Continue For

                area += (reference(0) - p(0)) * (bestY - p(1))
                bestY = p(1)
            Next

            Return area
        End Function

        ''' <summary>3D 精确超体积：沿 z 轴切片，每个区间内对 (x,y) 求 2D 超体积。</summary>
        Private Function compute3D(points As Double()(), reference As Double()) As Double
            Dim list As Double()() = points _
                .Where(Function(p) p(0) <= reference(0) AndAlso p(1) <= reference(1) AndAlso p(2) <= reference(2)) _
                .ToArray()

            If list.Length = 0 Then Return 0.0

            Dim levels As Double() = list _
                .Select(Function(p) p(2)) _
                .Concat({reference(2)}) _
                .Distinct() _
                .OrderBy(Function(z) z) _
                .ToArray()

            Dim volume As Double = 0

            For i As Integer = 0 To levels.Length - 2
                Dim z0 As Double = levels(i)
                Dim z1 As Double = levels(i + 1)
                Dim dz As Double = z1 - z0

                If dz <= 0 Then Continue For

                Dim active As New List(Of Double())

                For Each p As Double() In list
                    If p(2) <= z0 + 1.0E-12 Then
                        Call active.Add(New Double() {p(0), p(1)})
                    End If
                Next

                If active.Count = 0 Then Continue For

                Dim sliceRef As Double() = {reference(0), reference(1)}
                Dim area As Double = compute2D(active.ToArray(), sliceRef)

                volume += area * dz
            Next

            Return volume
        End Function

        Private Function computeMonteCarlo(points As Double()(), reference As Double(),
                                           samples As Integer, seed As Integer) As Double
            Dim m As Integer = reference.Length
            Dim lower(m - 1) As Double
            Dim span(m - 1) As Double
            Dim volume As Double = 1

            For i As Integer = 0 To m - 1
                Dim min As Double = points.Select(Function(p) p(i)).Min()

                lower(i) = std.Min(0.0, min)
                span(i) = reference(i) - lower(i)

                If span(i) <= 0 Then Return 0.0

                volume *= span(i)
            Next

            Dim rnd As New Random(seed)
            Dim hit As Integer = 0

            For s As Integer = 1 To samples
                Dim dominated As Boolean = False

                For Each p As Double() In points
                    Dim inside As Boolean = True

                    For i As Integer = 0 To m - 1
                        Dim u As Double = rnd.NextDouble()

                        If (p(i) - lower(i)) / span(i) > u Then
                            inside = False
                            Exit For
                        End If
                    Next

                    If inside Then
                        dominated = True
                        Exit For
                    End If
                Next

                If dominated Then hit += 1
            Next

            Return volume * hit / samples
        End Function

    End Module

    ''' <summary>跨代 Pareto 存档，按 key 去重，按拥挤度截断。</summary>
    Public Class ParetoArchive(Of T)

        Private ReadOnly _key As Func(Of T, String)
        Private ReadOnly _items As New Dictionary(Of String, EvaluatedSolution(Of T))(StringComparer.Ordinal)

        Public Sub New(key As Func(Of T, String))
            If key Is Nothing Then Throw New ArgumentNullException(NameOf(key))

            _key = key
        End Sub

        Public ReadOnly Property Count As Integer
            Get
                Return _items.Count
            End Get
        End Property

        Public Sub Add(solution As EvaluatedSolution(Of T))
            If solution Is Nothing Then Return

            Dim id As String = _key(solution.Solution)

            If Not _items.ContainsKey(id) Then
                _items(id) = solution
            End If
        End Sub

        Public Function Front() As EvaluatedSolution(Of T)()
            Dim items As EvaluatedSolution(Of T)() = _items.Values.ToArray()

            If items.Length = 0 Then Return items

            Dim objectives As Double()() = items.Select(Function(x) x.Objectives).ToArray()
            Dim fronts As List(Of Integer()) = ParetoSorting.FastNonDominatedSort(objectives)
            Dim first As Integer() = fronts(0)
            Dim distance As Double() = ParetoSorting.CrowdingDistance(objectives, first)
            Dim result(first.Length - 1) As EvaluatedSolution(Of T)

            For i As Integer = 0 To first.Length - 1
                Dim item As EvaluatedSolution(Of T) = items(first(i))

                item.Rank = 0
                item.Crowding = distance(first(i))
                result(i) = item
            Next

            Return result
        End Function

        Public Sub Trim(maxSize As Integer)
            Dim front As EvaluatedSolution(Of T)() = Me.Front()

            If front.Length <= maxSize Then Return

            Dim keep As HashSet(Of String) = front _
                .OrderByDescending(Function(x) x.Crowding) _
                .Take(maxSize) _
                .Select(Function(x) _key(x.Solution)) _
                .ToHashSet(StringComparer.Ordinal)

            For Each id As String In _items.Keys.ToArray()
                If Not keep.Contains(id) Then _items.Remove(id)
            Next
        End Sub

    End Class

End Namespace
