' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' MultiObjective\ParetoArchive.vb
' /********************************************************************************/

Imports System.Linq
Imports Microsoft.VisualBasic.Optimization.Core

Namespace MultiObjective

    ''' <summary>跨代 Pareto存档，按 key去重，按拥挤度截断。</summary>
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
