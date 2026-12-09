' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\NamespaceDoc.vb
' /********************************************************************************/

Namespace nn

    ''' <summary>
    ''' torch 风格的神经网络层：<see cref="Module"/> 基类、常用层、损失与函数式接口。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 命名规则与 PyTorch 完全一致，因此 <c>state_dict</c> 可以与 <c>torch.save(model.state_dict())</c>
    ''' 的产物逐键对应：
    ''' </para>
    ''' <code>
    ''' Sequential(
    '''     Linear(4, 8),     ' 0.weight [8,4], 0.bias [8]
    '''     ReLU(),           ' 无参数
    '''     Linear(8, 2)      ' 2.weight [2,8], 2.bias [2]
    ''' )
    ''' </code>
    ''' <para>
    ''' 注意本命名空间与 <c>Microsoft.VisualBasic.MachineLearning.TensorFlow.nn</c> 同名不同物：
    ''' 后者的 <c>nn</c> 是无状态的激活 / 损失函数集合，本命名空间的 <c>nn</c> 是带参数的层。
    ''' 同时 <c>Imports</c> 两者时请使用别名。
    ''' </para>
    ''' <para>
    ''' 层的前向只接受 <see cref="autograd.Variable"/>；普通推理场景可以先
    ''' <c>Using Torch.NoGrad()</c> 关闭计算图录制。
    ''' </para>
    ''' </remarks>
    Public Class NamespaceDoc
    End Class

End Namespace
