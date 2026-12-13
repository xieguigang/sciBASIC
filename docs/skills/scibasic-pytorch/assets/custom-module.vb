' /********************************************************************************/
'  Custom [Module] subclasses: children, parameters and a persistent buffer.
'  Requires a ProjectReference to PyTorch.vbproj.
' /********************************************************************************/

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.MachineLearning.PyTorch
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

''' <summary>
''' Affine feature scaling with a fixed mask buffer:
''' <c>y = (x * mask) * scale + shift</c>.
''' Registration order determines the state_dict order: <c>scale</c>, <c>shift</c> (parameters),
''' then <c>mask</c> (buffer, written after every parameter of the whole tree).
''' </summary>
Public Class FeatureScaler
    Inherits [Module]

    ''' <summary>可训练缩放参数，形状 [size]。</summary>
    Public ReadOnly Property Scale As Parameter

    ''' <summary>可训练平移参数，形状 [size]。</summary>
    Public ReadOnly Property Shift As Parameter

    ''' <summary>固定掩码，参与 state_dict 但不求梯度。</summary>
    Public ReadOnly Property Mask As Tensor

    Public Sub New(size As Integer)
        If size <= 0 Then
            Throw New ArgumentOutOfRangeException(NameOf(size), $"特征维度必须为正数：{size}")
        End If

        Me.Scale = New Parameter(Tensor.Ones({size}), "scale")
        Me.Shift = New Parameter(Tensor.Zeros({size}), "shift")
        Me.Mask = Tensor.Ones({size})

        Call RegisterParameter("scale", Scale)
        Call RegisterParameter("shift", Shift)
        Call RegisterBuffer("mask", Mask)
    End Sub

    Public Overrides Function Forward(x As Variable) As Variable
        Dim masked As Variable = Functions.Multiply(x, New Variable(Mask))
        Dim scaled As Variable = Functions.Multiply(masked, Scale)

        Return Functions.Add(scaled, Shift)
    End Function

End Class

''' <summary>
''' Residual MLP block: <c>y = x + fc2(relu(fc1(x)))</c>; input and output must share the width.
''' Parameter names become <c>fc1.weight</c>, <c>fc1.bias</c>, <c>fc2.weight</c>, <c>fc2.bias</c>.
''' </summary>
Public Class ResidualBlock
    Inherits [Module]

    Public ReadOnly Property Fc1 As Linear
    Public ReadOnly Property Fc2 As Linear

    Public Sub New(size As Integer)
        Me.Fc1 = New Linear(size, size)
        Me.Fc2 = New Linear(size, size)

        Call RegisterModule("fc1", Fc1)
        Call RegisterModule("fc2", Fc2)
    End Sub

    Public Overrides Function Forward(x As Variable) As Variable
        Dim inner As Variable = Functions.Relu(Fc1.Forward(x))

        Return Functions.Add(x, Fc2.Forward(inner))
    End Function

End Class

''' <summary>Wires both modules into a Sequential and verifies gradient flow.</summary>
Public Module CustomModuleDemo

    Public Sub Main(args As String())
        Call DebugAudit.Reset()
        Call Torch.ManualSeed(7)

        Try
            Dim model As New Sequential(New FeatureScaler(4), New ResidualBlock(4))

            Call Console.WriteLine("named parameters:")
            For Each item As NamedParameter In model.NamedParameters()
                Call Console.WriteLine($"  {item.Name} [{String.Join(", ", item.Value.Shape)}]")
            Next

            Call DebugAudit.AreEqual("0.scale,0.shift,1.fc1.weight,1.fc1.bias,1.fc2.weight,1.fc2.bias",
                                     String.Join(",", model.NamedParameters().Select(Function(p) p.Name)),
                                     "parameter names should follow the Sequential registration order")
            Call DebugAudit.AreEqual(1, model.NamedBuffers().Count(),
                                     "FeatureScaler should expose exactly one buffer")
            Call DebugAudit.Test(model.StateDict().ContainsKey("0.mask"),
                                 "buffers should participate in state_dict")

            Dim values(8 * 4 - 1) As Double

            For i As Integer = 0 To values.Length - 1
                values(i) = (i Mod 7) * 0.1 - 0.3
            Next

            Dim x As New Variable(New Tensor(values, 8, 4))
            Dim loss As Variable = Functions.Sum(model.Forward(x))

            Call loss.Backward()

            Call DebugAudit.Test(model.NamedParameters().All(Function(p) p.Value.HasGradient),
                                 "every registered parameter should receive a gradient")
            Call DebugAudit.Test(Not model.StateDict()("0.mask").IsVariable,
                                 "buffers must not require gradients")

            Call model.ZeroGrad()
            Call DebugAudit.Test(model.Parameters().All(Function(p) Not p.HasGradient),
                                 "ZeroGrad should clear every parameter gradient")

            Call DebugAudit.Mark("[module] custom",
                                 $"{model.NamedParameters().Count()} parameters, {model.NamedBuffers().Count()} buffers")
            Call Console.WriteLine("  [ok] custom modules")

        Catch ex As Exception
            Call DebugAudit.Test(False, $"custom module demo threw {ex.GetType().Name}: {ex.Message}")
            Call Console.WriteLine($"  [fail] {ex.Message}")
        End Try

        Call Console.WriteLine(DebugAudit.Dump())
        Environment.ExitCode = If(DebugAudit.FailureCount = 0, 0, 1)
    End Sub

End Module
