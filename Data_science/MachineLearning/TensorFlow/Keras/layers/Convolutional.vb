' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/layers/Convolutional.vb
'
'  卷积与池化层（channel-last：(N, H, W, C)）。
'  same 补边用显式 ops.pad 完成，正向/反向直接复用现有卷积与池化内核。
' /********************************************************************************/

Imports System.Text.Json.Nodes
Imports std = System.Math

Namespace Keras

    Namespace layers

        ''' <summary>二维卷积层（对应 <c>keras.layers.Conv2D</c>）。</summary>
        ''' <remarks>
        ''' 目前只支持整数步长、<c>valid</c> / <c>same</c> 补边、<c>groups=1</c>，不支持 dilation。
        ''' </remarks>
        Public Class Conv2D
            Inherits Layer

            Private ReadOnly _filters As Integer
            Private ReadOnly _kernelSize As Integer
            Private ReadOnly _strides As Integer
            Private ReadOnly _padding As String
            Private ReadOnly _useBias As Boolean
            Private ReadOnly _kernelInitializer As initializers.Initializer
            Private ReadOnly _biasInitializer As initializers.Initializer
            Private ReadOnly _kernelRegularizer As regularizers.Regularizer
            Private ReadOnly _biasRegularizer As regularizers.Regularizer
            Private _kernel As Weight
            Private _bias As Weight

            ''' <summary>创建二维卷积层。</summary>
            ''' <param name="filters">输出通道数</param>
            ''' <param name="kernelSize">卷积核边长</param>
            ''' <param name="strides">步长</param>
            ''' <param name="padding"><c>valid</c> 或 <c>same</c></param>
            ''' <param name="activation">激活函数（名称或对象）</param>
            ''' <param name="useBias">是否使用偏置</param>
            ''' <param name="kernelInitializer">卷积核初始化器</param>
            ''' <param name="biasInitializer">偏置初始化器</param>
            ''' <param name="kernelRegularizer">卷积核正则化器</param>
            ''' <param name="biasRegularizer">偏置正则化器</param>
            Public Sub New(filters As Integer, kernelSize As Integer,
                           Optional strides As Integer = 1,
                           Optional padding As String = "valid",
                           Optional activation As Object = Nothing,
                           Optional useBias As Boolean = True,
                           Optional kernelInitializer As Object = Nothing,
                           Optional biasInitializer As Object = Nothing,
                           Optional kernelRegularizer As Object = Nothing,
                           Optional biasRegularizer As Object = Nothing)
                If filters <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(filters), "filters 必须为正数")
                End If

                If kernelSize <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(kernelSize), "kernelSize 必须为正数")
                End If

                If strides <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(strides), "strides 必须为正数")
                End If

                _filters = filters
                _kernelSize = kernelSize
                _strides = strides
                _padding = NormalizePadding(padding)
                _useBias = useBias
                _kernelInitializer = LayerUtil.ResolveInitializer(kernelInitializer, New initializers.GlorotUniform())
                _biasInitializer = LayerUtil.ResolveInitializer(biasInitializer, New initializers.Zeros())
                _kernelRegularizer = LayerUtil.ResolveRegularizer(kernelRegularizer)
                _biasRegularizer = LayerUtil.ResolveRegularizer(biasRegularizer)

                Me.Activation = LayerUtil.ResolveActivation(activation)
            End Sub

            Friend Shared Function NormalizePadding(padding As String) As String
                Dim value As String = If(padding, "valid").Trim().ToLowerInvariant()

                If value <> "valid" AndAlso value <> "same" Then
                    Throw New ArgumentException($"不支持的 padding：{padding}（只支持 valid / same）")
                End If

                Return value
            End Function

            ''' <summary>输出通道数。</summary>
            Public ReadOnly Property Filters As Integer
                Get
                    Return _filters
                End Get
            End Property

            ''' <summary>卷积核边长。</summary>
            Public ReadOnly Property KernelSize As Integer
                Get
                    Return _kernelSize
                End Get
            End Property

            ''' <summary>步长。</summary>
            Public ReadOnly Property Strides As Integer
                Get
                    Return _strides
                End Get
            End Property

            ''' <summary>补边方式。</summary>
            Public ReadOnly Property Padding As String
                Get
                    Return _padding
                End Get
            End Property

            ''' <summary>是否使用偏置。</summary>
            Public ReadOnly Property UseBias As Boolean
                Get
                    Return _useBias
                End Get
            End Property

            ''' <summary>卷积核权重。</summary>
            Public ReadOnly Property Kernel As Weight
                Get
                    Return _kernel
                End Get
            End Property

            ''' <summary>偏置权重。</summary>
            Public ReadOnly Property Bias As Weight
                Get
                    Return _bias
                End Get
            End Property

            Protected Overrides Sub Build(inputShape As Integer())
                If inputShape.Length <> 4 Then
                    Throw New ArgumentException(
                        $"Conv2D 需要 (N,H,W,C) 四维输入，实际为 [{String.Join(", ", inputShape)}]")
                End If

                Dim channels As Integer = inputShape(3)
                Dim fanIn As Integer = _kernelSize * _kernelSize * channels
                Dim fanOut As Integer = _kernelSize * _kernelSize * _filters
                Dim shape As Integer() = {_kernelSize, _kernelSize, channels, _filters}

                _kernel = AddWeight("kernel", shape, _kernelInitializer, fanIn, fanOut, _kernelRegularizer)

                If _useBias Then
                    _bias = AddWeight("bias", {_filters}, _biasInitializer, fanIn, fanOut, _biasRegularizer)
                End If
            End Sub

            Friend Shared Function OutputSize(inputSize As Integer, kernelSize As Integer,
                                              stride As Integer, padding As String) As Integer
                If padding = "same" Then
                    Return (inputSize + stride - 1) \ stride
                End If

                Return (inputSize - kernelSize) \ stride + 1
            End Function

            Friend Shared Sub ResolvePads(inputSize As Integer, kernelSize As Integer, stride As Integer,
                                          padding As String, ByRef before As Integer, ByRef after As Integer)
                If padding = "same" Then
                    Dim outSize As Integer = (inputSize + stride - 1) \ stride
                    Dim total As Integer = std.Max((outSize - 1) * stride + kernelSize - inputSize, 0)
                    before = total \ 2
                    after = total - before
                Else
                    before = 0
                    after = 0
                End If
            End Sub

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Dim outH As Integer = OutputSize(inputShape(1), _kernelSize, _strides, _padding)
                Dim outW As Integer = OutputSize(inputShape(2), _kernelSize, _strides, _padding)
                Return New Integer() {inputShape(0), outH, outW, _filters}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                If x.Rank <> 4 Then
                    Throw New ArgumentException(
                        $"Conv2D 需要 (N,H,W,C) 四维输入，实际为 [{String.Join(", ", x.Shape)}]")
                End If

                Dim top As Integer = 0, bottom As Integer = 0
                Dim left As Integer = 0, right As Integer = 0

                If _padding = "same" Then
                    Call ResolvePads(x.Shape(1), _kernelSize, _strides, _padding, top, bottom)
                    Call ResolvePads(x.Shape(2), _kernelSize, _strides, _padding, left, right)

                    Dim padded As Variable = ops.pad(x, top, bottom, left, right, 0.0)
                    Return ops.conv2d(padded, _kernel, _bias, _strides, 0)
                End If

                Return ops.conv2d(x, _kernel, _bias, _strides, 0)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("filters") = JsonValue.Create(_filters)
                config("kernel_size") = JsonValue.Create(_kernelSize)
                config("strides") = JsonValue.Create(_strides)
                config("padding") = JsonValue.Create(_padding)
                config("use_bias") = JsonValue.Create(_useBias)
                config("kernel_initializer") = LayerUtil.InitializerJson(_kernelInitializer)
                config("bias_initializer") = LayerUtil.InitializerJson(_biasInitializer)
                config("kernel_regularizer") = LayerUtil.RegularizerJson(_kernelRegularizer)
                config("bias_regularizer") = LayerUtil.RegularizerJson(_biasRegularizer)
                config("activation") = LayerUtil.ActivationJson(Me.Activation)
                Return config
            End Function

        End Class

        ''' <summary>二维最大池化层。</summary>
        Public Class MaxPooling2D
            Inherits Layer

            Private ReadOnly _poolSize As Integer
            Private ReadOnly _strides As Integer
            Private ReadOnly _padding As String

            ''' <summary>创建最大池化层。</summary>
            ''' <param name="poolSize">池化窗口边长</param>
            ''' <param name="strides">步长（<c>-1</c> 表示与窗口相同）</param>
            ''' <param name="padding"><c>valid</c> 或 <c>same</c></param>
            Public Sub New(Optional poolSize As Integer = 2,
                           Optional strides As Integer = -1,
                           Optional padding As String = "valid")
                If poolSize <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(poolSize), "poolSize 必须为正数")
                End If

                _poolSize = poolSize
                _strides = If(strides <= 0, poolSize, strides)
                _padding = Conv2D.NormalizePadding(padding)
            End Sub

            ''' <summary>池化窗口边长。</summary>
            Public ReadOnly Property PoolSize As Integer
                Get
                    Return _poolSize
                End Get
            End Property

            ''' <summary>步长。</summary>
            Public ReadOnly Property Strides As Integer
                Get
                    Return _strides
                End Get
            End Property

            ''' <summary>补边方式。</summary>
            Public ReadOnly Property Padding As String
                Get
                    Return _padding
                End Get
            End Property

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Dim outH As Integer = Conv2D.OutputSize(inputShape(1), _poolSize, _strides, _padding)
                Dim outW As Integer = Conv2D.OutputSize(inputShape(2), _poolSize, _strides, _padding)
                Return New Integer() {inputShape(0), outH, outW, inputShape(3)}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                If _padding = "same" Then
                    Dim top As Integer = 0, bottom As Integer = 0
                    Dim left As Integer = 0, right As Integer = 0

                    Call Conv2D.ResolvePads(x.Shape(1), _poolSize, _strides, _padding, top, bottom)
                    Call Conv2D.ResolvePads(x.Shape(2), _poolSize, _strides, _padding, left, right)

                    Dim padded As Variable = ops.pad(x, top, bottom, left, right, Double.NegativeInfinity)
                    Return ops.max_pool2d(padded, _poolSize, _strides, 0)
                End If

                Return ops.max_pool2d(x, _poolSize, _strides, 0)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("pool_size") = JsonValue.Create(_poolSize)
                config("strides") = JsonValue.Create(_strides)
                config("padding") = JsonValue.Create(_padding)
                Return config
            End Function

        End Class

        ''' <summary>二维平均池化层（补边区不计入分母）。</summary>
        Public Class AveragePooling2D
            Inherits Layer

            Private ReadOnly _poolSize As Integer
            Private ReadOnly _strides As Integer
            Private ReadOnly _padding As String

            ''' <summary>创建平均池化层。</summary>
            ''' <param name="poolSize">池化窗口边长</param>
            ''' <param name="strides">步长（<c>-1</c> 表示与窗口相同）</param>
            ''' <param name="padding"><c>valid</c> 或 <c>same</c></param>
            Public Sub New(Optional poolSize As Integer = 2,
                           Optional strides As Integer = -1,
                           Optional padding As String = "valid")
                If poolSize <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(poolSize), "poolSize 必须为正数")
                End If

                _poolSize = poolSize
                _strides = If(strides <= 0, poolSize, strides)
                _padding = Conv2D.NormalizePadding(padding)
            End Sub

            ''' <summary>池化窗口边长。</summary>
            Public ReadOnly Property PoolSize As Integer
                Get
                    Return _poolSize
                End Get
            End Property

            ''' <summary>步长。</summary>
            Public ReadOnly Property Strides As Integer
                Get
                    Return _strides
                End Get
            End Property

            ''' <summary>补边方式。</summary>
            Public ReadOnly Property Padding As String
                Get
                    Return _padding
                End Get
            End Property

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Dim outH As Integer = Conv2D.OutputSize(inputShape(1), _poolSize, _strides, _padding)
                Dim outW As Integer = Conv2D.OutputSize(inputShape(2), _poolSize, _strides, _padding)
                Return New Integer() {inputShape(0), outH, outW, inputShape(3)}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                If _padding = "same" Then
                    Dim top As Integer = 0, bottom As Integer = 0
                    Dim left As Integer = 0, right As Integer = 0

                    Call Conv2D.ResolvePads(x.Shape(1), _poolSize, _strides, _padding, top, bottom)
                    Call Conv2D.ResolvePads(x.Shape(2), _poolSize, _strides, _padding, left, right)

                    Return ops.average_pool2d(x, _poolSize, _strides, top, bottom, left, right)
                End If

                Return ops.average_pool2d(x, _poolSize, _strides, 0, 0, 0, 0)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("pool_size") = JsonValue.Create(_poolSize)
                config("strides") = JsonValue.Create(_strides)
                config("padding") = JsonValue.Create(_padding)
                Return config
            End Function

        End Class

        ''' <summary>全局平均池化：(N,H,W,C) → (N,C)。</summary>
        Public Class GlobalAveragePooling2D
            Inherits Layer

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Return New Integer() {inputShape(0), inputShape(3)}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim value As Variable = ops.mean(x, 1, keepdims:=True)
                value = ops.mean(value, 2, keepdims:=True)
                Return ops.reshape(value, x.Shape(0), x.Shape(3))
            End Function

        End Class

        ''' <summary>全局最大池化：(N,H,W,C) → (N,C)。</summary>
        Public Class GlobalMaxPooling2D
            Inherits Layer

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Return New Integer() {inputShape(0), inputShape(3)}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim value As Variable = ops.max(x, 1, keepdims:=True)
                value = ops.max(value, 2, keepdims:=True)
                Return ops.reshape(value, x.Shape(0), x.Shape(3))
            End Function

        End Class

    End Namespace

End Namespace
