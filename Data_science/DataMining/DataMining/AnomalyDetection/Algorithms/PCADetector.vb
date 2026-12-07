Imports Microsoft.VisualBasic.Math.LinearAlgebra.Matrix
Imports std = System.Math

Namespace AnomalyDetection.Algorithms

    ''' <summary>
    ''' PCA 异常检测：把标准化后的样本投影到前 r 个主成分再重构，
    ''' 以重构误差的平方和作为异常分数；主成分数量可按固定个数或累计解释方差选择。
    ''' 分解复用 Math 项目已有的 <see cref="SingularValueDecomposition"/>。
    ''' </summary>
    Public Class PCADetector
        Inherits AnomalyDetectorBase

        Public Overrides ReadOnly Property Name As String
            Get
                Return "pca"
            End Get
        End Property

        Protected Overrides Function DetectCore(data As Double()(), options As AnomalyOptions) As AnomalyResult
            If data.Length < 2 Then Throw New ArgumentOutOfRangeException(NameOf(data), "PCA anomaly detection needs at least 2 samples!")

            Dim standardized As Double()() = AnomalyMath.Standardize(data, enabled:=True)
            Dim decomposition As New SingularValueDecomposition(New NumericMatrix(standardized))
            Dim singular As Double() = decomposition.SingularValues.Array
            Dim dimension As Integer = data(0).Length
            Dim rank As Integer = std.Min(std.Min(data.Length, dimension), singular.Length)

            If rank < 1 Then Throw New InvalidOperationException("the PCA decomposition returned no usable component!")

            Dim components As Integer = SelectComponentCount(singular, rank, options)
            Dim u As Double()() = decomposition.U.ArrayPack()
            Dim v As Double()() = decomposition.V.ArrayPack()
            Dim scores As Double() = New Double(data.Length - 1) {}

            For i As Integer = 0 To data.Length - 1
                Dim reconstructed As Double() = New Double(dimension - 1) {}

                For component As Integer = 0 To components - 1
                    Dim coefficient As Double = u(i)(component) * singular(component)

                    For j As Integer = 0 To dimension - 1
                        reconstructed(j) += coefficient * v(j)(component)
                    Next
                Next

                Dim residual As Double = 0.0R

                For j As Integer = 0 To dimension - 1
                    Dim difference As Double = standardized(i)(j) - reconstructed(j)
                    residual += difference * difference
                Next

                scores(i) = residual
            Next

            Dim cutoff As Double = AnomalyValidation.ContaminationCutoff(scores, options.Contamination)
            Return New AnomalyResult(Me.Name, scores, cutoff)
        End Function

        ''' <summary>
        ''' 按固定个数或累计解释方差决定保留的主成分数（至少 1，最多 rank）。
        ''' </summary>
        Private Shared Function SelectComponentCount(singular As Double(), rank As Integer, options As AnomalyOptions) As Integer
            If options.PCAComponents > 0 Then Return std.Min(options.PCAComponents, rank)

            Dim total As Double = 0.0R

            For k As Integer = 0 To rank - 1
                total += singular(k) * singular(k)
            Next

            If total <= 0.0R Then Return 1

            Dim cumulative As Double = 0.0R

            For k As Integer = 0 To rank - 1
                cumulative += (singular(k) * singular(k)) / total

                If cumulative >= options.ExplainedVariance Then Return std.Max(1, std.Min(k + 1, rank))
            Next

            Return rank
        End Function
    End Class

End Namespace
