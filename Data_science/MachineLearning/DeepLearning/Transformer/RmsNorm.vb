' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\RmsNorm.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace Transformer

    ''' <summary>
    ''' RMSNorm：<c>y = x / sqrt(mean(x²) + eps) ⊙ γ</c>（不减均值、无 bias）。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 这是 T5 的 <c>T5LayerNorm</c> 与 decoder-only LLM 共用的归一化语义：只有均方根缩放
    ''' 与逐维 <c>γ</c>，没有均值中心化，也没有平移参数。eps 加在均方值上，而不是标准差上。
    ''' </para>
    ''' <para>
    ''' 与 <c>Transformer.Optimizer</c>（Adam/AdamW）绑定，因此本类不依赖 llm 程序集；
    ''' T5、LLM 等上层模型都可以直接复用。
    ''' </para>
    ''' </remarks>
    Public Class RmsNorm

        ''' <summary>默认的数值稳定项（与 T5 的 <c>layer_norm_epsilon</c> 一致）。</summary>
        Public Const DefaultEps As Double = 0.000001

        Private ReadOnly _dModel As Integer
        Private ReadOnly _eps As Double

        ''' <summary>可学习的逐维缩放参数 γ，形状 <c>[dModel]</c>。</summary>
        Public ReadOnly Property Gamma As Tensor

        Private ReadOnly _gammaOptimizer As Optimizer

        ''' <summary>前向传播的中间量缓存，供反向传播使用。</summary>
        Public Class Cache

            ''' <summary>已归一化但未乘 γ 的结果：<c>x / rms(x)</c>，形状与输入相同。</summary>
            Public Property XHat As Tensor

            ''' <summary>每个 (batch, position) 的 <c>1 / rms(x)</c>。</summary>
            Public Property InvRms As Double()

            ''' <summary>输入形状（反向时用于还原）。</summary>
            Public Property InputShape As Integer()

        End Class

        Private _lastCache As Cache

        ''' <summary>最近一次 <see cref="Forward"/> 的中间量缓存。</summary>
        Public ReadOnly Property LastCache As Cache
            Get
                Return _lastCache
            End Get
        End Property

        ''' <summary>γ 的梯度累加器（由训练器统一更新）。</summary>
        Public ReadOnly Property GammaOptimizer As Optimizer
            Get
                Return _gammaOptimizer
            End Get
        End Property

        ''' <summary>解耦权重衰减系数，转发给 γ 的优化器。</summary>
        Public Property WeightDecay As Double
            Get
                Return _gammaOptimizer.WeightDecay
            End Get
            Set(value As Double)
                _gammaOptimizer.WeightDecay = value
            End Set
        End Property

        ''' <summary>参与本层的可训练参数。</summary>
        Public ReadOnly Property Parameters As Tensor()
            Get
                Return New Tensor() {Gamma}
            End Get
        End Property

        ''' <param name="dModel">最后一维的宽度</param>
        ''' <param name="eps">数值稳定项，加在 <c>mean(x²)</c> 上</param>
        Public Sub New(dModel As Integer, Optional eps As Double = DefaultEps)
            If dModel <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(dModel))

            _dModel = dModel
            _eps = eps

            Gamma = Tensor.Ones(New Integer() {dModel})
            _gammaOptimizer = New Optimizer(Gamma)
        End Sub

        ''' <summary>
        ''' 前向：沿最后一维归一化。
        ''' </summary>
        ''' <param name="x">任意形状张量，典型形状 <c>[B, S, dModel]</c></param>
        Public Function Forward(x As Tensor) As Tensor
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If x.Shape(x.Rank - 1) <> _dModel Then
                Throw New ArgumentException(
                    $"RMSNorm 的输入最后一维应为 {_dModel}，实际 [{String.Join(",", x.Shape)}]")
            End If

            Dim n As Integer = _dModel
            Dim blocks As Integer = x.Length \ n
            Dim shape As Integer() = x.Shape
            Dim xHat As New Tensor(shape)
            Dim result As New Tensor(shape)
            Dim invRms(blocks - 1) As Double

            Dim src As Double() = x.Data
            Dim hat As Double() = xHat.Data
            Dim dst As Double() = result.Data
            Dim gammaData As Double() = Gamma.Data

            For blk As Integer = 0 To blocks - 1
                Dim offset As Integer = blk * n
                Dim sumSq As Double = 0.0

                For i As Integer = 0 To n - 1
                    sumSq += src(offset + i) * src(offset + i)
                Next

                Dim inv As Double = 1.0 / std.Sqrt(sumSq / n + _eps)
                invRms(blk) = inv

                For i As Integer = 0 To n - 1
                    Dim h As Double = src(offset + i) * inv
                    hat(offset + i) = h
                    dst(offset + i) = h * gammaData(i)
                Next
            Next

            Call xHat.MarkHostModified()
            Call result.MarkHostModified()

            _lastCache = New Cache With {
                .XHat = xHat,
                .InvRms = invRms,
                .InputShape = CType(shape.Clone(), Integer())
            }

            Return result
        End Function

        ''' <summary>
        ''' 反向：返回对输入的梯度，并把对 γ 的梯度累加到其梯度累加器。
        ''' </summary>
        ''' <param name="forwardCache">与该次前向对应的缓存</param>
        ''' <param name="dOut">对前向输出的梯度</param>
        Public Function Backward(forwardCache As Cache, dOut As Tensor) As Tensor
            Dim cache As Cache = If(forwardCache, _lastCache)

            If cache Is Nothing Then Throw New InvalidOperationException("必须先执行前向传播才能反向传播")

            Dim n As Integer = _dModel
            Dim blocks As Integer = cache.XHat.Length \ n
            Dim dx As New Tensor(cache.InputShape)

            Dim hat As Double() = cache.XHat.Data
            Dim invRms As Double() = cache.InvRms
            Dim dOutData As Double() = dOut.Data
            Dim gammaData As Double() = Gamma.Data
            Dim dxData As Double() = dx.Data
            Dim dGamma As Double() = _gammaOptimizer.Gradient.Data
            Dim a(n - 1) As Double

            For blk As Integer = 0 To blocks - 1
                Dim offset As Integer = blk * n
                Dim inner As Double = 0.0

                For i As Integer = 0 To n - 1
                    Dim ai As Double = dOutData(offset + i) * gammaData(i)
                    a(i) = ai
                    inner += ai * hat(offset + i)
                Next

                inner /= n

                Dim inv As Double = invRms(blk)

                For i As Integer = 0 To n - 1
                    dxData(offset + i) = inv * (a(i) - hat(offset + i) * inner)
                    dGamma(i) += dOutData(offset + i) * hat(offset + i)
                Next
            Next

            Call dx.MarkHostModified()
            Call _gammaOptimizer.Gradient.MarkHostModified()

            Return dx
        End Function

        ''' <summary>清零 γ 的梯度累加器。</summary>
        Public Sub ZeroGradients()
            Call _gammaOptimizer.ZeroGrad()
        End Sub

        ''' <summary>按 AdamW 规则更新 γ。</summary>
        Public Sub MakeTrainingStep(learningRate As Double, [step] As Integer)
            Call _gammaOptimizer.MakeTrainingStep(learningRate, [step], Gamma)
        End Sub

    End Class

End Namespace
