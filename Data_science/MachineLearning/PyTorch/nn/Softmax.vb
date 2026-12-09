' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Softmax.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd

Namespace nn

    ''' <summary>Softmax 层。</summary>
    Public Class Softmax
        Inherits [Module]

        ''' <summary>归一化轴（负数表示从末尾倒数）。</summary>
        Public Property Axis As Integer = -1

        ''' <summary>创建 Softmax。</summary>
        ''' <param name="axis">归一化轴</param>
        Public Sub New(Optional axis As Integer = -1)
            Me.Axis = axis
        End Sub

        ''' <summary>沿 <see cref="Axis"/> 做归一化。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.Softmax(x, Axis)
        End Function

    End Class

    ''' <summary>LogSoftmax 层。</summary>
    Public Class LogSoftmax
        Inherits [Module]

        ''' <summary>归一化轴（负数表示从末尾倒数）。</summary>
        Public Property Axis As Integer = -1

        ''' <summary>创建 LogSoftmax。</summary>
        ''' <param name="axis">归一化轴</param>
        Public Sub New(Optional axis As Integer = -1)
            Me.Axis = axis
        End Sub

        ''' <summary>沿 <see cref="Axis"/> 取对数归一化。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.LogSoftmax(x, Axis)
        End Function

    End Class

End Namespace
