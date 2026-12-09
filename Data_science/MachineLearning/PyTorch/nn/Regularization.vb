' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Regularization.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace nn

    ''' <summary>
    ''' Dropout 层（inverted dropout：训练期按 <c>1/(1-p)</c> 放大保留的元素）。
    ''' </summary>
    Public Class Dropout
        Inherits [Module]

        ''' <summary>丢弃概率。</summary>
        Public Property P As Double = 0.5

        ''' <summary>创建 Dropout。</summary>
        ''' <param name="p">丢弃概率，取值范围 [0, 1)</param>
        Public Sub New(Optional p As Double = 0.5)
            If p < 0.0 OrElse p >= 1.0 Then
                Throw New ArgumentOutOfRangeException(NameOf(p), $"丢弃概率必须落在 [0, 1) 内：{p}")
            End If

            Me.P = p
        End Sub

        ''' <summary>训练模式下随机置零；推理模式原样返回。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            If Not IsTraining OrElse P <= 0.0 Then
                Return x
            End If

            Dim keep As Double = 1.0 - P
            Dim scale As Double = 1.0 / keep
            Dim mask(x.Length - 1) As Double

            For i As Integer = 0 To mask.Length - 1
                mask(i) = If(Torch.NextDouble() < keep, scale, 0.0)
            Next

            Return Functions.Multiply(x, New Variable(Tensor.Wrap(mask, x.Shape)))
        End Function

    End Class

    ''' <summary>展平层（对应 <c>nn.Flatten</c>）。</summary>
    Public Class FlattenLayer
        Inherits [Module]

        ''' <summary>起始维（含）。</summary>
        Public Property StartDim As Integer = 1

        ''' <summary>结束维（含，负数从末尾倒数）。</summary>
        Public Property EndDim As Integer = -1

        ''' <summary>创建展平层。</summary>
        ''' <param name="startDim">起始维</param>
        ''' <param name="endDim">结束维</param>
        Public Sub New(Optional startDim As Integer = 1, Optional endDim As Integer = -1)
            Me.StartDim = startDim
            Me.EndDim = endDim
        End Sub

        ''' <summary>把 <see cref="StartDim"/>..<see cref="EndDim"/> 合并成一维。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return Functions.Reshape(x, ResolveShape(x, StartDim, EndDim))
        End Function

        ''' <summary>计算展平后的形状。</summary>
        ''' <param name="x">输入</param>
        ''' <param name="startDim">起始维</param>
        ''' <param name="endDim">结束维</param>
        Friend Shared Function ResolveShape(x As Variable, startDim As Integer, endDim As Integer) As Integer()
            Dim rank As Integer = x.Rank
            Dim from As Integer = autograd.Broadcast.NormalizeAxis(startDim, rank)
            Dim finish As Integer = autograd.Broadcast.NormalizeAxis(endDim, rank)

            If from < 0 OrElse finish >= rank OrElse from > finish Then
                Throw New ArgumentException(
                    $"非法的展平范围 [{startDim}, {endDim}]（输入维数 {rank}）")
            End If

            Dim shape As New List(Of Integer)()

            For i As Integer = 0 To from - 1
                Call shape.Add(x.Shape(i))
            Next

            Dim product As Integer = 1

            For i As Integer = from To finish
                product *= x.Shape(i)
            Next

            Call shape.Add(product)

            For i As Integer = finish + 1 To rank - 1
                Call shape.Add(x.Shape(i))
            Next

            Return shape.ToArray()
        End Function

    End Class

End Namespace
