' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Conv.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace nn

    ''' <summary>
    ''' 二维卷积层。权重形状与 PyTorch 一致：<c>[out_channels, in_channels, kH, kW]</c>。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 输入 / 输出采用后端的 <b>channel-last</b> 布局 <c>[N, H, W, C]</c>（与 <c>CNN.DataBlock</c> 同构），
    ''' 而 PyTorch 用 <c>[N, C, H, W]</c>。层内部会做一次卷积核重排，因此
    ''' <c>weight</c> 可以从 <c>.pt</c> 直接灌入；但调用方需要自行把输入特征图转成 channel-last。
    ''' </para>
    ''' <para>
    ''' 只支持 4 维输入；3 维（无 batch）输入会抛出明确异常，而不是静默算错。
    ''' </para>
    ''' </remarks>
    Public Class Conv2d
        Inherits [Module]

        ''' <summary>输入通道数。</summary>
        Public ReadOnly Property InChannels As Integer

        ''' <summary>输出通道数。</summary>
        Public ReadOnly Property OutChannels As Integer

        ''' <summary>卷积核尺寸 <c>[kH, kW]</c>。</summary>
        Public ReadOnly Property KernelSize As Integer()

        ''' <summary>步长。</summary>
        Public ReadOnly Property Stride As Integer

        ''' <summary>零填充宽度。</summary>
        Public ReadOnly Property Padding As Integer

        ''' <summary>卷积核，形状 <c>[out, in, kH, kW]</c>。</summary>
        Public ReadOnly Property Weight As Parameter

        ''' <summary>偏置，形状 <c>[out]</c>；不使用偏置时为 <c>Nothing</c>。</summary>
        Public ReadOnly Property Bias As Parameter

        ''' <summary>用方形卷积核创建卷积层。</summary>
        ''' <param name="inChannels">输入通道数</param>
        ''' <param name="outChannels">输出通道数</param>
        ''' <param name="kernelSize">卷积核边长</param>
        ''' <param name="stride">步长</param>
        ''' <param name="padding">零填充宽度</param>
        ''' <param name="useBias">是否使用偏置</param>
        Public Sub New(inChannels As Integer, outChannels As Integer, kernelSize As Integer,
                       Optional stride As Integer = 1, Optional padding As Integer = 0,
                       Optional useBias As Boolean = True)
            Me.New(inChannels, outChannels, {kernelSize, kernelSize}, stride, padding, useBias)
        End Sub

        ''' <summary>创建卷积层。</summary>
        ''' <param name="inChannels">输入通道数</param>
        ''' <param name="outChannels">输出通道数</param>
        ''' <param name="kernelSize">卷积核尺寸 <c>[kH, kW]</c></param>
        ''' <param name="stride">步长</param>
        ''' <param name="padding">零填充宽度</param>
        ''' <param name="useBias">是否使用偏置</param>
        Public Sub New(inChannels As Integer, outChannels As Integer, kernelSize As Integer(),
                       Optional stride As Integer = 1, Optional padding As Integer = 0,
                       Optional useBias As Boolean = True)
            If inChannels <= 0 OrElse outChannels <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(inChannels),
                    $"通道数必须为正数（{inChannels}, {outChannels}）")
            End If

            If kernelSize Is Nothing OrElse kernelSize.Length <> 2 Then
                Throw New ArgumentException("卷积核尺寸必须是 [kH, kW]", NameOf(kernelSize))
            End If

            If stride <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(stride), $"步长必须为正数：{stride}")
            End If

            Me.InChannels = inChannels
            Me.OutChannels = outChannels
            Me.KernelSize = CType(kernelSize.Clone(), Integer())
            Me.Stride = stride
            Me.Padding = padding

            Dim fanIn As Integer = inChannels * KernelSize(0) * KernelSize(1)
            Dim bound As Double = 1.0 / std.Sqrt(fanIn)

            Me.Weight = New Parameter(
                Torch.RandUniform({outChannels, inChannels, KernelSize(0), KernelSize(1)}, -bound, bound),
                "weight")
            Call RegisterParameter("weight", Me.Weight)

            If useBias Then
                Me.Bias = New Parameter(Torch.RandUniform({outChannels}, -bound, bound), "bias")
                Call RegisterParameter("bias", Me.Bias)
            End If
        End Sub

        ''' <summary>二维卷积（channel-last 输入）。</summary>
        ''' <param name="x">输入，形状 <c>[N, H, W, C]</c></param>
        Public Overrides Function Forward(x As Variable) As Variable
            If x.Rank <> 4 Then
                Throw New ArgumentException(
                    $"Conv2d 需要 4 维输入 [N, H, W, C]，实际为 [{String.Join(", ", x.Shape)}]")
            End If

            If x.Shape(3) <> InChannels Then
                Throw New ArgumentException(
                    $"Conv2d 期望 {InChannels} 个输入通道，实际为 {x.Shape(3)}（输入形状 [{String.Join(", ", x.Shape)}]）")
            End If

            Return Functions.Conv2D(x, Me.Weight, Me.Bias, Stride, Padding)
        End Function

    End Class

    ''' <summary>二维最大池化层（channel-last 输入 <c>[N, H, W, C]</c>）。</summary>
    Public Class MaxPool2d
        Inherits [Module]

        ''' <summary>窗口边长。</summary>
        Public ReadOnly Property KernelSize As Integer

        ''' <summary>步长；0 表示等于窗口边长。</summary>
        Public ReadOnly Property Stride As Integer

        ''' <summary>零填充宽度。</summary>
        Public ReadOnly Property Padding As Integer

        ''' <summary>创建最大池化层。</summary>
        ''' <param name="kernelSize">窗口边长</param>
        ''' <param name="stride">步长；0 表示等于窗口边长</param>
        ''' <param name="padding">零填充宽度</param>
        Public Sub New(kernelSize As Integer, Optional stride As Integer = 0, Optional padding As Integer = 0)
            If kernelSize <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(kernelSize), $"窗口边长必须为正数：{kernelSize}")
            End If

            Me.KernelSize = kernelSize
            Me.Stride = stride
            Me.Padding = padding
        End Sub

        ''' <summary>最大池化。</summary>
        ''' <param name="x">输入，形状 <c>[N, H, W, C]</c></param>
        Public Overrides Function Forward(x As Variable) As Variable
            If x.Rank <> 4 Then
                Throw New ArgumentException(
                    $"MaxPool2d 需要 4 维输入 [N, H, W, C]，实际为 [{String.Join(", ", x.Shape)}]")
            End If

            Return Functions.MaxPool2D(x, KernelSize, Stride, Padding)
        End Function

    End Class

End Namespace
