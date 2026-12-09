#Region "Microsoft.VisualBasic::d99d5e82ce27f0cedb7eef7c24423d01, Data_science\MachineLearning\DeepLearning\Transformer\Optimizer.vb"

    ' Author:
    ' 
    '       asuka (amethyst.asuka@gcmodeller.org)
    '       xie (genetics@smrucc.org)
    '       xieguigang (xie.guigang@live.com)
    ' 
    ' Copyright (c) 2018 GPL3 Licensed
    ' 
    ' 
    ' GNU GENERAL PUBLIC LICENSE (GPL3)
    ' 
    ' 
    ' This program is free software: you can redistribute it and/or modify
    ' it under the terms of the GNU General Public License as published by
    ' the Free Software Foundation, either version 3 of the License, or
    ' (at your option) any later version.
    ' 
    ' This program is distributed in the hope that it will be useful,
    ' but WITHOUT ANY WARRANTY; without even the implied warranty of
    ' MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    ' GNU General Public License for more details.
    ' 
    ' You should have received a copy of the GNU General Public License
    ' along with this program. If not, see <http://www.gnu.org/licenses/>.



    ' /********************************************************************************/

    ' Summaries:


    ' Code Statistics:

    '   Total Lines: 85
    '    Code Lines: 45 (52.94%)
    ' Comment Lines: 25 (29.41%)
    '    - Xml Docs: 68.00%
    ' 
    '   Blank Lines: 15 (17.65%)
    '     File Size: 3.31 KB


    '     Class Optimizer
    ' 
    '         Properties: Gradient
    ' 
    '         Constructor: (+1 Overloads) Sub New
    '         Sub: MakeTrainingStep, ZeroGrad
    ' 
    ' 
    ' /********************************************************************************/

#End Region

' ---------------------------------------------------------------------------
' Transformer 专用的 Adam 优化器
'
' 迁移前它直接消费 AD 张量的 GetDerivatives()/ClearDerivatives()/MatAdd()；
' 迁移到纯数值 Tensor 之后，改为「参数张量 + 同形梯度累加器」的配对更新模型：
' 反向传播阶段往 Gradient 里原地累加，训练步结束时按 Adam 规则原地更新参数，
' 再把梯度清零。超参与旧实现保持一致（β1=0.9、β2=0.999、eps=1e-8）。
' ---------------------------------------------------------------------------

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace Transformer

    ''' <summary>
    ''' 实现 Adam 优化器（参数 + 同形梯度累加器）。
    ''' </summary>
    Public Class Optimizer

        Private Const beta1 As Double = 0.9
        Private Const beta2 As Double = 0.999
        Private Const eps As Double = 0.00000001

        ''' <summary>一阶矩估计（与参数同形）。</summary>
        Private ReadOnly _m As Tensor

        ''' <summary>二阶矩估计（与参数同形）。</summary>
        Private ReadOnly _v As Tensor

        ''' <summary>梯度累加器（与参数同形）。</summary>
        Private ReadOnly _gradient As Tensor

        ''' <summary>
        ''' 解耦权重衰减系数（对应 AdamW 的 <c>weight_decay</c>）。
        ''' </summary>
        ''' <remarks>
        ''' 默认 0，此时与纯 Adam 完全一致；取正值时更新规则为
        ''' <c>p -= lr * (m̂ / (√v̂ + eps) + λ·p)</c>，即 AdamW 的解耦衰减。
        ''' </remarks>
        Public Property WeightDecay As Double = 0.0

        ''' <summary>
        ''' 与参数同形的梯度累加器；反向传播阶段由调用方往里原地累加。
        ''' </summary>
        Public ReadOnly Property Gradient As Tensor
            Get
                Return _gradient
            End Get
        End Property

        ''' <summary>按参数张量的形状创建优化器状态。</summary>
        Public Sub New(param As Tensor)
            _m = New Tensor(param.Shape)
            _v = New Tensor(param.Shape)
            _gradient = New Tensor(param.Shape)
        End Sub

        ''' <summary>把梯度累加器清零。</summary>
        Public Sub ZeroGrad()
            Call TensorOps.ZeroInPlace(_gradient)
        End Sub

        ''' <summary>
        ''' 一阶矩估计张量（与参数同形）。仅供 checkpoint 持久化读取，请勿直接改写其内容。
        ''' </summary>
        Public ReadOnly Property FirstMoment As Tensor
            Get
                Return _m
            End Get
        End Property

        ''' <summary>
        ''' 二阶矩估计张量（与参数同形）。仅供 checkpoint 持久化读取，请勿直接改写其内容。
        ''' </summary>
        Public ReadOnly Property SecondMoment As Tensor
            Get
                Return _v
            End Get
        End Property

        ''' <summary>
        ''' 从 checkpoint 恢复一阶/二阶矩估计（用于中断后精确续训）。
        ''' </summary>
        ''' <param name="m">一阶矩数据，长度须与参数相同</param>
        ''' <param name="v">二阶矩数据，长度须与参数相同</param>
        ''' <remarks>
        ''' 恢复的是 Adam 的动量缓存，不触及参数值与梯度累加器；
        ''' 调用方应保证配套的全局训练步序号（偏置校正依据）一并恢复。
        ''' </remarks>
        Public Sub RestoreMomenta(m As Double(), v As Double())
            If m Is Nothing Then Throw New ArgumentNullException(NameOf(m))
            If v Is Nothing Then Throw New ArgumentNullException(NameOf(v))

            If m.Length <> _m.Data.Length OrElse v.Length <> _v.Data.Length Then
                Throw New ArgumentException(
                    $"动量数据长度（{m.Length}/{v.Length}）与参数规模（{_m.Data.Length}）不一致")
            End If

            Call System.Array.Copy(m, _m.Data, m.Length)
            Call System.Array.Copy(v, _v.Data, v.Length)
            Call _m.MarkHostModified()
            Call _v.MarkHostModified()
        End Sub

        ''' <summary>
        ''' 按 Adam 规则原地更新参数，并在更新完成后清零梯度累加器。
        ''' </summary>
        ''' <param name="learningRate">学习率</param>
        ''' <param name="step">训练步序号（从 1 开始，用于偏置校正）</param>
        ''' <param name="param">待更新的参数张量</param>
        Public Sub MakeTrainingStep(learningRate As Double, [step] As Integer, param As Tensor)
            Dim p = param.Data
            Dim g = _gradient.Data
            Dim m = _m.Data
            Dim v = _v.Data
            Dim bc1 = 1.0 - std.Pow(beta1, [step])
            Dim bc2 = 1.0 - std.Pow(beta2, [step])

            For i As Integer = 0 To p.Length - 1
                Dim gi = g(i)
                Dim mi = beta1 * m(i) + (1.0 - beta1) * gi
                Dim vi = beta2 * v(i) + (1.0 - beta2) * gi * gi
                Dim mHat = mi / bc1
                Dim vHat = vi / bc2

                m(i) = mi
                v(i) = vi
                p(i) -= learningRate * (mHat / (std.Sqrt(vHat) + eps) + WeightDecay * p(i))
            Next

            Call param.MarkHostModified()
            Call ZeroGrad()
        End Sub

    End Class
End Namespace
