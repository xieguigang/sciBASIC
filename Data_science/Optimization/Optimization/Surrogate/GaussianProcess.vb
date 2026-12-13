' /********************************************************************************/
' Microsoft.VisualBasic.Optimization
' Surrogate\GaussianProcess.vb
' /********************************************************************************/

Imports System.Linq
Imports std = System.Math

Namespace Surrogate

    ''' <summary>
    '''轻量 Gaussian Process：RBF核、固定长度尺度、Cholesky求解。
    ''' </summary>
    ''' <remarks>
    '''输入/输出标准化；长度尺度取标准化学样本的中位两两距离。
    '''超参优化（L-BFGS-B）留作后续，当前固定超参已足以支撑离散候选池 BO。
    ''' </remarks>
    Public Class GaussianProcess : Implements ISurrogate

        Private _x As Double()()
        Private _alpha As Double()
        Private _chol As Double(,)
        Private _meanX As Double()
        Private _stdX As Double()
        Private _lengthScale As Double = 1.0
        Private _meanY As Double
        Private _stdY As Double = 1.0
        Private _kernelKind As KernelKind = KernelKind.RBF
        Private _noise As Double = 0.000001
        Private _logLikelihood As Double = Double.NaN

        Public ReadOnly Property Kernel As KernelKind
            Get
                Return _kernelKind
            End Get
        End Property

        Public ReadOnly Property Noise As Double
            Get
                Return _noise
            End Get
        End Property

        Public ReadOnly Property LogMarginalLikelihood As Double
            Get
                Return _logLikelihood
            End Get
        End Property

        Public ReadOnly Property Count As Integer
            Get
                Return If(_x Is Nothing, 0, _x.Length)
            End Get
        End Property

        Public Sub Fit(x As Double()(), y As Double()) Implements ISurrogate.Fit
            If x Is Nothing OrElse y Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If x.Length <> y.Length OrElse x.Length = 0 Then Throw New ArgumentException("GP训练集为空或长度不一致")

            _meanY = y.Average()
            _stdY = std.Max(std.Sqrt(y.Select(Function(v) (v - _meanY) ^ 2).Average()), 0.000000001)

            Dim dims As Integer = x(0).Length
            _meanX = New Double(dims - 1) {}
            _stdX = New Double(dims - 1) {}

            _x = New Double(x.Length - 1)() {}

            For d As Integer = 0 To dims - 1
                _meanX(d) = x.Average(Function(row) row(d))
                _stdX(d) = std.Max(std.Sqrt(x.Select(Function(row) (row(d) - _meanX(d)) ^ 2).Average()), 0.000000001)
            Next

            For i As Integer = 0 To x.Length - 1
                Dim row(dims - 1) As Double

                For d As Integer = 0 To dims - 1
                    row(d) = (x(i)(d) - _meanX(d)) / _stdX(d)
                Next

                _x(i) = row
            Next

            Dim target As Double() = y.Select(Function(v) (v - _meanY) / _stdY).ToArray()
            Dim scales As Double() = {0.1, 0.2, 0.5, 1.0, 2.0, 5.0}
            Dim noises As Double() = {0.000001, 0.0001, 0.01}
            Dim bestLog As Double = Double.NegativeInfinity

            For Each kind As KernelKind In {KernelKind.RBF, KernelKind.Matern52}
                For Each scale As Double In scales
                    For Each noise As Double In noises
                        Dim k(_x.Length - 1, _x.Length - 1) As Double

                        For i As Integer = 0 To _x.Length - 1
                            For j As Integer = 0 To _x.Length - 1
                                k(i, j) = kernelValue(_x(i), _x(j), kind, scale)
                            Next

                            k(i, i) += noise
                        Next

                        Dim chol As Double(,) = cholesky(k)

                        If chol Is Nothing Then Continue For

                        Dim alpha As Double() = solve(chol, target)
                        Dim logml As Double = logMarginal(target, alpha, chol)

                        If logml > bestLog Then
                            bestLog = logml
                            _kernelKind = kind
                            _lengthScale = scale
                            _noise = noise
                            _chol = chol
                            _alpha = alpha
                            _logLikelihood = logml
                        End If
                    Next
                Next
            Next

            If Double.IsNegativeInfinity(bestLog) Then
                '数值失败：退化为常数预测
                _alpha = New Double(_x.Length - 1) {}
                _chol = Nothing
                _logLikelihood = Double.NaN
            End If
        End Sub

        Public Function Predict(x As Double()) As SurrogatePrediction Implements ISurrogate.Predict
            If _x Is Nothing OrElse _x.Length = 0 Then
                Return New SurrogatePrediction With {.Mean = _meanY, .Variance = _stdY * _stdY}
            End If

            Dim row(x.Length - 1) As Double

            For d As Integer = 0 To x.Length - 1
                row(d) = (x(d) - _meanX(d)) / _stdX(d)
            Next

            Dim k(_x.Length - 1) As Double

            For i As Integer = 0 To _x.Length - 1
                k(i) = kernelValue(row, _x(i), _kernelKind, _lengthScale)
            Next

            Dim mean As Double = 0

            For i As Integer = 0 To k.Length - 1
                mean += k(i) * _alpha(i)
            Next

            Dim variance As Double = 1.0

            If _chol IsNot Nothing Then
                Dim z As Double() = solve(_chol, k)
                Dim v As Double = 0

                For i As Integer = 0 To k.Length - 1
                    v += k(i) * z(i)
                Next

                variance = std.Max(1.0 - v, 0.000000001)
            End If

            Return New SurrogatePrediction With {
                .Mean = _meanY + _stdY * mean,
                .Variance = variance * _stdY * _stdY
            }
        End Function

        Private Function kernelValue(a As Double(), b As Double(), kind As KernelKind, scale As Double) As Double
            Dim sum As Double = 0

            For i As Integer = 0 To a.Length - 1
                Dim d As Double = (a(i) - b(i)) / scale
                sum += d * d
            Next

            If kind = KernelKind.RBF Then Return std.Exp(-0.5 * sum)

            Dim r As Double = std.Sqrt(sum)

            Return (1.0 + std.Sqrt(5.0) * r + 5.0 / 3.0 * sum) * std.Exp(-std.Sqrt(5.0) * r)
        End Function

        Private Shared Function logMarginal(y As Double(), alpha As Double(), l As Double(,)) As Double
            Dim quadratic As Double = 0

            For i As Integer = 0 To y.Length - 1
                quadratic += y(i) * alpha(i)
            Next

            Dim logDet As Double = 0

            For i As Integer = 0 To y.Length - 1
                logDet += std.Log(l(i, i))
            Next

            Return -0.5 * quadratic - logDet - 0.5 * y.Length * std.Log(2.0 * std.PI)
        End Function

        Private Function distance(a As Double(), b As Double()) As Double
            Dim sum As Double = 0

            For i As Integer = 0 To a.Length - 1
                Dim d As Double = a(i) - b(i)
                sum += d * d
            Next

            Return std.Sqrt(sum)
        End Function

        Private Shared Function cholesky(a As Double(,)) As Double(,)
            Dim n As Integer = a.GetLength(0)
            Dim l(n - 1, n - 1) As Double

            For i As Integer = 0 To n - 1
                For j As Integer = 0 To i
                    Dim sum As Double = a(i, j)

                    For k As Integer = 0 To j - 1
                        sum -= l(i, k) * l(j, k)
                    Next

                    If i = j Then
                        If sum <= 0 Then Return Nothing
                        l(i, j) = std.Sqrt(sum)
                    Else
                        l(i, j) = sum / l(j, j)
                    End If
                Next
            Next

            Return l
        End Function

        Private Shared Function solve(l As Double(,), b As Double()) As Double()
            Dim n As Integer = b.Length
            Dim z(n - 1) As Double

            ' L z = b
            For i As Integer = 0 To n - 1
                Dim sum As Double = b(i)

                For j As Integer = 0 To i - 1
                    sum -= l(i, j) * z(j)
                Next

                z(i) = sum / l(i, i)
            Next

            Dim x(n - 1) As Double

            ' Lᵀ x = z
            For i As Integer = n - 1 To (0) Step -1
                Dim sum As Double = z(i)

                For j As Integer = i + 1 To n - 1
                    sum -= l(j, i) * x(j)
                Next

                x(i) = sum / l(i, i)
            Next

            Return x
        End Function

    End Class

End Namespace
