' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\functional.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace nn

    ''' <summary>
    ''' 无状态的函数式接口（对应 <c>torch.nn.functional</c>）：直接作用于 <see cref="Variable"/>，
    ''' 不持有参数。
    ''' </summary>
    Public Module functional

#Region "线性与激活"

        ''' <summary>全连接：<c>x · Wᵀ + b</c>。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="weight">权重 <c>[out, in]</c></param>
        ''' <param name="bias">偏置 <c>[out]</c>；可为 Nothing</param>
        Public Function linear(x As Variable, weight As Variable, Optional bias As Variable = Nothing) As Variable
            Dim result As Variable = Functions.MatMul(x, Functions.Transpose(weight))

            If bias IsNot Nothing Then
                result = Functions.Add(result, bias)
            End If

            Return result
        End Function

        ''' <summary>ReLU。</summary>
        Public Function relu(x As Variable) As Variable
            Return Functions.Relu(x)
        End Function

        ''' <summary>LeakyReLU。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="negativeSlope">负半轴斜率</param>
        Public Function leaky_relu(x As Variable, Optional negativeSlope As Double = 0.01) As Variable
            Return Functions.LeakyRelu(x, negativeSlope)
        End Function

        ''' <summary>ELU。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="alpha">负半轴缩放系数</param>
        Public Function elu(x As Variable, Optional alpha As Double = 1.0) As Variable
            Return Functions.Elu(x, alpha)
        End Function

        ''' <summary>GELU（tanh 近似）。</summary>
        Public Function gelu(x As Variable) As Variable
            Return Functions.Gelu(x)
        End Function

        ''' <summary>Sigmoid。</summary>
        Public Function sigmoid(x As Variable) As Variable
            Return Functions.Sigmoid(x)
        End Function

        ''' <summary>双曲正切。</summary>
        Public Function tanh(x As Variable) As Variable
            Return Functions.Tanh(x)
        End Function

        ''' <summary>Softmax。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="axis">归一化轴</param>
        Public Function softmax(x As Variable, Optional axis As Integer = -1) As Variable
            Return Functions.Softmax(x, axis)
        End Function

        ''' <summary>LogSoftmax。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="axis">归一化轴</param>
        Public Function log_softmax(x As Variable, Optional axis As Integer = -1) As Variable
            Return Functions.LogSoftmax(x, axis)
        End Function

#End Region

#Region "正则化与形状"

        ''' <summary>Dropout（inverted）。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="p">丢弃概率</param>
        ''' <param name="training">是否训练模式</param>
        Public Function dropout(x As Variable, Optional p As Double = 0.5,
                                Optional training As Boolean = True) As Variable
            If Not training OrElse p <= 0.0 Then
                Return x
            End If

            If p >= 1.0 Then
                Throw New ArgumentOutOfRangeException(NameOf(p), $"丢弃概率必须落在 [0, 1) 内：{p}")
            End If

            Dim keep As Double = 1.0 - p
            Dim mask(x.Length - 1) As Double

            For i As Integer = 0 To mask.Length - 1
                mask(i) = If(Torch.NextDouble() < keep, 1.0 / keep, 0.0)
            Next

            Return Functions.Multiply(x, New Variable(Tensor.Wrap(mask, x.Shape)))
        End Function

        ''' <summary>展平。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="startDim">起始维</param>
        ''' <param name="endDim">结束维</param>
        Public Function flatten(x As Variable, Optional startDim As Integer = 1,
                                Optional endDim As Integer = -1) As Variable
            Return Functions.Reshape(x, FlattenLayer.ResolveShape(x, startDim, endDim))
        End Function

        ''' <summary>层归一化。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="gamma">缩放参数</param>
        ''' <param name="beta">平移参数</param>
        ''' <param name="normalizedShape">被归一化的尾部形状</param>
        ''' <param name="eps">数值稳定项</param>
        Public Function layer_norm(x As Variable, gamma As Variable, beta As Variable,
                                   normalizedShape As Integer(), Optional eps As Double = 1.0E-05) As Variable
            Return Functions.LayerNorm(x, gamma, beta, normalizedShape, eps)
        End Function

        ''' <summary>嵌入查表。</summary>
        ''' <param name="weight">嵌入矩阵 <c>[num, dim]</c></param>
        ''' <param name="indices">整数下标</param>
        Public Function embedding(weight As Variable, indices As Integer()) As Variable
            Return Functions.Embedding(weight, indices)
        End Function

#End Region

#Region "卷积"

        ''' <summary>二维卷积。</summary>
        ''' <param name="x">输入 <c>[N, H, W, C]</c></param>
        ''' <param name="weight">卷积核 <c>[out, in, kH, kW]</c></param>
        ''' <param name="bias">偏置 <c>[out]</c></param>
        ''' <param name="stride">步长</param>
        ''' <param name="padding">零填充宽度</param>
        Public Function conv2d(x As Variable, weight As Variable, Optional bias As Variable = Nothing,
                               Optional stride As Integer = 1, Optional padding As Integer = 0) As Variable
            Return Functions.Conv2D(x, weight, bias, stride, padding)
        End Function

        ''' <summary>二维最大池化。</summary>
        ''' <param name="x">输入 <c>[N, H, W, C]</c></param>
        ''' <param name="kernelSize">窗口边长</param>
        ''' <param name="stride">步长（0 表示等于窗口边长）</param>
        ''' <param name="padding">零填充宽度</param>
        Public Function max_pool2d(x As Variable, kernelSize As Integer, Optional stride As Integer = 0,
                                   Optional padding As Integer = 0) As Variable
            Return Functions.MaxPool2D(x, kernelSize, stride, padding)
        End Function

#End Region

#Region "损失"

        ''' <summary>交叉熵。</summary>
        ''' <param name="logits">logits <c>[N, C]</c></param>
        ''' <param name="labels">类别下标</param>
        ''' <param name="reduction"><c>mean</c> 或 <c>sum</c></param>
        Public Function cross_entropy(logits As Variable, labels As Integer(),
                                      Optional reduction As String = "mean") As Variable
            Return Functions.CrossEntropy(logits, labels, reduction)
        End Function

        ''' <summary>均方误差。</summary>
        ''' <param name="prediction">预测值</param>
        ''' <param name="target">目标值</param>
        ''' <param name="reduction"><c>mean</c> 或 <c>sum</c></param>
        Public Function mse_loss(prediction As Variable, target As Variable,
                                 Optional reduction As String = "mean") As Variable
            Return Functions.MseLoss(prediction, target, reduction)
        End Function

#End Region

    End Module

End Namespace
