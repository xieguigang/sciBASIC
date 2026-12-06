#Region "Microsoft.VisualBasic::Boruta::Statistics"

    ' Boruta all-relevant feature selection for sciBASIC#.
    ' Copyright (c) 2026 sciBASIC.NET Foundation, GPL3 Licensed.

#End Region

Imports System

Namespace Boruta

    ''' <summary>
    ''' Internal statistical helpers for the Boruta algorithm.
    ''' </summary>
    ''' <remarks>
    ''' The binomial routines are implemented locally because the general purpose
    ''' <c>SpecialFunctions.Binomial</c> in Math.Statistics currently returns a
    ''' cumulative value plus one and can not be used as a p-value source.
    ''' </remarks>
    Friend Module BorutaStatistics

        ''' <summary>
        ''' Compute the Boruta Z-score of one feature: the mean of its per-tree
        ''' importance divided by the standard deviation across trees.
        ''' </summary>
        ''' <param name="importance">one importance value per tree</param>
        ''' <returns>
        ''' the mean / standard deviation ratio; a constant importance vector
        ''' yields the mean itself because its variance is treated as one.
        ''' </returns>
        Public Function ZScore(importance As Double()) As Double
            If importance Is Nothing OrElse importance.Length = 0 Then
                Return 0.0R
            End If

            Dim sum As Double = 0.0R

            For Each value As Double In importance
                sum += value
            Next

            Dim mean As Double = sum / importance.Length

            If Double.IsNaN(mean) OrElse Double.IsInfinity(mean) Then
                Return 0.0R
            End If

            If importance.Length = 1 Then
                Return mean
            End If

            Dim squares As Double = 0.0R

            For Each value As Double In importance
                Dim delta As Double = value - mean
                squares += delta * delta
            Next

            Dim stdDev As Double = System.Math.Sqrt(squares / importance.Length)

            If Double.IsNaN(stdDev) OrElse stdDev < BorutaDefaults.Epsilon Then
                Return mean
            End If

            Return mean / stdDev
        End Function

        ''' <summary>
        ''' Arithmetic mean of a vector, used for the mean shadow Z-score of the
        ''' optional two-step correction.
        ''' </summary>
        Public Function Mean(values As Double()) As Double
            If values Is Nothing OrElse values.Length = 0 Then
                Return 0.0R
            End If

            Dim sum As Double = 0.0R

            For Each value As Double In values
                sum += value
            Next

            Return sum / values.Length
        End Function

        ''' <summary>
        ''' Largest value of a vector, used as the maximum shadow Z-score (MZSA).
        ''' </summary>
        Public Function Max(values As Double()) As Double
            If values Is Nothing OrElse values.Length = 0 Then
                Return Double.NegativeInfinity
            End If

            Dim result As Double = values(0)

            For i As Integer = 1 To values.Length - 1
                If values(i) > result Then
                    result = values(i)
                End If
            Next

            Return result
        End Function

        ''' <summary>
        ''' Right tail probability <c>P(X &gt;= k)</c> of a binomial variable
        ''' <c>X ~ B(n, 0.5)</c>.
        ''' </summary>
        ''' <param name="n">number of Bernoulli trials</param>
        ''' <param name="k">inclusive lower bound of the tail</param>
        Public Function BinomialSurvival(n As Integer, k As Integer) As Double
            If n <= 0 Then
                Return If(k <= 0, 1.0R, 0.0R)
            End If
            If k <= 0 Then
                Return 1.0R
            End If
            If k > n Then
                Return 0.0R
            End If

            ' Compute the smaller tail and map it back with the symmetry of B(n, 0.5).
            Dim lower As Integer = System.Math.Min(k - 1, n - k)
            Dim probability As Double = System.Math.Pow(0.5R, n)
            Dim cumulative As Double = probability

            For i As Integer = 1 To lower
                probability = probability * (n - i + 1) / i
                cumulative += probability
            Next

            If lower = k - 1 Then
                Return 1.0R - cumulative
            Else
                Return cumulative
            End If
        End Function

        ''' <summary>
        ''' Smallest number of hits whose right tail probability under
        ''' <c>B(n, 0.5)</c> is at most <paramref name="alpha"/>.
        ''' </summary>
        ''' <returns>
        ''' <c>n + 1</c> when no such hit count exists (for example with a very
        ''' small iteration count), which effectively disables the decision.
        ''' </returns>
        Public Function BinomialThreshold(n As Integer, alpha As Double) As Integer
            If n <= 0 OrElse alpha <= 0.0R OrElse alpha >= 1.0R Then
                Return n + 1
            End If

            For k As Integer = 1 To n
                If BinomialSurvival(n, k) <= alpha Then
                    Return k
                End If
            Next

            Return n + 1
        End Function

        ''' <summary>
        ''' Fisher-Yates shuffle of a column in place, using the selector's own
        ''' random generator so that the global forest RNG is not disturbed.
        ''' </summary>
        Public Sub Shuffle(values As Double(), rng As Random)
            If values Is Nothing OrElse values.Length < 2 OrElse rng Is Nothing Then
                Return
            End If

            For i As Integer = values.Length - 1 To 1 Step -1
                Dim j As Integer = rng.Next(i + 1)

                If j <> i Then
                    Dim temp As Double = values(j)
                    values(j) = values(i)
                    values(i) = temp
                End If
            Next
        End Sub

    End Module

End Namespace
