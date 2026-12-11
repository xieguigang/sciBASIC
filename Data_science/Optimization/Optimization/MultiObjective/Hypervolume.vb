' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' MultiObjective\Hypervolume.vb
' /********************************************************************************/

Imports System.Linq
Imports std = System.Math

Namespace MultiObjective

    ''' <summary>超体积（最小化；参考点必须被所有点支配）。</summary>
    Public Module Hypervolume

        Public Function Compute(points As Double()(), reference As Double(),
                                Optional samples As Integer = 4096, Optional seed As Integer = 42) As Double
            If points Is Nothing OrElse points.Length = 0 Then Return (0.0)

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

            If list.Length = 0 Then Return (0.0)

            Dim area As Double = 0
            Dim bestY As Double = reference(1)

            For Each p As Double() In list
                If p(1) >= bestY Then Continue For

                area += (reference(0) - p(0)) * (bestY - p(1))
                bestY = p(1)
            Next

            Return area
        End Function

        ''' <summary>3D精确超体积：沿 z轴切片，每个区间内对 (x,y)求2D超体积。</summary>
        Private Function compute3D(points As Double()(), reference As Double()) As Double
            Dim list As Double()() = points _
                .Where(Function(p) p(0) <= reference(0) AndAlso p(1) <= reference(1) AndAlso p(2) <= reference(2)) _
                .ToArray()

            If list.Length = 0 Then Return (0.0)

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
                    If p(2) <= z0 + 0.000000000001 Then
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

                If span(i) <= 0 Then Return (0.0)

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

End Namespace
