' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/Autograd.vb
'
'  自动微分内核：Variable（数值 + 梯度 + 产生它的算子节点）与 GradientTape。
'  设计与同仓库 Microsoft.VisualBasic.MachineLearning.PyTorch.autograd 一致，
'  但独立实现（PyTorch.vbproj 依赖本工程，不能反向引用）。
' /********************************************************************************/

Namespace Keras

    ''' <summary>
    ''' 计算图中的一个算子节点：记录输入、输出，以及「给定上游梯度后如何写回各输入梯度」。
    ''' </summary>
    Friend Class TapeNode

        ''' <summary>算子名（诊断用，例如 <c>MatMul</c>）。</summary>
        Friend Property Op As String

        ''' <summary>前向输入。</summary>
        Friend Property Inputs As Variable()

        ''' <summary>前向输出。</summary>
        Friend Property Output As Variable

        ''' <summary>反向闭包：接收输出梯度，把各输入的梯度累加进去。</summary>
        Friend Property Backward As Action(Of Tensor)

        ''' <summary>创建序号，用于拓扑排序（越大越靠近损失）。</summary>
        Friend Property Order As Long

        Public Overrides Function ToString() As String
            Return $"#{Order} {Op}"
        End Function

    End Class

    ''' <summary>
    ''' 参与自动求导的张量：<see cref="Tensor"/> 的持有者 + 梯度 + 产生它的算子节点。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 本类型<b>不</b>重新实现数值存储，所有数值与运算都落在
    ''' <see cref="Microsoft.VisualBasic.MachineLearning.TensorFlow.Tensor"/> 与其
    ''' <c>computeKernel</c> 上；它只负责回答三个问题：数值是什么（<see cref="Data"/>）、
    ''' 梯度累加到哪里（<see cref="Gradient"/>）、反向时调用哪个算子（<see cref="Creator"/>）。
    ''' </para>
    ''' <para>
    ''' 叶子张量（<see cref="IsLeaf"/>）是训练参数或用户显式声明需要梯度的输入；
    ''' 非叶子张量由 <see cref="ops"/> 中的算子创建，其梯度在反传完成后会被释放
    ''' （与 PyTorch 一样，只保留叶子节点的 <c>.grad</c>）。
    ''' </para>
    ''' <para>
    ''' 符号张量（<see cref="IsSymbolic"/> 为 <c>True</c>）只有形状、没有数值，
    ''' 供函数式 API 建图使用；对它调用任何算子都会抛异常。
    ''' </para>
    ''' </remarks>
    Public Class Variable

        Private ReadOnly _data As Tensor
        Private _gradient As Tensor
        Private _creator As TapeNode
        Private _requiresGrad As Boolean
        Private ReadOnly _isSymbolic As Boolean

        ''' <summary>名字（诊断 / 建图标识用）。</summary>
        Public Property Name As String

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

        ''' <summary>构造符号张量（只有形状，没有数值）。</summary>
        ''' <param name="shape">形状</param>
        ''' <param name="symbolic">必须为 <c>True</c></param>
        Friend Sub New(shape As Integer(), symbolic As Boolean)
            If Not symbolic Then
                Throw New ArgumentException("该重载仅用于构造符号张量", NameOf(symbolic))
            End If

            _data = Nothing
            _isSymbolic = True
            _shape = CType(shape.Clone(), Integer())
        End Sub

        Private ReadOnly _shape As Integer()

        ''' <summary>数值张量；符号张量为 <c>Nothing</c>。</summary>
        Public ReadOnly Property Data As Tensor
            Get
                Return _data
            End Get
        End Property

        ''' <summary>形状（符号张量也可用）。</summary>
        Public ReadOnly Property Shape As Integer()
            Get
                If _isSymbolic Then
                    Return _shape
                End If

                Return _data.Shape
            End Get
        End Property

        ''' <summary>维数。</summary>
        Public ReadOnly Property Rank As Integer
            Get
                Return Shape.Length
            End Get
        End Property

        ''' <summary>元素总数。</summary>
        Public ReadOnly Property Length As Integer
            Get
                If _isSymbolic Then
                    Return KerasBackend.SizeOf(_shape)
                End If

                Return _data.Length
            End Get
        End Property

        ''' <summary>是否为符号张量（函数式 API 建图用）。</summary>
        Public ReadOnly Property IsSymbolic As Boolean
            Get
                Return _isSymbolic
            End Get
        End Property

        ''' <summary>是否需要计算梯度。</summary>
        Public Property RequiresGrad As Boolean
            Get
                Return _requiresGrad
            End Get
            Set(value As Boolean)
                _requiresGrad = value

                If value AndAlso _data IsNot Nothing Then
                    _data.IsVariable = True
                End If
            End Set
        End Property

        ''' <summary>梯度（尚未反传时为 <c>Nothing</c>）。</summary>
        Public ReadOnly Property Gradient As Tensor
            Get
                Return _gradient
            End Get
        End Property

        ''' <summary>是否已有梯度。</summary>
        Public ReadOnly Property HasGradient As Boolean
            Get
                Return _gradient IsNot Nothing
            End Get
        End Property

        ''' <summary>是否为叶子张量（没有产生它的算子，且需要梯度）。</summary>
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

        ''' <summary>从计算图分离：共享同一份数值、但不再参与反向传播。</summary>
        Public Function Detach() As Variable
            If _isSymbolic Then
                Return New Variable(_shape, symbolic:=True)
            End If

            Return New Variable(Tensor.Wrap(_data.Data, _data.Shape), requiresGrad:=False)
        End Function

        ''' <summary>取回底层数值张量（符号张量返回 <c>Nothing</c>）。</summary>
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
        Public Sub Backward(Optional gradient As Tensor = Nothing)
            If Not _requiresGrad Then
                Throw New InvalidOperationException("该张量的 RequiresGrad = False，无法反向传播")
            End If

            Dim seed As Tensor

            If gradient IsNot Nothing Then
                If Not gradient.Shape.SequenceEqual(Me.Shape) Then
                    Throw New ArgumentException(
                        $"上游梯度形状 [{String.Join(", ", gradient.Shape)}] 与张量形状 " &
                        $"[{String.Join(", ", Me.Shape)}] 不一致", NameOf(gradient))
                End If

                seed = gradient
            ElseIf Me.Length = 1 Then
                seed = Tensor.Ones(Me.Shape)
            Else
                Throw New InvalidOperationException(
                    $"只有单元素张量可以省略 gradient 直接反向传播（当前形状 [{String.Join(", ", Me.Shape)}]）；" &
                    "请先用 ops.mean / ops.sum 把损失变成标量")
            End If

            Call AccumulateGradient(seed)

            If _creator IsNot Nothing Then
                Call GradientTape.ExecuteBackward(Me)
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

        ''' <summary>释放中间梯度（反传结束后由 <see cref="GradientTape"/> 调用）。</summary>
        Friend Sub ClearGradient()
            _gradient = Nothing
        End Sub

        Public Overrides Function ToString() As String
            If _isSymbolic Then
                Return $"Symbolic[{String.Join(", ", _shape)}]"
            End If

            Return $"Variable[{String.Join(", ", Shape)}]{(If(_requiresGrad, " grad", ""))}"
        End Function

#Region "运算符（全部为逐元素语义，矩阵乘请用 ops.matmul）"

        Public Shared Operator +(a As Variable, b As Variable) As Variable
            Return ops.add(a, b)
        End Operator

        Public Shared Operator +(a As Variable, b As Double) As Variable
            Return ops.add(a, b)
        End Operator

        Public Shared Operator +(a As Double, b As Variable) As Variable
            Return ops.add(b, a)
        End Operator

        Public Shared Operator -(a As Variable, b As Variable) As Variable
            Return ops.subtract(a, b)
        End Operator

        Public Shared Operator -(a As Variable, b As Double) As Variable
            Return ops.subtract(a, b)
        End Operator

        Public Shared Operator -(a As Double, b As Variable) As Variable
            Return ops.subtract(a, b)
        End Operator

        Public Shared Operator -(a As Variable) As Variable
            Return ops.negative(a)
        End Operator

        Public Shared Operator *(a As Variable, b As Variable) As Variable
            Return ops.multiply(a, b)
        End Operator

        Public Shared Operator *(a As Variable, b As Double) As Variable
            Return ops.multiply(a, b)
        End Operator

        Public Shared Operator *(a As Double, b As Variable) As Variable
            Return ops.multiply(b, a)
        End Operator

        Public Shared Operator /(a As Variable, b As Variable) As Variable
            Return ops.divide(a, b)
        End Operator

        Public Shared Operator /(a As Variable, b As Double) As Variable
            Return ops.divide(a, b)
        End Operator

#End Region

    End Class

    ''' <summary>
    ''' 可训练参数：带名字与正则化器的 <see cref="Variable"/>。
    ''' </summary>
    ''' <remarks>
    ''' 名字与 Keras 对齐：<c>kernel</c>、<c>bias</c>、<c>gamma</c>、<c>beta</c>、
    ''' <c>moving_mean</c>、<c>moving_variance</c>、<c>embeddings</c>。
    ''' <see cref="Path"/> 是层内路径（例如 <c>dense/kernel</c>），存档时作为权重键。
    ''' </remarks>
    Public Class Weight
        Inherits Variable

        ''' <summary>权重在模型中的完整路径（例如 <c>dense_1/kernel</c>）。</summary>
        Public Property Path As String

        ''' <summary>是否可训练（<c>False</c> 的权重不进入优化器）。</summary>
        Public Property Trainable As Boolean

        ''' <summary>附加在本权重上的正则化器（可为 <c>Nothing</c>）。</summary>
        Public Property Regularizer As regularizers.Regularizer

        ''' <summary>包装一个已有张量。</summary>
        ''' <param name="value">数值张量</param>
        ''' <param name="name">权重名</param>
        ''' <param name="regularizer">正则化器</param>
        ''' <param name="trainable">是否可训练</param>
        Public Sub New(value As Tensor, name As String,
                       Optional regularizer As regularizers.Regularizer = Nothing,
                       Optional trainable As Boolean = True)
            MyBase.New(value, trainable)
            Me.Name = name
            Me.Path = name
            Me.Trainable = trainable
            Me.Regularizer = regularizer
        End Sub

        Public Overrides Function ToString() As String
            Return $"Weight {Path}[{String.Join(", ", Me.Shape)}]"
        End Function

    End Class

    ''' <summary>
    ''' 记录计算图并在 <see cref="Variable.Backward"/> 时按拓扑逆序执行反向闭包。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 排序依据是节点的创建序号：一条边总是从「先创建」流向「后创建」，
    ''' 因此按序号降序处理，每个节点的输出梯度在被消费之前一定已经累加完毕。
    ''' </para>
    ''' <para>
    ''' 录制开关是线程静态的；<see cref="NoGrad"/> 返回的作用域用于推理/评估时关闭录制。
    ''' </para>
    ''' </remarks>
    Friend Module GradientTape

        <ThreadStatic>
        Private _recording As Boolean
        <ThreadStatic>
        Private _initialized As Boolean
        Private _order As Long
        Private ReadOnly _orderLock As New Object()

        ''' <summary>当前线程是否正在录制计算图。</summary>
        Friend ReadOnly Property Recording As Boolean
            Get
                If Not _initialized Then
                    _initialized = True
                    _recording = True
                End If

                Return _recording
            End Get
        End Property

        ''' <summary>设置当前线程的录制开关。</summary>
        Friend Sub SetRecording(value As Boolean)
            _initialized = True
            _recording = value
        End Sub

        ''' <summary>取下一个创建序号。</summary>
        Friend Function NextOrder() As Long
            SyncLock _orderLock
                _order += 1
                Return _order
            End SyncLock
        End Function

        ''' <summary>
        ''' 如果当前处于录制状态、且至少有一个输入需要梯度，则把 <paramref name="result"/>
        ''' 挂到计算图上。
        ''' </summary>
        Friend Function Attach(result As Variable, inputs As Variable(), op As String,
                               backward As Action(Of Tensor)) As Variable
            If Not Recording OrElse result Is Nothing OrElse result.IsSymbolic Then
                Return result
            End If

            Dim requiresGrad As Boolean = False

            For Each input As Variable In inputs
                If input IsNot Nothing AndAlso input.RequiresGrad Then
                    requiresGrad = True
                    Exit For
                End If
            Next

            If Not requiresGrad Then
                Return result
            End If

            result.RequiresGrad = True
            result.Creator = New TapeNode With {
                .Op = op,
                .Inputs = inputs,
                .Output = result,
                .Backward = backward,
                .Order = NextOrder()
            }

            Return result
        End Function

        ''' <summary>
        ''' 从 <paramref name="root"/> 出发收集可达节点，按创建序号的逆序执行反向闭包。
        ''' </summary>
        Friend Sub ExecuteBackward(root As Variable)
            If root Is Nothing OrElse root.Creator Is Nothing Then
                Return
            End If

            Dim nodes As New List(Of TapeNode)()
            Dim visited As New HashSet(Of TapeNode)()
            Dim stack As New Stack(Of TapeNode)()

            Call stack.Push(root.Creator)

            While stack.Count > 0
                Dim node As TapeNode = stack.Pop()

                If Not visited.Add(node) Then
                    Continue While
                End If

                Call nodes.Add(node)

                For Each input As Variable In node.Inputs
                    If input IsNot Nothing AndAlso input.Creator IsNot Nothing Then
                        Call stack.Push(input.Creator)
                    End If
                Next
            End While

            Call nodes.Sort(Function(x, y) y.Order.CompareTo(x.Order))

            For Each node As TapeNode In nodes
                Dim gradient As Tensor = node.Output.Gradient

                If gradient Is Nothing Then
                    Continue For
                End If

                Call node.Backward.Invoke(gradient)

                ' 中间结果的梯度用完即释放，避免重复反传时静默翻倍
                Call node.Output.ClearGradient()
            Next
        End Sub

        ''' <summary>关闭梯度录制的作用域（对应 <c>tf.GradientTape</c> 之外的推理路径）。</summary>
        Friend Function NoGrad() As IDisposable
            Return New NoGradScope()
        End Function

    End Module

    ''' <summary>临时关闭梯度录制的作用域；释放时恢复之前的开关。</summary>
    Friend Class NoGradScope
        Implements IDisposable

        Private ReadOnly _previous As Boolean

        Friend Sub New()
            _previous = GradientTape.Recording
            Call GradientTape.SetRecording(False)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Call GradientTape.SetRecording(_previous)
        End Sub

    End Class

End Namespace
