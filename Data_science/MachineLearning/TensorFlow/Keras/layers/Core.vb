' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/layers/Core.vb
'
'  核心层：Dense / Activation / Dropout / Flatten / Reshape / Identity
'  以及多输入合并层 Add / Subtract / Multiply / Average / Maximum / Minimum / Concatenate。
' /********************************************************************************/

Imports System.Text.Json.Nodes

Namespace Keras

    Namespace layers

        ''' <summary>层构造参数的通用解析工具。</summary>
        Friend Module LayerUtil

            ''' <summary>把字符串 / 激活函数对象解析成 <see cref="ActivationFunction"/>。</summary>
            Friend Function ResolveActivation(value As Object) As activations.ActivationFunction
                If value Is Nothing Then
                    Return Nothing
                End If

                Dim existing As activations.ActivationFunction = TryCast(value, ActivationFunction)

                If existing IsNot Nothing Then
                    Return existing
                End If

                Dim name As String = TryCast(value, String)

                If name IsNot Nothing Then
                    Return activations.create(name)
                End If

                Throw New ArgumentException($"无法解析激活函数：{value}")
            End Function

            ''' <summary>把字符串 / 初始化器对象解析成 <see cref="Initializer"/>。</summary>
            Friend Function ResolveInitializer(value As Object, fallback As initializers.Initializer) As initializers.Initializer
                If value Is Nothing Then
                    Return fallback
                End If

                Dim existing As initializers.Initializer = TryCast(value, Initializer)

                If existing IsNot Nothing Then
                    Return existing
                End If

                Dim name As String = TryCast(value, String)

                If name IsNot Nothing Then
                    Return initializers.create(name)
                End If

                Throw New ArgumentException($"无法解析初始化器：{value}")
            End Function

            ''' <summary>把字符串 / 正则化器对象解析成 <see cref="Regularizer"/>。</summary>
            Friend Function ResolveRegularizer(value As Object) As regularizers.Regularizer
                If value Is Nothing Then
                    Return Nothing
                End If

                Dim existing As regularizers.Regularizer = TryCast(value, Regularizer)

                If existing IsNot Nothing Then
                    Return existing
                End If

                Dim name As String = TryCast(value, String)

                If name IsNot Nothing Then
                    Return regularizers.create(name)
                End If

                Throw New ArgumentException($"无法解析正则化器：{value}")
            End Function

            Friend Function ActivationJson(fn As activations.ActivationFunction) As JsonObject
                If fn Is Nothing Then
                    Return Nothing
                End If

                Dim config As JsonObject = fn.GetConfig()

                If config Is Nothing Then
                    config = New JsonObject()
                End If

                config("class_name") = JsonValue.Create(fn.GetType().Name)
                Return config
            End Function

            Friend Function InitializerJson(init As initializers.Initializer) As JsonObject
                If init Is Nothing Then
                    Return Nothing
                End If

                Dim config As JsonObject = init.GetConfig()

                If config Is Nothing Then
                    config = New JsonObject()
                End If

                config("class_name") = JsonValue.Create(init.GetType().Name)
                Return config
            End Function

            Friend Function RegularizerJson(reg As regularizers.Regularizer) As JsonObject
                If reg Is Nothing Then
                    Return Nothing
                End If

                Dim config As JsonObject = reg.GetConfig()

                If config Is Nothing Then
                    config = New JsonObject()
                End If

                config("class_name") = JsonValue.Create(reg.GetType().Name)
                Return config
            End Function

            Friend Function ReadActivationJson(node As JsonObject) As activations.ActivationFunction
                If node Is Nothing Then
                    Return Nothing
                End If

                Return activations.from_config(JsonHelper.GetString(node, "class_name"), node)
            End Function

            Friend Function ReadInitializerJson(node As JsonObject, fallback As initializers.Initializer) As initializers.Initializer
                If node Is Nothing Then
                    Return fallback
                End If

                Return initializers.from_config(JsonHelper.GetString(node, "class_name"), node)
            End Function

            Friend Function ReadRegularizerJson(node As JsonObject) As regularizers.Regularizer
                If node Is Nothing Then
                    Return Nothing
                End If

                Return regularizers.from_config(JsonHelper.GetString(node, "class_name"), node)
            End Function

        End Module

        ''' <summary>全连接层：<c>y = x · W + b</c>，权重形状 <c>[in, units]</c>（与 Keras 一致）。</summary>
        Public Class Dense
            Inherits Layer

            Private ReadOnly _units As Integer
            Private ReadOnly _useBias As Boolean
            Private ReadOnly _kernelInitializer As initializers.Initializer
            Private ReadOnly _biasInitializer As initializers.Initializer
            Private ReadOnly _kernelRegularizer As regularizers.Regularizer
            Private ReadOnly _biasRegularizer As regularizers.Regularizer
            Private _kernel As Weight
            Private _bias As Weight

            ''' <summary>创建全连接层。</summary>
            ''' <param name="units">输出维度</param>
            ''' <param name="activation">激活函数（名称或 <see cref="ActivationFunction"/>）</param>
            ''' <param name="useBias">是否使用偏置</param>
            ''' <param name="kernelInitializer">卷积核初始化器</param>
            ''' <param name="biasInitializer">偏置初始化器</param>
            ''' <param name="kernelRegularizer">卷积核正则化器</param>
            ''' <param name="biasRegularizer">偏置正则化器</param>
            Public Sub New(units As Integer,
                           Optional activation As Object = Nothing,
                           Optional useBias As Boolean = True,
                           Optional kernelInitializer As Object = Nothing,
                           Optional biasInitializer As Object = Nothing,
                           Optional kernelRegularizer As Object = Nothing,
                           Optional biasRegularizer As Object = Nothing)
                If units <= 0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(units), "units 必须为正数")
                End If

                _units = units
                _useBias = useBias
                _kernelInitializer = LayerUtil.ResolveInitializer(kernelInitializer, New initializers.GlorotUniform())
                _biasInitializer = LayerUtil.ResolveInitializer(biasInitializer, New initializers.Zeros())
                _kernelRegularizer = LayerUtil.ResolveRegularizer(kernelRegularizer)
                _biasRegularizer = LayerUtil.ResolveRegularizer(biasRegularizer)

                Me.Activation = LayerUtil.ResolveActivation(activation)
            End Sub

            ''' <summary>输出维度。</summary>
            Public ReadOnly Property Units As Integer
                Get
                    Return _units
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
                Dim inputDim As Integer = inputShape(inputShape.Length - 1)

                If inputDim <= 0 Then
                    Throw New ArgumentException(
                        $"Dense 无法从形状 [{String.Join(", ", inputShape)}] 推断输入维度")
                End If

                _kernel = AddWeight("kernel", {inputDim, _units}, _kernelInitializer,
                                    inputDim, _units, _kernelRegularizer)

                If _useBias Then
                    _bias = AddWeight("bias", {_units}, _biasInitializer,
                                      inputDim, _units, _biasRegularizer)
                End If
            End Sub

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Dim result As Integer() = CType(inputShape.Clone(), Integer())
                result(result.Length - 1) = _units
                Return result
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim isVector As Boolean = x.Rank = 1
                Dim value As Variable = If(isVector, ops.reshape(x, 1, -1), x)

                If value.Shape(value.Rank - 1) <> _kernel.Shape(0) Then
                    Throw New ArgumentException(
                        $"Dense 期望最后一维为 {_kernel.Shape(0)}，实际为 " &
                        $"[{String.Join(", ", x.Shape)}]")
                End If

                Dim y As Variable = ops.matmul(value, _kernel)

                If _bias IsNot Nothing Then
                    y = ops.add(y, _bias)
                End If

                If isVector Then
                    y = ops.reshape(y, _units)
                End If

                Return y
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("units") = JsonValue.Create(_units)
                config("use_bias") = JsonValue.Create(_useBias)
                config("kernel_initializer") = LayerUtil.InitializerJson(_kernelInitializer)
                config("bias_initializer") = LayerUtil.InitializerJson(_biasInitializer)
                config("kernel_regularizer") = LayerUtil.RegularizerJson(_kernelRegularizer)
                config("bias_regularizer") = LayerUtil.RegularizerJson(_biasRegularizer)
                config("activation") = LayerUtil.ActivationJson(Me.Activation)
                Return config
            End Function

        End Class

        ''' <summary>激活层（无参数）。</summary>
        Public Class Activation
            Inherits Layer

            ''' <summary>创建激活层。</summary>
            ''' <param name="activation">激活函数（名称或 <see cref="ActivationFunction"/>）</param>
            Public Sub New(activation As Object)
                Me.Activation = LayerUtil.ResolveActivation(activation)

                If Me.Activation Is Nothing Then
                    Throw New ArgumentNullException(NameOf(activation))
                End If
            End Sub

            Public Overrides Function [Call](x As Variable) As Variable
                Return x
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("activation") = LayerUtil.ActivationJson(Me.Activation)
                Return config
            End Function

        End Class

        ''' <summary>Inverted Dropout 层。</summary>
        Public Class Dropout
            Inherits Layer

            Private ReadOnly _rate As Double

            ''' <summary>创建 Dropout 层。</summary>
            ''' <param name="rate">置零概率（<c>[0, 1)</c>）</param>
            Public Sub New(Optional rate As Double = 0.5)
                If rate < 0.0 OrElse rate >= 1.0 Then
                    Throw New ArgumentOutOfRangeException(NameOf(rate), "dropout 比率必须位于 [0, 1)")
                End If

                _rate = rate
            End Sub

            ''' <summary>置零概率。</summary>
            Public ReadOnly Property Rate As Double
                Get
                    Return _rate
                End Get
            End Property

            Public Overrides Function [Call](x As Variable) As Variable
                Return ops.dropout(x, _rate, Me.IsTraining)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("rate") = JsonValue.Create(_rate)
                Return config
            End Function

        End Class

        ''' <summary>展平层：保留批量维，其余维度压缩成一维。</summary>
        Public Class Flatten
            Inherits Layer

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Dim batch As Integer = If(inputShape.Length > 1, inputShape(0), 1)
                Dim total As Long = 1

                For i As Integer = If(inputShape.Length > 1, 1, 0) To inputShape.Length - 1
                    total *= inputShape(i)
                Next

                Return New Integer() {batch, CInt(total)}
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                If x.Rank = 1 Then
                    Return ops.reshape(x, 1, x.Shape(0))
                End If

                Dim batch As Integer = x.Shape(0)
                Dim total As Integer = x.Length \ batch
                Return ops.reshape(x, batch, total)
            End Function

        End Class

        ''' <summary>重排形状层（目标形状不含批量维）。</summary>
        Public Class Reshape
            Inherits Layer

            Private ReadOnly _target As Integer()

            ''' <summary>创建重排形状层。</summary>
            ''' <param name="targetShape">目标形状（不含批量维；可含一个 <c>-1</c>）</param>
            Public Sub New(targetShape As Integer())
                If targetShape Is Nothing OrElse targetShape.Length = 0 Then
                    Throw New ArgumentException("目标形状不能为空", NameOf(targetShape))
                End If

                _target = CType(targetShape.Clone(), Integer())
            End Sub

            ''' <summary>目标形状。</summary>
            Public ReadOnly Property TargetShape As Integer()
                Get
                    Return _target
                End Get
            End Property

            Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
                Dim result(_target.Length) As Integer
                result(0) = If(inputShape.Length > 1, inputShape(0), 1)

                For i As Integer = 0 To _target.Length - 1
                    result(i + 1) = _target(i)
                Next

                Return result
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Dim shape(_target.Length) As Integer
                shape(0) = If(x.Rank > 1, x.Shape(0), 1)

                For i As Integer = 0 To _target.Length - 1
                    shape(i + 1) = _target(i)
                Next

                Return ops.reshape(x, shape)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                JsonHelper.SetShape(config, "target_shape", _target)
                Return config
            End Function

        End Class

        ''' <summary>恒等层。</summary>
        Public Class Identity
            Inherits Layer

            Public Overrides Function [Call](x As Variable) As Variable
                Return x
            End Function

        End Class

        ''' <summary>用委托实现的轻量层（对应 <c>keras.layers.Lambda</c>，不可存档）。</summary>
        Public Class Lambda
            Inherits Layer

            Private ReadOnly _fn As Func(Of Variable, Variable)

            ''' <summary>创建 Lambda 层。</summary>
            ''' <param name="fn">前向函数</param>
            Public Sub New(fn As Func(Of Variable, Variable))
                _fn = fn
            End Sub

            Public Overrides Function [Call](x As Variable) As Variable
                Return _fn(x)
            End Function

        End Class

        ''' <summary>多输入合并层基类。</summary>
        Public MustInherit Class MergeLayer
            Inherits Layer

            ''' <summary>合并模式名。</summary>
            Public MustOverride ReadOnly Property MergeName As String

            ''' <summary>合并逻辑：把若干同形输入合成一个。</summary>
            Protected MustOverride Function Merge(inputs As Variable()) As Variable

            Public Overrides Function [Call](inputs As Variable()) As Variable
                Return Merge(inputs)
            End Function

            Public Overrides Function [Call](x As Variable) As Variable
                Return Merge({x})
            End Function

        End Class

        ''' <summary>逐元素相加。</summary>
        Public Class Add
            Inherits MergeLayer

            Public Overrides ReadOnly Property MergeName As String
                Get
                    Return "add"
                End Get
            End Property

            Protected Overrides Function Merge(inputs As Variable()) As Variable
                Dim result As Variable = inputs(0)

                For i As Integer = 1 To inputs.Length - 1
                    result = ops.add(result, inputs(i))
                Next

                Return result
            End Function

        End Class

        ''' <summary>逐元素相减（要求恰好两个输入）。</summary>
        Public Class Subtract
            Inherits MergeLayer

            Public Overrides ReadOnly Property MergeName As String
                Get
                    Return "subtract"
                End Get
            End Property

            Protected Overrides Function Merge(inputs As Variable()) As Variable
                If inputs.Length <> 2 Then
                    Throw New ArgumentException("Subtract 需要恰好两个输入")
                End If

                Return ops.subtract(inputs(0), inputs(1))
            End Function

        End Class

        ''' <summary>逐元素相乘。</summary>
        Public Class Multiply
            Inherits MergeLayer

            Public Overrides ReadOnly Property MergeName As String
                Get
                    Return "multiply"
                End Get
            End Property

            Protected Overrides Function Merge(inputs As Variable()) As Variable
                Dim result As Variable = inputs(0)

                For i As Integer = 1 To inputs.Length - 1
                    result = ops.multiply(result, inputs(i))
                Next

                Return result
            End Function

        End Class

        ''' <summary>逐元素取平均。</summary>
        Public Class Average
            Inherits MergeLayer

            Public Overrides ReadOnly Property MergeName As String
                Get
                    Return "average"
                End Get
            End Property

            Protected Overrides Function Merge(inputs As Variable()) As Variable
                Dim result As Variable = inputs(0)

                For i As Integer = 1 To inputs.Length - 1
                    result = ops.add(result, inputs(i))
                Next

                Return ops.divide(result, CDbl(inputs.Length))
            End Function

        End Class

        ''' <summary>逐元素取最大值。</summary>
        Public Class Maximum
            Inherits MergeLayer

            Public Overrides ReadOnly Property MergeName As String
                Get
                    Return "maximum"
                End Get
            End Property

            Protected Overrides Function Merge(inputs As Variable()) As Variable
                Dim result As Variable = inputs(0)

                For i As Integer = 1 To inputs.Length - 1
                    result = ops.maximum(result, inputs(i))
                Next

                Return result
            End Function

        End Class

        ''' <summary>逐元素取最小值。</summary>
        Public Class Minimum
            Inherits MergeLayer

            Public Overrides ReadOnly Property MergeName As String
                Get
                    Return "minimum"
                End Get
            End Property

            Protected Overrides Function Merge(inputs As Variable()) As Variable
                Dim result As Variable = inputs(0)

                For i As Integer = 1 To inputs.Length - 1
                    result = ops.minimum(result, inputs(i))
                Next

                Return result
            End Function

        End Class

        ''' <summary>沿指定轴拼接。</summary>
        Public Class Concatenate
            Inherits MergeLayer

            Private ReadOnly _axis As Integer

            ''' <summary>创建拼接层。</summary>
            ''' <param name="axis">拼接轴（默认最后一维）</param>
            Public Sub New(Optional axis As Integer = -1)
                _axis = axis
            End Sub

            ''' <summary>拼接轴。</summary>
            Public ReadOnly Property Axis As Integer
                Get
                    Return _axis
                End Get
            End Property

            Public Overrides ReadOnly Property MergeName As String
                Get
                    Return "concatenate"
                End Get
            End Property

            Protected Overrides Function Merge(inputs As Variable()) As Variable
                Return ops.concatenate(inputs, _axis)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As JsonObject = MyBase.GetConfig()
                config("axis") = JsonValue.Create(_axis)
                Return config
            End Function

        End Class

    End Namespace

End Namespace
