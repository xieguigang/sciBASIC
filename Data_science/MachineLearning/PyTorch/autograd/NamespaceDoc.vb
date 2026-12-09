' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\autograd\NamespaceDoc.vb
' /********************************************************************************/

Namespace autograd

    ''' <summary>
    ''' 轻量自动求导：<see cref="Variable"/> + 闭包式反向图。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 数值仍然是 <c>Microsoft.VisualBasic.MachineLearning.TensorFlow.Tensor</c>（统一双精度、行主序），
    ''' 本命名空间只在其上叠加"谁产生了它"（<see cref="Variable.Creator"/>）与"梯度是多少"
    ''' （<see cref="Variable.Gradient"/>）。
    ''' </para>
    ''' <para>
    ''' 使用方式：
    ''' </para>
    ''' <code>
    ''' Dim x = New Variable(data, {3, 4}, requiresGrad:=True)
    ''' Dim y = Functions.Softmax(Functions.MatMul(x, w))
    ''' Dim loss = Functions.CrossEntropy(y, labels)
    ''' loss.Backward()
    ''' Dim g = x.Gradient
    ''' </code>
    ''' <para>
    ''' 已知限制：<c>Tensor</c> 的 <c>Materialize</c>/视图与共享存储关系不被跟踪（每个算子都产出独立的新张量），
    ''' 因此 <c>Backward</c> 只能沿本命名空间创建的算子图反传；直接调用 <c>Tensor</c> 的运算符不会进入计算图。
    ''' </para>
    ''' </remarks>
    Public Class NamespaceDoc
    End Class

End Namespace
