' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' MultiObjective\WeightVectors.vb
' /********************************************************************************/

Imports std = System.Math

Namespace MultiObjective

    ''' <summary>权重向量生成。</summary>
    Public Module WeightVectors

        ''' <summary>Das-Dennis单纯形格点；返回归一化权重向量。</summary>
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

        ''' <summary>随机 Dirichlet权重（指数分布归一化）。</summary>
        Public Function Random(objectives As Integer, count As Integer, rnd As Random) As List(Of Double())
            If objectives <= 0 OrElse count <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(objectives))
            End If

            Dim result As New List(Of Double())()

            For i As Integer = 1 To count
                Dim vector(objectives - 1) As Double
                Dim sum As Double = 0

                For j As Integer = 0 To objectives - 1
                    vector(j) = -std.Log(std.Max(rnd.NextDouble(), 0.000000000001))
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

End Namespace
