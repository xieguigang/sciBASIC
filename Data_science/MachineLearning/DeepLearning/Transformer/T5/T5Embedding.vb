' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5Embedding.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace Transformer.T5

    ''' <summary>T5 共享词嵌入（编码器/解码器/输出层共享同一张 <c>[vocab, d_model]</c> 矩阵）。</summary>
    Public Class T5Embedding

        Public Property Weights As Tensor

        Private ReadOnly _optimizer As Optimizer
        Private ReadOnly _dModel As Integer

        Public Sub New(vocabSize As Integer, dModel As Integer, Optional seed As Integer = 42)
            Weights = Tensor.Random(New Integer() {vocabSize, dModel}, -0.02, 0.02, seed)
            _optimizer = New Optimizer(Weights)
            _dModel = dModel
        End Sub

        ''' <summary>词表宽度。</summary>
        Public ReadOnly Property VocabularySize As Integer
            Get
                Return Weights.Shape(0)
            End Get
        End Property

        ''' <summary>把 <c>[B, S]</c> 的 token id 查表成 <c>[B, S, d_model]</c>。</summary>
        Public Function Forward(ids As Integer(,)) As Tensor
            Dim batch As Integer = ids.GetLength(0)
            Dim seqLen As Integer = ids.GetLength(1)
            Dim result As New Tensor(batch, seqLen, _dModel)
            Dim dst = result.Data
            Dim src = Weights.Data

            For b As Integer = 0 To batch - 1
                For t As Integer = 0 To seqLen - 1
                    Dim baseIndex = ids(b, t) * _dModel
                    Dim outIndex = (b * seqLen + t) * _dModel

                    For d As Integer = 0 To _dModel - 1
                        dst(outIndex + d) = src(baseIndex + d)
                    Next
                Next
            Next

            Call result.MarkHostModified()

            Return result
        End Function

        ''' <summary>把 <c>[B, S, d]</c> 的梯度散射回词表行。</summary>
        Public Sub Backward(dOut As Tensor, ids As Integer(,))
            Dim grad = _optimizer.Gradient.Data
            Dim src = dOut.Data
            Dim batch As Integer = dOut.Shape(0)
            Dim seqLen As Integer = dOut.Shape(1)

            For b As Integer = 0 To batch - 1
                For t As Integer = 0 To seqLen - 1
                    Dim inIndex = (b * seqLen + t) * _dModel

                    For d As Integer = 0 To _dModel - 1
                        grad(ids(b, t) * _dModel + d) += src(inIndex + d)
                    Next
                Next
            Next

            Call _optimizer.Gradient.MarkHostModified()
        End Sub

        ''' <summary>把输出层（与词嵌入共享权重）的梯度累加进来。</summary>
        Public Sub AccumulateWeightGradient(dShared As Tensor)
            Call TensorOps.Accumulate(_optimizer.Gradient, dShared)
        End Sub

        Public Sub ZeroGradients()
            _optimizer.ZeroGrad()
        End Sub

        Public Sub Update(learningRate As Double, updateStep As Integer)
            _optimizer.MakeTrainingStep(learningRate, updateStep, Weights)
        End Sub

    End Class

End Namespace
