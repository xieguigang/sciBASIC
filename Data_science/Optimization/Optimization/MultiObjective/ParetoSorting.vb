' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' MultiObjective\ParetoSorting.vb
' /********************************************************************************/

Imports System.Linq
Imports System.Runtime.CompilerServices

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

        ''' <summary>返回按 rank升序排列的前沿集合；每个元素是解的下标数组。</summary>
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

End Namespace
