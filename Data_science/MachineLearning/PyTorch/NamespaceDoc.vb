' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\NamespaceDoc.vb
' /********************************************************************************/

''' <summary>
''' PyTorch 风格的 VB.NET 深度学习 API：张量自动求导、<c>nn.Module</c> 层、优化器，
''' 以及与 <c>torch.save</c> / <c>torch.load</c> 归档的直接互操作。
''' </summary>
''' <remarks>
''' <para>
''' 数值底座是 <c>Microsoft.VisualBasic.MachineLearning.TensorFlow.Tensor</c>（统一双精度、行主序，
''' 由 <c>Tensor.computeKernel</c> 派发到 SIMD/GPU 后端）；本程序集补齐的是 PyTorch 的"对象层"。
''' </para>
''' <list type="table">
''' <item>
'''   <term><see cref="Torch"/></term>
'''   <description><c>torch</c> 门面：<c>zeros</c> / <c>ones</c> / <c>randn</c> / <c>arange</c> / <c>eye</c>、<c>no_grad</c>、<c>manual_seed</c>、<c>save</c> / <c>load</c>。</description>
''' </item>
''' <item>
'''   <term><c>autograd</c></term>
'''   <description><c>autograd.Variable</c>、可训练参数 <c>autograd.Parameter</c>，以及 <c>autograd.Functions</c> 中的可微算子。</description>
''' </item>
''' <item>
'''   <term><c>nn</c></term>
'''   <description><c>[Module]</c> 基类与常用层（Linear / ReLU / Sequential / Dropout / LayerNorm / Embedding / Conv2d / MaxPool2d）、损失与 <c>functional</c>。</description>
''' </item>
''' <item>
'''   <term><c>optim</c></term>
'''   <description><c>SGD</c> / <c>Adam</c> / <c>AdamW</c>，含状态存取。</description>
''' </item>
''' <item>
'''   <term><c>PT</c></term>
'''   <description><c>.pt</c> 归档读写（zip 与 legacy 两种布局）与 <c>PtStateDict</c>。</description>
''' </item>
''' </list>
''' <para>
''' 最小示例：
''' </para>
''' <code>
''' Dim model As New nn.Sequential(New nn.Linear(4, 8), New nn.ReLU(), New nn.Linear(8, 2))
''' Dim optimizer As New optim.Adam(model.Parameters(), learningRate:=0.01)
''' Dim criterion As New nn.CrossEntropyLoss()
'''
''' For epoch As Integer = 1 To 200
'''     Call optimizer.ZeroGrad()
'''     Dim loss = criterion.Compute(model.Forward(x), labels)
'''     Call loss.Backward()
'''     Call optimizer.[Step]()
''' Next
'''
''' Call model.Save("model.pt")
''' </code>
''' <para>
''' 已知限制：<c>Tensor</c> 只有双精度存储（<c>.pt</c> 往返 float32 精确、bfloat16 有损）；
''' 不支持 TorchScript / safetensors / 完整 <c>nn.Module</c> 对象图（只支持权重字典）。
''' </para>
''' </remarks>
Public Class NamespaceDoc
End Class
