' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Normalization.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace nn

    ''' <summary>
    ''' 层归一化（对应 <c>nn.LayerNorm</c>）：对最后若干维做标准化，再做仿射变换。
    ''' </summary>
    ''' <remarks>
    ''' <c>weight</c> / <c>bias</c> 的形状是 <see cref="NormalizedShape"/>，与 PyTorch 一致；
    ''' 内部按行主序把它展开成一维使用，因此多维 normalized shape 也能正确对应。
    ''' </remarks>
    Public Class LayerNorm
        Inherits [Module]

        ''' <summary>被归一化的尾部形状。</summary>
        Public ReadOnly Property NormalizedShape As Integer()

        ''' <summary>数值稳定项。</summary>
        Public Property Eps As Double = 1.0E-05

        ''' <summary>是否使用仿射参数。</summary>
        Public ReadOnly Property ElementwiseAffine As Boolean

        ''' <summary>缩放参数，形状 <see cref="NormalizedShape"/>。</summary>
        Public ReadOnly Property Weight As Parameter

        ''' <summary>平移参数，形状 <see cref="NormalizedShape"/>。</summary>
        Public ReadOnly Property Bias As Parameter

        ''' <summary>创建层归一化。</summary>
        ''' <param name="normalizedShape">被归一化的尾部形状</param>
        ''' <param name="eps">数值稳定项</param>
        ''' <param name="elementwiseAffine">是否使用仿射参数</param>
        Public Sub New(normalizedShape As Integer(), Optional eps As Double = 1.0E-05,
                       Optional elementwiseAffine As Boolean = True)
            If normalizedShape Is Nothing OrElse normalizedShape.Length = 0 Then
                Throw New ArgumentException("归一化形状不能为空", NameOf(normalizedShape))
            End If

            Me.NormalizedShape = CType(normalizedShape.Clone(), Integer())
            Me.Eps = eps
            Me.ElementwiseAffine = elementwiseAffine

            If elementwiseAffine Then
                Me.Weight = New Parameter(Tensor.Ones(Me.NormalizedShape), "weight")
                Me.Bias = New Parameter(Tensor.Zeros(Me.NormalizedShape), "bias")

                Call RegisterParameter("weight", Me.Weight)
                Call RegisterParameter("bias", Me.Bias)
            End If
        End Sub

        ''' <summary>层归一化。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.LayerNorm(x, Me.Weight, Me.Bias, Me.NormalizedShape, Eps)
        End Function

    End Class

End Namespace
