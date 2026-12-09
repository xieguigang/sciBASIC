' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Embedding.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace nn

    ''' <summary>
    ''' 嵌入查表层（对应 <c>nn.Embedding</c>）：权重形状 <c>[num_embeddings, embedding_dim]</c>。
    ''' </summary>
    ''' <remarks>
    ''' 输入是一个只承载<b>整数下标</b>的 <see cref="Variable"/>（数值会被四舍五入取整），
    ''' 因为框架的张量统一存放双精度，没有独立的整数张量类型。
    ''' </remarks>
    Public Class Embedding
        Inherits [Module]

        ''' <summary>词表大小。</summary>
        Public ReadOnly Property NumEmbeddings As Integer

        ''' <summary>每个词向量的长度。</summary>
        Public ReadOnly Property EmbeddingDim As Integer

        ''' <summary>嵌入矩阵，形状 <c>[num_embeddings, embedding_dim]</c>。</summary>
        Public ReadOnly Property Weight As Parameter

        ''' <summary>创建嵌入层。</summary>
        ''' <param name="numEmbeddings">词表大小</param>
        ''' <param name="embeddingDim">词向量长度</param>
        Public Sub New(numEmbeddings As Integer, embeddingDim As Integer)
            If numEmbeddings <= 0 OrElse embeddingDim <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(numEmbeddings),
                    $"词表大小与向量长度必须为正数（{numEmbeddings}, {embeddingDim}）")
            End If

            Me.NumEmbeddings = numEmbeddings
            Me.EmbeddingDim = embeddingDim

            ' 与 nn.Embedding 一致：N(0, 1)
            Me.Weight = New Parameter(Torch.RandNormal({numEmbeddings, embeddingDim}), "weight")
            Call RegisterParameter("weight", Me.Weight)
        End Sub

        ''' <summary>按输入中的整数下标查表。</summary>
        ''' <param name="x">承载整数下标的张量（任意形状）</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Dim indices(x.Length - 1) As Integer
            Dim source As Double() = x.Data.Data

            For i As Integer = 0 To source.Length - 1
                indices(i) = CInt(System.Math.Round(source(i)))
            Next

            Dim result As Variable = Functions.Embedding(Me.Weight, indices)

            If x.Length = 1 Then
                Return Functions.Reshape(result, {EmbeddingDim})
            End If

            Dim shape As Integer() = CType(x.Shape.Clone(), Integer())
            shape(shape.Length - 1) = EmbeddingDim

            Return Functions.Reshape(result, shape)
        End Function

    End Class

End Namespace
