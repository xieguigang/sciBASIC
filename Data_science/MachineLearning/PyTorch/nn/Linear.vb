' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Linear.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace nn

    ''' <summary>
    ''' 全连接层 <c>y = x · Wᵀ + b</c>，权重布局与 PyTorch 一致：<c>W [out, in]</c>。
    ''' </summary>
    ''' <remarks>
    ''' 初始化采用与 <c>nn.Linear</c> 默认值相同的均匀分布
    ''' <c>U(-1/√fan_in, 1/√fan_in)</c>，因此从 <c>torch.save</c> 载入权重之前的行为也可复现。
    ''' </remarks>
    Public Class Linear
        Inherits [Module]

        ''' <summary>输入特征数。</summary>
        Public ReadOnly Property InFeatures As Integer

        ''' <summary>输出特征数。</summary>
        Public ReadOnly Property OutFeatures As Integer

        ''' <summary>权重，形状 <c>[out, in]</c>。</summary>
        Public ReadOnly Property Weight As Parameter

        ''' <summary>偏置，形状 <c>[out]</c>；不使用偏置时为 <c>Nothing</c>。</summary>
        Public ReadOnly Property Bias As Parameter

        ''' <summary>创建全连接层。</summary>
        ''' <param name="inFeatures">输入特征数</param>
        ''' <param name="outFeatures">输出特征数</param>
        ''' <param name="useBias">是否使用偏置</param>
        Public Sub New(inFeatures As Integer, outFeatures As Integer, Optional useBias As Boolean = True)
            If inFeatures <= 0 OrElse outFeatures <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(inFeatures),
                    $"特征数必须为正数（in={inFeatures}, out={outFeatures}）")
            End If

            Me.InFeatures = inFeatures
            Me.OutFeatures = outFeatures

            Dim bound As Double = 1.0 / std.Sqrt(inFeatures)

            Me.Weight = New Parameter(Torch.RandUniform({outFeatures, inFeatures}, -bound, bound), "weight")
            Call RegisterParameter("weight", Me.Weight)

            If useBias Then
                Me.Bias = New Parameter(Torch.RandUniform({outFeatures}, -bound, bound), "bias")
                Call RegisterParameter("bias", Me.Bias)
            End If
        End Sub

        ''' <summary>前向：<c>x · Wᵀ + b</c>。</summary>
        ''' <param name="x">输入，形状 <c>[batch, in]</c>（也接受一维 <c>[in]</c>）</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Dim isVector As Boolean = x.Rank = 1
            Dim value As Variable = If(isVector, Functions.Reshape(x, {1, InFeatures}), x)

            If value.Shape(1) <> InFeatures Then
                Throw New ArgumentException(
                    $"Linear 期望最后一维为 {InFeatures}，实际为 [{String.Join(", ", x.Shape)}]")
            End If

            Dim result As Variable = Functions.MatMul(value, Functions.Transpose(Me.Weight))

            If Me.Bias IsNot Nothing Then
                result = Functions.Add(result, Me.Bias)
            End If

            If isVector Then
                result = Functions.Reshape(result, {OutFeatures})
            End If

            Return result
        End Function

    End Class

End Namespace
