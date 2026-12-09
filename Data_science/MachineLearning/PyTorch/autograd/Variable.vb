' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\autograd\Variable.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace autograd

    ''' <summary>
    ''' 参与自动求导的张量：<see cref="Tensor"/> 的持有者 + 梯度 + 产生它的算子节点。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 本类型<b>不</b>重新实现数值存储，所有数值与运算都落在
    ''' <see cref="Microsoft.VisualBasic.MachineLearning.TensorFlow.Tensor"/> 与
    ''' <c>Tensor.computeKernel</c> 上；它只负责回答三个问题：
    ''' 数值是什么（<see cref="Data"/>）、梯度累加到哪里（<see cref="Gradient"/>）、
    ''' 反向时该调用哪个算子（<see cref="Creator"/>）。
    ''' </para>
    ''' <para>
    ''' 叶子张量（<see cref="IsLeaf"/>）是训练参数或用户显式声明需要梯度的输入；
    ''' 非叶子张量由 <see cref="Functions"/> 中的算子创建，其梯度在反传完成后会被释放
    ''' （与 PyTorch 一样，只保留 <c>.grad</c> 于叶子节点）。
    ''' </para>
    ''' </remarks>
    Public Class Variable

        Private ReadOnly _data As Tensor
        Private _gradient As Tensor
        Private _creator As TapeNode
        Private _requiresGrad As Boolean

        ''' <summary>包装一个已有张量。</summary>
        ''' <param name="data">数值张量</param>
        ''' <param name="requiresGrad">是否需要梯度</param>
        Public Sub New(data As Tensor, Optional requiresGrad As Boolean = False)
            If data Is Nothing Then
                Throw New ArgumentNullException(NameOf(data))
            End If

            _data = data
            Me.RequiresGrad = requiresGrad
        End Sub

        ''' <summary>由数值数组构造张量（数组会被克隆）。</summary>
        ''' <param name="data">数值</param>
        ''' <param name="shape">形状</param>
        ''' <param name="requiresGrad">是否需要梯度</param>
        Public Sub New(data As Double(), shape As Integer(), Optional requiresGrad As Boolean = False)
            Me.New(New Tensor(data, shape), requiresGrad)
        End Sub

        ''' <summary>数值张量。</summary>
        Public ReadOnly Property Data As Tensor
            Get
                Return _data
            End Get
        End Property

        ''' <summary>形状。</summary>
        Public ReadOnly Property Shape As Integer()
            Get
                Return _data.Shape
            End Get
        End Property

        ''' <summary>维数。</summary>
        Public ReadOnly Property Rank As Integer
            Get
                Return _data.Rank
            End Get
        End Property

        ''' <summary>元素总数。</summary>
        Public ReadOnly Property Length As Integer
            Get
                Return _data.Length
            End Get
        End Property

        ''' <summary>是否需要计算梯度。</summary>
        Public Property RequiresGrad As Boolean
            Get
                Return _requiresGrad
            End Get
            Set(value As Boolean)
                _requiresGrad = value

                If value Then
                    _data.IsVariable = True
                End If
            End Set
        End Property

        ''' <summary>梯度（尚未反传时为 <c>Nothing</c>）。</summary>
        Public Property Gradient As Tensor
            Get
                Return _gradient
            End Get
            Set(value As Tensor)
                _gradient = value
            End Set
        End Property

        ''' <summary>是否已有梯度。</summary>
        Public ReadOnly Property HasGradient As Boolean
            Get
                Return _gradient IsNot Nothing
            End Get
        End Property

        '''
        ''' <summary>
        ''' 是否为叶子张量（没有产生它的算子，且需要梯度）。
        ''' </summary>
        Public ReadOnly Property IsLeaf As Boolean
            Get
                Return _creator Is Nothing AndAlso _requiresGrad
            End Get
        End Property

        ''' <summary>产生本张量的算子节点；叶子张量为 <c>Nothing</c>。</summary>
        Friend Property Creator As TapeNode
            Get
                Return _creator
            End Get
            Set(value As TapeNode)
                _creator = value
            End Set
        End Property

        ''' <summary>
        ''' 从计算图中分离：返回共享同一份数值、但不再参与反向传播的张量。
        ''' </summary>
        Public Function Detach() As Variable
            Return New Variable(Tensor.Wrap(_data.Data, _data.Shape), requiresGrad:=False)
        End Function

        ''' <summary>取回底层数值张量。</summary>
        Public Function ToTensor() As Tensor
            Return _data
        End Function

        ''' <summary>清空梯度。</summary>
        Public Sub ZeroGrad()
            _gradient = Nothing
        End Sub

        ''' <summary>
        ''' 反向传播。省略 <paramref name="gradient"/> 时要求本张量只有 1 个元素（标量损失）。
        ''' </summary>
        ''' <param name="gradient">上游梯度；省略则使用全 1</param>
        ''' <exception cref="InvalidOperationException">
        ''' 本张量不需要梯度，或省略梯度时本张量不是标量
        ''' </exception>
        Public Sub Backward(Optional gradient As Tensor = Nothing)
            If Not _requiresGrad Then
                Throw New InvalidOperationException(
                    "该张量的 requires_grad = False，无法反向传播")
            End If

            Dim seed As Tensor

            If gradient IsNot Nothing Then
                If Not gradient.Shape.SequenceEqual(Me.Shape) Then
                    Throw New ArgumentException(
                        $"上游梯度的形状 [{String.Join(", ", gradient.Shape)}] 与张量形状 " &
                        $"[{String.Join(", ", Me.Shape)}] 不一致", NameOf(gradient))
                End If

                seed = gradient
            ElseIf Me.Length = 1 Then
                seed = Tensor.Ones(Me.Shape)
            Else
                Throw New InvalidOperationException(
                    $"只有单元素张量可以省略 gradient 直接反向传播（当前形状 [{String.Join(", ", Me.Shape)}]，" &
                    $"{Me.Length} 个元素）；请先调用 .Sum() 或 .Mean() 把损失变成标量")
            End If

            Call AccumulateGradient(seed)

            If _creator IsNot Nothing Then
                Call Tape.ExecuteBackward(Me)
            End If
        End Sub

        ''' <summary>把梯度累加进本张量。</summary>
        ''' <param name="g">要累加的梯度（不会被就地修改）</param>
        Friend Sub AccumulateGradient(g As Tensor)
            If g Is Nothing Then
                Return
            End If

            If _gradient Is Nothing Then
                _gradient = g
            Else
                _gradient = Tensor.computeKernel.Add(_gradient, g)
            End If
        End Sub

        ''' <summary>释放中间梯度（反传结束后由 <see cref="Tape"/> 调用）。</summary>
        Friend Sub ClearGradient()
            _gradient = Nothing
        End Sub

        Public Overrides Function ToString() As String
            Return $"Variable[{String.Join(", ", Shape)}]{(If(_requiresGrad, " grad", ""))}"
        End Function

    End Class

    ''' <summary>
    ''' 可训练参数：带名字与落盘元素类型的 <see cref="Variable"/>。
    ''' </summary>
    Public Class Parameter
        Inherits Variable

        ''' <summary>参数名（在所属模块内唯一，例如 <c>weight</c>、<c>bias</c>）。</summary>
        Public Property Name As String

        ''' <summary>落盘（<c>.pt</c>）时使用的元素类型，默认单精度。</summary>
        Public Property DType As PT.PtElementType = PT.PtElementType.Float32

        ''' <summary>包装一个已有张量。</summary>
        ''' <param name="value">数值张量</param>
        ''' <param name="name">参数名</param>
        ''' <param name="requiresGrad">是否需要梯度</param>
        Public Sub New(value As Tensor, Optional name As String = Nothing,
                       Optional requiresGrad As Boolean = True)
            MyBase.New(value, requiresGrad)
            Me.Name = name
        End Sub

        ''' <summary>由数值数组构造参数（数组会被克隆）。</summary>
        ''' <param name="data">数值</param>
        ''' <param name="shape">形状</param>
        ''' <param name="name">参数名</param>
        ''' <param name="requiresGrad">是否需要梯度</param>
        Public Sub New(data As Double(), shape As Integer(), Optional name As String = Nothing,
                       Optional requiresGrad As Boolean = True)
            MyBase.New(data, shape, requiresGrad)
            Me.Name = name
        End Sub

        Public Overrides Function ToString() As String
            Return $"Parameter {Name}[{String.Join(", ", Shape)}]"
        End Function

    End Class

End Namespace
