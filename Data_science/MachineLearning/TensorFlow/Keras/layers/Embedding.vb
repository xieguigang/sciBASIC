' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/layers/Embedding.vb
' /********************************************************************************/

Imports System.Text.Json.Nodes

Namespace Keras

    Namespace layers

        ''' <summary>
        ''' 嵌入查表层（对应 <c>keras.layers.Embedding</c>）。
        ''' </summary>
        ''' <remarks>
        ''' 输入是整数下标张量（因为本引擎只有双精度张量，下标以 <c>Double</c> 存储，
        ''' 读取时四舍五入）。输出形状为 <c>输入形状 + [output_dim]</c>。
        ''' </remarks>
        Public Class Embedding
            Inherits Layer

            Private ReadOnly _inputDim As Integer
            Private ReadOnly _outputDim As Integer
            Private ReadOnly _embeddingsInitializer As initializers.Initializer
            Private ReadOnly _embeddingsRegularizer As regularizers.Regularizer
            Private _embeddings As Weight

            ''' <summary>创建嵌入层。</summary>
            ''' <param name="inputDim">词表大小</param>
            ''' <param name="outputDim">嵌入维度</param>
            ''' <param name="embeddingsInitializer">嵌入矩阵初始化器（默认 U(-0.05, 0.05)）</param>
            ''' <param name="embeddingsRegularizer">嵌入矩阵正则化器</param>
            Public Sub New(inputDim As Integer, outputDim As Integer,
                           Optional embeddingsInitializer As Object = Nothing,
                           Optional embeddingsRegularizer As Object = Nothing)
                If inputDim <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(inputDim), "inputDim 必须为正数")
                End If

                If outputDim <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(outputDim), "outputDim 必须为正数")
                End If

                _inputDim = inputDim
                _outputDim = outputDim
                _embeddingsInitializer = LayerUtil.ResolveInitializer(
                    embeddingsInitializer, New initializers.RandomUniform(-0.05, 0.05))
                _embeddingsRegularizer = LayerUtil.ResolveRegularizer(embeddingsRegularizer)
            End Sub

            ''' <summary>词表大小。</summary>
            Public ReadOnly Property InputDim As Integer
                Get
                    Return _inputDim
                End Get
            End Property

            ''' <summary>嵌入维度。</summary>
            Public ReadOnly Property OutputDim As Integer
                Get
                    Return _outputDim
                End Get
            End Property

            ''' <summary>嵌入矩阵。</summary>
            Public ReadOnly Property Embeddings As Weight
                Get
                    Return _embeddings
                End Get
            End Property

            Protected Overrides Sub Build(inputShape As Integer())
                _embeddings = AddWeight("embeddings", {_inputDim, _outputDim},
                                        _embeddingsInitializer, _inputDim, _outputDim,
                                        _embeddingsRegularizer)
            End Sub

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Dim result(inputShape.Length) As Integer

                For i As Integer = 0 To inputShape.Length - 1
                    result(i) = inputShape(i)
                Next

                result(inputShape.Length) = _outputDim
                Return result
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim looked As Variable = ops.embedding_lookup(_embeddings, x.ToDoubles())
                Dim result(x.Rank) As Integer

                For i As Integer = 0 To x.Rank - 1
                    result(i) = x.Shape(i)
                Next

                result(x.Rank) = _outputDim
                Return ops.reshape(looked, result)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("input_dim") = JsonValue.Create(_inputDim)
                config("output_dim") = JsonValue.Create(_outputDim)
                config("embeddings_initializer") = LayerUtil.InitializerJson(_embeddingsInitializer)
                config("embeddings_regularizer") = LayerUtil.RegularizerJson(_embeddingsRegularizer)
                Return config
            End Function

        End Class

    End Namespace

End Namespace
