' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/layers/Layer.vb
'
'  所有层的基类：权重注册、正则化损失、训练模式、符号建图。
' /********************************************************************************/

Imports System.Runtime.CompilerServices
Imports System.Text.Json.Nodes

Namespace Keras

    ''' <summary>函数式建图中的一个节点。</summary>
    Friend Class GraphNode

        Friend Property Owner As layers.Layer
        Friend Property Inputs As Variable()
        Friend Property Output As Variable

    End Class

    ''' <summary>函数式建图记录。</summary>
    Friend Class FunctionGraph

        Friend ReadOnly Nodes As New List(Of GraphNode)()

        Friend Sub Record(owner As layers.Layer, inputs As Variable(), output As Variable)
            Call Nodes.Add(New GraphNode With {
                .Owner = owner,
                .Inputs = inputs,
                .Output = output
            })
        End Sub

    End Class

    ''' <summary>符号张量与它所属的函数式图之间的绑定（弱引用表，见 <see cref="Input"/>）。</summary>
    Friend Module GraphBuilding

        Private ReadOnly _owners As New ConditionalWeakTable(Of Variable, FunctionGraph)()
        <ThreadStatic>
        Private _current As FunctionGraph

        ''' <summary>当前正在构建的图；<see cref="Input"/> 会复用同一个图以支持多输入。</summary>
        Friend Function Current() As FunctionGraph
            If _current Is Nothing Then
                _current = New FunctionGraph()
            End If

            Return _current
        End Function

        ''' <summary>结束当前图的构建（由 <see cref="FunctionalModel"/> 调用）。</summary>
        Friend Sub Clear()
            _current = Nothing
        End Sub

        Friend Sub Attach(tensor As Variable, graph As FunctionGraph)
            If graph IsNot Nothing Then
                _owners.AddOrUpdate(tensor, graph)
            End If
        End Sub

        Friend Function OwnerOf(tensor As Variable) As FunctionGraph
            Dim graph As FunctionGraph = Nothing

            If tensor IsNot Nothing AndAlso _owners.TryGetValue(tensor, graph) Then
                Return graph
            End If

            Return Nothing
        End Function

    End Module

    Namespace layers

        ''' <summary>
        ''' 所有层与模型的基类（对应 <c>keras.layers.Layer</c>）。
        ''' </summary>
        ''' <remarks>
        ''' <para>
        ''' 自定义层只需要重写 <c>Call</c>（前向计算），可选的
        ''' <see cref="Build"/>（创建权重）与 <see cref="ComputeOutputShape"/>（形状推导）。
        ''' 反向传播由 <see cref="GradientTape"/> 自动完成。
        ''' </para>
        ''' <para>
        ''' 权重通过 <see cref="AddWeight"/> 注册。子层必须用 <see cref="RegisterLayer"/>
        ''' 显式注册——VB 没有属性拦截，这一点与本仓库的 PyTorch <c>nn.Module</c> 相同。
        ''' </para>
        ''' </remarks>
        Public MustInherit Class Layer

            Private Shared ReadOnly _nameLock As New Object()
            Private Shared ReadOnly _nameCounters As New Dictionary(Of String, Integer)()
            Private Shared ReadOnly _globalNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

            Private ReadOnly _weights As New List(Of Weight)()
            Private ReadOnly _children As New List(Of KeyValuePair(Of String, Layer))()
            Private ReadOnly _losses As New List(Of Variable)()
            Private _built As Boolean
            Private _name As String
            Private _outputShape As Integer()
            Private _inputShape As Integer()

            ''' <summary>层名（汇总、权重路径与存档用）。未显式命名时按类名自动生成。</summary>
            Public Property Name As String
                Get
                    If String.IsNullOrEmpty(_name) Then
                        _name = NextAutoName()
                    End If

                    Return _name
                End Get
                Set(value As String)
                    _name = value
                End Set
            End Property

            ''' <summary>是否参与训练（<c>False</c> 时权重不进入优化器）。</summary>
            Public Property Trainable As Boolean = True

            ''' <summary>本层权重的元素类型。首次构建时会跟随输入张量的精度。</summary>
            Public Property DType As DType = backend.floatx()

            ''' <summary>是否处于训练模式（影响 Dropout / BatchNorm）。</summary>
            Public Property IsTraining As Boolean = True

            ''' <summary>可选的输出激活函数。</summary>
            Public Property Activation As activations.ActivationFunction

            ''' <summary>是否已完成权重构建。</summary>
            Public ReadOnly Property Built As Boolean
                Get
                    Return _built
                End Get
            End Property

            ''' <summary>本层最近一次前向的输出形状。</summary>
            Public ReadOnly Property OutputShape As Integer()
                Get
                    Return _outputShape
                End Get
            End Property

            ''' <summary>本层最近一次前向的输入形状。</summary>
            Public ReadOnly Property InputShape As Integer()
                Get
                    Return _inputShape
                End Get
            End Property

            ''' <summary>本层自身的权重（不含子层）。</summary>
            Public ReadOnly Property OwnWeights As IReadOnlyList(Of Weight)
                Get
                    Return _weights
                End Get
            End Property

            ''' <summary>本层及全部子层的权重。</summary>
            Public ReadOnly Property Weights As IReadOnlyList(Of Weight)
                Get
                    Return CollectWeights().Select(Function(x) x.Value).ToArray()
                End Get
            End Property

            ''' <summary>本层及全部子层中可训练的权重。</summary>
            Public ReadOnly Property TrainableWeights As IReadOnlyList(Of Weight)
                Get
                    Return CollectWeights().
                        Where(Function(x) x.Value.RequiresGrad AndAlso x.Value.Trainable).
                        Select(Function(x) x.Value).
                        ToArray()
                End Get
            End Property

            ''' <summary>本层及全部子层中不可训练的权重（缓冲区等）。</summary>
            Public ReadOnly Property NonTrainableWeights As IReadOnlyList(Of Weight)
                Get
                    Return CollectWeights().
                        Where(Function(x) Not x.Value.RequiresGrad OrElse Not x.Value.Trainable).
                        Select(Function(x) x.Value).
                        ToArray()
                End Get
            End Property

            ''' <summary>本层及全部子层的正则化惩罚（每次前向后刷新）。</summary>
            Public ReadOnly Property Losses As IReadOnlyList(Of Variable)
                Get
                    Dim result As New List(Of Variable)(_losses)

                    For Each child As KeyValuePair(Of String, Layer) In _children
                        Call result.AddRange(child.Value.Losses)
                    Next

                    Return result
                End Get
            End Property

            ''' <summary>已注册的子层。</summary>
            Public ReadOnly Property ChildLayers As IReadOnlyList(Of KeyValuePair(Of String, Layer))
                Get
                    Return _children
                End Get
            End Property

            ''' <summary>本层自身参数个数。</summary>
            Public ReadOnly Property ParameterCount As Integer
                Get
                    Dim total As Integer = 0

                    For Each weight As Weight In _weights
                        total += weight.Length
                    Next

                    Return total
                End Get
            End Property

#Region "注册"

            ''' <summary>
            ''' 创建并注册一个权重。
            ''' </summary>
            ''' <param name="name">权重名（<c>kernel</c> / <c>bias</c> / <c>gamma</c> ...）</param>
            ''' <param name="value">初始数值</param>
            ''' <param name="regularizer">正则化器</param>
            ''' <param name="trainable">是否可训练</param>
            Protected Function AddWeight(name As String, value As Tensor,
                                         Optional regularizer As regularizers.Regularizer = Nothing,
                                         Optional trainable As Boolean = True) As Weight
                Dim weight As Weight

                If Me.DType = DType.Float32 Then
                    weight = New Weight(TensorF.FromDoubles(value.Data, value.Shape),
                                        name, regularizer, trainable)
                Else
                    weight = New Weight(value, name, regularizer, trainable)
                End If

                Call _weights.Add(weight)
                Return weight
            End Function

            ''' <summary>创建并注册一个单精度权重。</summary>
            ''' <param name="name">权重名</param>
            ''' <param name="value">初始数值</param>
            ''' <param name="regularizer">正则化器</param>
            ''' <param name="trainable">是否可训练</param>
            Protected Function AddWeight(name As String, value As TensorF,
                                         Optional regularizer As regularizers.Regularizer = Nothing,
                                         Optional trainable As Boolean = True) As Weight
                Dim weight As New Weight(value, name, regularizer, trainable)
                Call _weights.Add(weight)
                Return weight
            End Function

            ''' <summary>
            ''' 创建并注册一个权重（用初始化器生成数值）。
            ''' </summary>
            ''' <param name="name">权重名</param>
            ''' <param name="shape">形状</param>
            ''' <param name="initializer">初始化器（默认 Glorot 均匀）</param>
            ''' <param name="fanIn">扇入</param>
            ''' <param name="fanOut">扇出</param>
            ''' <param name="regularizer">正则化器</param>
            ''' <param name="trainable">是否可训练</param>
            Protected Function AddWeight(name As String, shape As Integer(),
                                         initializer As initializers.Initializer, fanIn As Integer, fanOut As Integer,
                                         Optional regularizer As regularizers.Regularizer = Nothing,
                                         Optional trainable As Boolean = True) As Weight
                Dim init As initializers.Initializer = If(initializer, New initializers.GlorotUniform())
                Return AddWeight(name, init.Call(shape, fanIn, fanOut), regularizer, trainable)
            End Function

            ''' <summary>注册子层（自动命名为 <paramref name="name"/>）。</summary>
            Protected Sub RegisterLayer(name As String, child As Layer)
                If String.IsNullOrEmpty(name) Then
                    Throw New ArgumentException("子层的注册名不能为空", NameOf(name))
                End If

                If child Is Nothing Then
                    Throw New ArgumentNullException(NameOf(child))
                End If

                If String.IsNullOrEmpty(child._name) Then
                    child._name = name
                End If

                Call _children.Add(New KeyValuePair(Of String, Layer)(name, child))
            End Sub

#End Region

#Region "前向"

            ''' <summary>
            ''' 创建权重（首次调用前自动执行一次）。默认实现不做任何事情。
            ''' </summary>
            ''' <param name="inputShape">首个输入的形状（可能含 <c>-1</c> 表示未知批量）</param>
            Protected Overridable Sub Build(inputShape As Integer())
            End Sub

            ''' <summary>
            ''' 推导输出形状（用于 <c>Summary</c> 与函数式建图）。默认原样返回。
            ''' </summary>
            Public Overridable Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Return CType(inputShape.Clone(), Integer())
            End Function

            ''' <summary>前向计算（自定义层重写此方法；返回 <c>Variable</c> 即自动可微）。</summary>
            Public Overridable Function [Call](x As Variable) As Variable
                Throw New NotImplementedException(
                    $"层 {Me.GetType().Name} 未实现 [Call](x As Variable)")
            End Function

            ''' <summary>多输入前向（合并层重写此方法）。</summary>
            Public Overridable Function [Call](inputs As Variable()) As Variable
                If inputs.Length = 1 Then
                    Return [Call](inputs(0))
                End If

                Throw New NotSupportedException(
                    $"层 {Me.GetType().Name} 不支持多输入，请重写 [Call](inputs As Variable())")
            End Function

            ''' <summary>调用层（自动完成构建、激活与建图）。</summary>
            Public Function Invoke(x As Variable) As Variable
                Return Invoke({x})
            End Function

            ''' <summary>调用层（自动完成构建、激活与建图）。</summary>
            Public Function Invoke(ParamArray inputs As Variable()) As Variable
                If inputs Is Nothing OrElse inputs.Length = 0 Then
                    Throw New ArgumentException("层调用至少需要一个输入", NameOf(inputs))
                End If

                For Each input As Variable In inputs
                    If input Is Nothing Then
                        Throw New ArgumentNullException(NameOf(inputs), "层调用的输入不能为空")
                    End If
                Next

                If Not _built Then
                    If inputs(0).DType <> Me.DType Then
                        Me.DType = inputs(0).DType
                    End If

                    Call Build(inputs(0).Shape)
                    _built = True
                End If

                _inputShape = CType(inputs(0).Shape.Clone(), Integer())

                If inputs(0).IsSymbolic Then
                    Dim outShape As Integer() = ComputeOutputShape(inputs(0).Shape)
                    Dim result As New Variable(outShape, symbolic:=True, dtype:=Me.DType)
                    result.Name = $"{Name}:out"
                    _outputShape = CType(outShape.Clone(), Integer())

                    Dim graph As FunctionGraph = GraphBuilding.OwnerOf(inputs(0))

                    If graph IsNot Nothing Then
                        Call graph.Record(Me, inputs, result)
                        Call GraphBuilding.Attach(result, graph)
                    End If

                    Return result
                End If

                Dim y As Variable

                If inputs.Length = 1 Then
                    y = [Call](inputs(0))
                Else
                    y = [Call](inputs)
                End If

                If Activation IsNot Nothing Then
                    y = Activation.[Call](y)
                End If

                _outputShape = y.Shape
                Call RefreshRegularizationLosses()
                Return y
            End Function

            Private Sub RefreshRegularizationLosses()
                Call _losses.Clear()

                For Each weight As Weight In _weights
                    If weight.Regularizer IsNot Nothing Then
                        Call _losses.Add(weight.Regularizer.[Call](weight))
                    End If
                Next
            End Sub

#End Region

#Region "枚举"

            ''' <summary>本层及全部子层的权重（带路径）。</summary>
            ''' <param name="prefix">路径前缀</param>
            Public Iterator Function CollectWeights(Optional prefix As String = "") As IEnumerable(Of KeyValuePair(Of String, Weight))
                For Each weight As Weight In _weights
                    Yield New KeyValuePair(Of String, Weight)(prefix & weight.Name, weight)
                Next

                For Each child As KeyValuePair(Of String, Layer) In _children
                    For Each item In child.Value.CollectWeights(prefix & child.Key & "/")
                        Yield item
                    Next
                Next
            End Function

            ''' <summary>递归收集所有层实例（含自身）。</summary>
            Public Iterator Function CollectLayers() As IEnumerable(Of Layer)
                Yield Me

                For Each child As KeyValuePair(Of String, Layer) In _children
                    For Each item As Layer In child.Value.CollectLayers()
                        Yield item
                    Next
                Next
            End Function

            ''' <summary>切换训练 / 推理模式（递归）。</summary>
            Public Overridable Sub SetTraining(training As Boolean)
                Me.IsTraining = training

                For Each child As KeyValuePair(Of String, Layer) In _children
                    child.Value.SetTraining(training)
                Next
            End Sub

            ''' <summary>导出本层配置。</summary>
            Public Overridable Function GetConfig() As JsonObject
                Dim config As New JsonObject()
                config("name") = JsonValue.Create(Name)
                config("trainable") = JsonValue.Create(Trainable)
                config("dtype") = JsonValue.Create(backend.name(Me.DType))
                Return config
            End Function

#End Region

#Region "命名"

            Private Function NextAutoName() As String
                Dim baseName As String = Me.GetType().Name.ToLowerInvariant()
                Dim candidate As String = baseName

                SyncLock _nameLock
                    Dim counter As Integer = 0

                    If _nameCounters.ContainsKey(baseName) Then
                        counter = _nameCounters(baseName)
                    End If

                    candidate = If(counter = 0, baseName, $"{baseName}_{counter}")

                    While _globalNames.Contains(candidate)
                        counter += 1
                        candidate = $"{baseName}_{counter}"
                    End While

                    _nameCounters(baseName) = counter + 1
                    Call _globalNames.Add(candidate)
                End SyncLock

                Return candidate
            End Function

#End Region

            Public Overrides Function ToString() As String
                Return $"{Me.GetType().Name}({Name})"
            End Function

        End Class

    End Namespace

End Namespace
