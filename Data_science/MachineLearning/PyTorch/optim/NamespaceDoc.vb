' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\optim\NamespaceDoc.vb
' /********************************************************************************/

Namespace optim

    ''' <summary>
    ''' 优化器：<see cref="SGD"/>、<see cref="Adam"/>、<see cref="AdamW"/>。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 典型训练循环：
    ''' </para>
    ''' <code>
    ''' Dim optimizer As New Adam(model.Parameters(), learningRate:=0.01)
    '''
    ''' For epoch As Integer = 1 To 200
    '''     Call optimizer.ZeroGrad()
    '''     Dim loss = criterion.Compute(model.Forward(x), labels)
    '''     loss.Backward()
    '''     Call optimizer.[Step]()
    ''' Next
    ''' </code>
    ''' <para>
    ''' <c>Step</c> 是 VB 关键字，调用时要写成 <c>optimizer.[Step]()</c>。
    ''' </para>
    ''' </remarks>
    Public Class NamespaceDoc
    End Class

End Namespace
