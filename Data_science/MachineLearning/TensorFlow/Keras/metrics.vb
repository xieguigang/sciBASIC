' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/metrics.vb
'
'  训练/评估指标。指标只读数值张量，不参与梯度。
' /********************************************************************************/

Namespace Keras
    Public Module metrics

    ''' <summary>
    ''' 指标基类（对应 <c>keras.metrics.Metric</c>）。
    ''' </summary>
    ''' <remarks>
    ''' 每个 epoch 开始时会调用 <see cref="ResetState"/>；逐批 <see cref="UpdateState"/> 累积状态，
    ''' <see cref="Result"/> 返回当前累计值。Model 负责把多批结果写入日志。
    ''' </remarks>
    Public MustInherit Class Metric

        ''' <summary>指标名（日志键）。</summary>
        Public MustOverride ReadOnly Property Name As String

        ''' <summary>用一批数据更新内部状态。</summary>
        Public MustOverride Sub UpdateState(yTrue As Tensor, yPred As Tensor)

        ''' <summary>当前累计结果。</summary>
        Public MustOverride Function Result() As Double

        ''' <summary>清空状态。</summary>
        Public MustOverride Sub ResetState()

        Public Overrides Function ToString() As String
            Return Name
        End Function

    End Class

    ''' <summary>累加均值指标。</summary>
    Public Class MeanMetric
        Inherits Metric

        Private _sum As Double
        Private _count As Double

        Public Overrides ReadOnly Property Name As String
            Get
                Return "mean"
            End Get
        End Property

        Public Overrides Sub UpdateState(yTrue As Tensor, yPred As Tensor)
            Dim data As Double() = yPred.Data

            For i As Integer = 0 To data.Length - 1
                _sum += data(i)
            Next

            _count += data.Length
        End Sub

        Public Overrides Function Result() As Double
            If _count = 0 Then
                Return 0.0
            End If

            Return _sum / _count
        End Function

        Public Overrides Sub ResetState()
            _sum = 0.0
            _count = 0.0
        End Sub

    End Class

    ''' <summary>均方误差指标。</summary>
    Public Class MeanSquaredErrorMetric
        Inherits Metric

        Private _sum As Double
        Private _count As Double

        Public Overrides ReadOnly Property Name As String
            Get
                Return "mean_squared_error"
            End Get
        End Property

        Public Overrides Sub UpdateState(yTrue As Tensor, yPred As Tensor)
            Dim target As Double() = yTrue.Data
            Dim predicted As Double() = yPred.Data
            Dim n As Integer = target.Length

            If n <> predicted.Length Then
                Throw New ArgumentException(
                    $"指标的标签数 {n} 与预测元素数 {predicted.Length} 不一致")
            End If

            For i As Integer = 0 To n - 1
                Dim diff As Double = predicted(i) - target(i)
                _sum += diff * diff
            Next

            _count += n
        End Sub

        Public Overrides Function Result() As Double
            If _count = 0 Then
                Return 0.0
            End If

            Return _sum / _count
        End Function

        Public Overrides Sub ResetState()
            _sum = 0.0
            _count = 0.0
        End Sub

    End Class

    ''' <summary>平均绝对误差指标。</summary>
    Public Class MeanAbsoluteErrorMetric
        Inherits Metric

        Private _sum As Double
        Private _count As Double

        Public Overrides ReadOnly Property Name As String
            Get
                Return "mean_absolute_error"
            End Get
        End Property

        Public Overrides Sub UpdateState(yTrue As Tensor, yPred As Tensor)
            Dim target As Double() = yTrue.Data
            Dim predicted As Double() = yPred.Data
            Dim n As Integer = target.Length

            If n <> predicted.Length Then
                Throw New ArgumentException(
                    $"指标的标签数 {n} 与预测元素数 {predicted.Length} 不一致")
            End If

            For i As Integer = 0 To n - 1
                _sum += System.Math.Abs(predicted(i) - target(i))
            Next

            _count += n
        End Sub

        Public Overrides Function Result() As Double
            If _count = 0 Then
                Return 0.0
            End If

            Return _sum / _count
        End Function

        Public Overrides Sub ResetState()
            _sum = 0.0
            _count = 0.0
        End Sub

    End Class

    ''' <summary>稀疏标签分类准确率（标签为整数下标）。</summary>
    Public Class Accuracy
        Inherits Metric

        Private _correct As Double
        Private _count As Double

        Public Overrides ReadOnly Property Name As String
            Get
                Return "accuracy"
            End Get
        End Property

        Public Overrides Sub UpdateState(yTrue As Tensor, yPred As Tensor)
            Dim labels As Double() = yTrue.Data
            Dim cols As Integer = yPred.Shape(yPred.Rank - 1)
            Dim rows As Integer = yPred.Length \ cols

            If labels.Length <> rows Then
                Throw New ArgumentException($"标签数 {labels.Length} 与预测行数 {rows} 不一致")
            End If

            Dim predicted As Integer() = KerasBackend.ArgMaxLastAxis(yPred.Data, cols)

            For r As Integer = 0 To rows - 1
                If predicted(r) = CInt(System.Math.Round(labels(r))) Then
                    _correct += 1.0
                End If
            Next

            _count += rows
        End Sub

        Public Overrides Function Result() As Double
            If _count = 0 Then
                Return 0.0
            End If

            Return _correct / _count
        End Function

        Public Overrides Sub ResetState()
            _correct = 0.0
            _count = 0.0
        End Sub

    End Class

    ''' <summary>one-hot 标签分类准确率。</summary>
    Public Class CategoricalAccuracy
        Inherits Metric

        Private _correct As Double
        Private _count As Double

        Public Overrides ReadOnly Property Name As String
            Get
                Return "categorical_accuracy"
            End Get
        End Property

        Public Overrides Sub UpdateState(yTrue As Tensor, yPred As Tensor)
            Dim cols As Integer = yPred.Shape(yPred.Rank - 1)
            Dim rows As Integer = yPred.Length \ cols
            Dim expected As Integer() = KerasBackend.ArgMaxLastAxis(yTrue.Data, yTrue.Shape(yTrue.Rank - 1))
            Dim predicted As Integer() = KerasBackend.ArgMaxLastAxis(yPred.Data, cols)

            For r As Integer = 0 To rows - 1
                If expected(r) = predicted(r) Then
                    _correct += 1.0
                End If
            Next

            _count += rows
        End Sub

        Public Overrides Function Result() As Double
            If _count = 0 Then
                Return 0.0
            End If

            Return _correct / _count
        End Function

        Public Overrides Sub ResetState()
            _correct = 0.0
            _count = 0.0
        End Sub

    End Class

    ''' <summary>二分类准确率（按阈值判定）。</summary>
    Public Class BinaryAccuracy
        Inherits Metric

        Private ReadOnly _threshold As Double
        Private _correct As Double
        Private _count As Double

        ''' <summary>创建二分类准确率指标。</summary>
        ''' <param name="threshold">判定阈值</param>
        Public Sub New(Optional threshold As Double = 0.5)
            _threshold = threshold
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "binary_accuracy"
            End Get
        End Property

        Public Overrides Sub UpdateState(yTrue As Tensor, yPred As Tensor)
            Dim target As Double() = yTrue.Data
            Dim predicted As Double() = yPred.Data
            Dim n As Integer = target.Length

            If n <> predicted.Length Then
                Throw New ArgumentException(
                    $"指标的标签数 {n} 与预测元素数 {predicted.Length} 不一致")
            End If

            For i As Integer = 0 To n - 1
                Dim expected As Boolean = System.Math.Round(target(i)) >= 1.0
                Dim actual As Boolean = predicted(i) >= _threshold

                If expected = actual Then
                    _correct += 1.0
                End If
            Next

            _count += n
        End Sub

        Public Overrides Function Result() As Double
            If _count = 0 Then
                Return 0.0
            End If

            Return _correct / _count
        End Function

        Public Overrides Sub ResetState()
            _correct = 0.0
            _count = 0.0
        End Sub

    End Class


        ''' <summary>按名字取指标。</summary>
        Public Function create(name As String) As Metric
            Select Case name.Replace("-", "_").Trim().ToLowerInvariant()
                Case "accuracy", "acc", "sparse_categorical_accuracy"
                    Return New Accuracy()
                Case "categorical_accuracy"
                    Return New CategoricalAccuracy()
                Case "binary_accuracy"
                    Return New BinaryAccuracy()
                Case "mean_squared_error", "mse"
                    Return New MeanSquaredErrorMetric()
                Case "mean_absolute_error", "mae"
                    Return New MeanAbsoluteErrorMetric()
                Case "mean"
                    Return New MeanMetric()
                Case Else
                    Throw New ArgumentException($"未知的指标：{name}")
            End Select
        End Function

    End Module

End Namespace
