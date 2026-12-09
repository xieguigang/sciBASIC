' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Activations.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd

Namespace nn

    ''' <summary>ReLU 激活层。</summary>
    Public Class ReLU
        Inherits [Module]

        ''' <summary>逐元素 ReLU。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.Relu(x)
        End Function

    End Class

    ''' <summary>LeakyReLU 激活层。</summary>
    Public Class LeakyReLU
        Inherits [Module]

        ''' <summary>负半轴斜率。</summary>
        Public Property NegativeSlope As Double = 0.01

        ''' <summary>创建 LeakyReLU。</summary>
        ''' <param name="negativeSlope">负半轴斜率</param>
        Public Sub New(Optional negativeSlope As Double = 0.01)
            Me.NegativeSlope = negativeSlope
        End Sub

        ''' <summary>逐元素 LeakyReLU。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.LeakyRelu(x, NegativeSlope)
        End Function

    End Class

    ''' <summary>ELU 激活层。</summary>
    Public Class ELU
        Inherits [Module]

        ''' <summary>负半轴缩放系数。</summary>
        Public Property Alpha As Double = 1.0

        ''' <summary>创建 ELU。</summary>
        ''' <param name="alpha">负半轴缩放系数</param>
        Public Sub New(Optional alpha As Double = 1.0)
            Me.Alpha = alpha
        End Sub

        ''' <summary>逐元素 ELU。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.Elu(x, Alpha)
        End Function

    End Class

    ''' <summary>GELU 激活层（tanh 近似）。</summary>
    Public Class GELU
        Inherits [Module]

        ''' <summary>逐元素 GELU。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.Gelu(x)
        End Function

    End Class

    ''' <summary>Sigmoid 激活层。</summary>
    Public Class Sigmoid
        Inherits [Module]

        ''' <summary>逐元素 Sigmoid。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.Sigmoid(x)
        End Function

    End Class

    ''' <summary>Tanh 激活层。</summary>
    Public Class Tanh
        Inherits [Module]

        ''' <summary>逐元素双曲正切。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.Tanh(x)
        End Function

    End Class

End Namespace
