' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/layers/Normalization.vb
'
'  BatchNormalization / LayerNormalization。全部用原语算子组合，
'  梯度由 tape 自动推导，不手写反向公式。
' /********************************************************************************/

Imports System.Text.Json.Nodes
Imports std = System.Math

Namespace Keras

    Namespace layers

        ''' <summary>批归一化层（对应 <c>keras.layers.BatchNormalization</c>）。</summary>
        ''' <remarks>
        ''' 只支持 channel-last（最后一个轴）。训练时用批统计量并更新滑动均值/方差，
        ''' 推理时使用滑动统计量；后两者是不可训练权重。
        ''' </remarks>
        Public Class BatchNormalization
            Inherits Layer

            Private ReadOnly _momentum As Double
            Private ReadOnly _epsilon As Double
            Private ReadOnly _center As Boolean
            Private ReadOnly _scale As Boolean
            Private ReadOnly _axis As Integer
            Private _gamma As Weight
            Private _beta As Weight
            Private _movingMean As Weight
            Private _movingVariance As Weight

            ''' <summary>创建批归一化层。</summary>
            ''' <param name="axis">归一化轴（只支持最后一维，传 <c>-1</c>）</param>
            ''' <param name="momentum">滑动统计量动量</param>
            ''' <param name="epsilon">数值稳定项</param>
            ''' <param name="center">是否使用 beta</param>
            ''' <param name="scale">是否使用 gamma</param>
            Public Sub New(Optional axis As Integer = -1,
                           Optional momentum As Double = 0.99,
                           Optional epsilon As Double = 0.001,
                           Optional center As Boolean = True,
                           Optional scale As Boolean = True)
                If axis <> -1 Then
                    Throw New NotSupportedException("BatchNormalization 目前只支持 axis=-1（channel-last）")
                End If

                _axis = axis
                _momentum = momentum
                _epsilon = epsilon
                _center = center
                _scale = scale
            End Sub

            ''' <summary>滑动统计量动量。</summary>
            Public ReadOnly Property Momentum As Double
                Get
                    Return _momentum
                End Get
            End Property

            ''' <summary>数值稳定项。</summary>
            Public ReadOnly Property Epsilon As Double
                Get
                    Return _epsilon
                End Get
            End Property

            ''' <summary>缩放权重 gamma。</summary>
            Public ReadOnly Property Gamma As Weight
                Get
                    Return _gamma
                End Get
            End Property

            ''' <summary>平移权重 beta。</summary>
            Public ReadOnly Property Beta As Weight
                Get
                    Return _beta
                End Get
            End Property

            ''' <summary>滑动均值。</summary>
            Public ReadOnly Property MovingMean As Weight
                Get
                    Return _movingMean
                End Get
            End Property

            ''' <summary>滑动方差。</summary>
            Public ReadOnly Property MovingVariance As Weight
                Get
                    Return _movingVariance
                End Get
            End Property

            Protected Overrides Sub Build(inputShape As Integer())
                If inputShape.Length < 2 Then
                    Throw New ArgumentException(
                        $"BatchNormalization 需要至少二维输入，实际为 [{String.Join(", ", inputShape)}]")
                End If

                Dim channels As Integer = inputShape(inputShape.Length - 1)

                If channels <= 0 Then
                    Throw New ArgumentException("BatchNormalization 无法推断通道数，请先完成前向构建")
                End If

                If _scale Then
                    _gamma = AddWeight("gamma", {channels}, New initializers.Ones(), channels, channels)
                End If

                If _center Then
                    _beta = AddWeight("beta", {channels}, New initializers.Zeros(), channels, channels)
                End If

                _movingMean = AddWeight("moving_mean", {channels}, New initializers.Zeros(),
                                        channels, channels, Nothing, trainable:=False)
                _movingVariance = AddWeight("moving_variance", {channels}, New initializers.Ones(),
                                            channels, channels, Nothing, trainable:=False)
            End Sub

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Return CType(inputShape.Clone(), Integer())
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim channels As Integer = x.Shape(x.Rank - 1)
                Dim rows As Integer = x.Length \ channels
                Dim matrix As Variable = ops.reshape(x, rows, channels)
                Dim mean As Variable
                Dim variance As Variable

                If Me.IsTraining Then
                    mean = ops.mean(matrix, 0, keepdims:=True)
                    variance = ops.mean(ops.square(ops.subtract(matrix, mean)), 0, keepdims:=True)
                    Call UpdateMovingStatistics(mean.ToDoubles(), variance.ToDoubles())
                Else
                    mean = _movingMean
                    variance = _movingVariance
                End If

                Dim normalized As Variable = ops.divide(
                    ops.subtract(matrix, mean),
                    ops.sqrt(ops.add(variance, _epsilon)))

                If _scale Then
                    normalized = ops.multiply(normalized, _gamma)
                End If

                If _center Then
                    normalized = ops.add(normalized, _beta)
                End If

                Return ops.reshape(normalized, x.Shape)
            End Function

            Private Sub UpdateMovingStatistics(batchMean As Double(), batchVariance As Double())
                Dim momentums As Double() = _movingMean.ToDoubles()
                Dim variances As Double() = _movingVariance.ToDoubles()
                Dim updatedMean(momentums.Length - 1) As Double
                Dim updatedVariance(variances.Length - 1) As Double

                For i As Integer = 0 To momentums.Length - 1
                    updatedMean(i) = _momentum * momentums(i) + (1.0 - _momentum) * batchMean(i)
                    updatedVariance(i) = _momentum * variances(i) + (1.0 - _momentum) * batchVariance(i)
                Next

                Call _movingMean.CopyFromDoubles(updatedMean)
                Call _movingVariance.CopyFromDoubles(updatedVariance)
            End Sub

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("axis") = JsonValue.Create(_axis)
                config("momentum") = JsonValue.Create(_momentum)
                config("epsilon") = JsonValue.Create(_epsilon)
                config("center") = JsonValue.Create(_center)
                config("scale") = JsonValue.Create(_scale)
                Return config
            End Function

        End Class

        ''' <summary>层归一化（对应 <c>keras.layers.LayerNormalization</c>）。</summary>
        Public Class LayerNormalization
            Inherits Layer

            Private ReadOnly _epsilon As Double
            Private ReadOnly _center As Boolean
            Private ReadOnly _scale As Boolean
            Private ReadOnly _axis As Integer
            Private _gamma As Weight
            Private _beta As Weight

            ''' <summary>创建层归一化。</summary>
            ''' <param name="axis">归一化轴（只支持最后一维，传 <c>-1</c>）</param>
            ''' <param name="epsilon">数值稳定项</param>
            ''' <param name="center">是否使用 beta</param>
            ''' <param name="scale">是否使用 gamma</param>
            Public Sub New(Optional axis As Integer = -1,
                           Optional epsilon As Double = 0.001,
                           Optional center As Boolean = True,
                           Optional scale As Boolean = True)
                If axis <> -1 Then
                    Throw New NotSupportedException("LayerNormalization 目前只支持 axis=-1（最后一维）")
                End If

                _axis = axis
                _epsilon = epsilon
                _center = center
                _scale = scale
            End Sub

            ''' <summary>数值稳定项。</summary>
            Public ReadOnly Property Epsilon As Double
                Get
                    Return _epsilon
                End Get
            End Property

            ''' <summary>缩放权重 gamma。</summary>
            Public ReadOnly Property Gamma As Weight
                Get
                    Return _gamma
                End Get
            End Property

            ''' <summary>平移权重 beta。</summary>
            Public ReadOnly Property Beta As Weight
                Get
                    Return _beta
                End Get
            End Property

            Protected Overrides Sub Build(inputShape As Integer())
                Dim size As Integer = inputShape(inputShape.Length - 1)

                If size <= 0 Then
                    Throw New ArgumentException("LayerNormalization 无法推断归一化维度")
                End If

                If _scale Then
                    _gamma = AddWeight("gamma", {size}, New initializers.Ones(), size, size)
                End If

                If _center Then
                    _beta = AddWeight("beta", {size}, New initializers.Zeros(), size, size)
                End If
            End Sub

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Return CType(inputShape.Clone(), Integer())
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim size As Integer = x.Shape(x.Rank - 1)
                Dim rows As Integer = x.Length \ size
                Dim matrix As Variable = ops.reshape(x, rows, size)
                Dim mean As Variable = ops.mean(matrix, 1, keepdims:=True)
                Dim centered As Variable = ops.subtract(matrix, mean)
                Dim variance As Variable = ops.mean(ops.square(centered), 1, keepdims:=True)
                Dim normalized As Variable = ops.divide(centered, ops.sqrt(ops.add(variance, _epsilon)))

                If _scale Then
                    normalized = ops.multiply(normalized, _gamma)
                End If

                If _center Then
                    normalized = ops.add(normalized, _beta)
                End If

                Return ops.reshape(normalized, x.Shape)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("axis") = JsonValue.Create(_axis)
                config("epsilon") = JsonValue.Create(_epsilon)
                config("center") = JsonValue.Create(_center)
                config("scale") = JsonValue.Create(_scale)
                Return config
            End Function

        End Class

    End Namespace

End Namespace
