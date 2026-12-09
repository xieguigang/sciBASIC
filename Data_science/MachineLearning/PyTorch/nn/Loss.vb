' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Loss.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd

Namespace nn

    ''' <summary>
    ''' 交叉熵损失（对应 <c>nn.CrossEntropyLoss</c>）：输入为 logits，标签为类别下标。
    ''' </summary>
    ''' <remarks>
    ''' 既可以先设置 <see cref="Target"/> 再调用单参数的 <see cref="Forward"/>（便于放进统一的训练循环），
    ''' 也可以直接调用 <see cref="Compute"/>。
    ''' </remarks>
    Public Class CrossEntropyLoss
        Inherits [Module]

        ''' <summary>归约方式：<c>mean</c> 或 <c>sum</c>。</summary>
        Public Property Reduction As String = "mean"

        ''' <summary>默认标签（供单参数 <see cref="Forward"/> 使用）。</summary>
        Public Property Target As Integer()

        ''' <summary>创建交叉熵损失。</summary>
        ''' <param name="reduction">归约方式</param>
        Public Sub New(Optional reduction As String = "mean")
            Me.Reduction = reduction
        End Sub

        ''' <summary>计算损失。</summary>
        ''' <param name="logits">形状 <c>[N, C]</c></param>
        ''' <param name="labels">长度 N 的类别下标</param>
        Public Function Compute(logits As Variable, labels As Integer()) As Variable
            Return Functions.CrossEntropy(logits, labels, Reduction)
        End Function

        ''' <summary>使用 <see cref="Target"/> 计算损失。</summary>
        ''' <param name="x">logits</param>
        Public Overrides Function Forward(x As Variable) As Variable
            If Target Is Nothing Then
                Throw New InvalidOperationException(
                    "CrossEntropyLoss 尚未设置 Target；请设置 Target 或改用 Compute(logits, labels)")
            End If

            Return Compute(x, Target)
        End Function

    End Class

    ''' <summary>均方误差损失（对应 <c>nn.MSELoss</c>）。</summary>
    Public Class MSELoss
        Inherits [Module]

        ''' <summary>归约方式：<c>mean</c> 或 <c>sum</c>。</summary>
        Public Property Reduction As String = "mean"

        ''' <summary>默认目标（供单参数 <see cref="Forward"/> 使用）。</summary>
        Public Property Target As Variable

        ''' <summary>创建均方误差损失。</summary>
        ''' <param name="reduction">归约方式</param>
        Public Sub New(Optional reduction As String = "mean")
            Me.Reduction = reduction
        End Sub

        ''' <summary>计算损失。</summary>
        ''' <param name="prediction">预测值</param>
        ''' <param name="target">目标值</param>
        Public Function Compute(prediction As Variable, target As Variable) As Variable
            Return Functions.MseLoss(prediction, target, Reduction)
        End Function

        ''' <summary>使用 <see cref="Target"/> 计算损失。</summary>
        ''' <param name="x">预测值</param>
        Public Overrides Function Forward(x As Variable) As Variable
            If Target Is Nothing Then
                Throw New InvalidOperationException(
                    "MSELoss 尚未设置 Target；请设置 Target 或改用 Compute(prediction, target)")
            End If

            Return Compute(x, Target)
        End Function

    End Class

End Namespace
