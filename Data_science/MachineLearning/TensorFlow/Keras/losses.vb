' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/losses.vb
'
'  损失函数。全部返回标量 Variable，反向由 GradientTape 自动完成。
' /********************************************************************************/

Imports System.Text.Json.Nodes

Namespace Keras
    Public Module losses

    ''' <summary>
    ''' 损失函数基类（对应 <c>keras.losses.Loss</c>）。
    ''' </summary>
    ''' <remarks>
    ''' 与 Keras 一样，<c>Call</c> 返回标量损失；不同的是这里返回 <see cref="Variable"/>，
    ''' 因此反传不需要额外的梯度公式。所有内置损失都按「批内均值」归约。
    ''' </remarks>
    Public MustInherit Class LossFunction

        ''' <summary>损失名（日志与存档用）。</summary>
        Public MustOverride ReadOnly Property Name As String

        ''' <summary>计算损失。</summary>
        ''' <param name="yTrue">真实标签（常量，不参与梯度）</param>
        ''' <param name="yPred">预测值（Variable）</param>
        Public MustOverride Function [Call](yTrue As Tensor, yPred As Variable) As Variable

        ''' <summary>导出配置。</summary>
        Public Overridable Function GetConfig() As JsonObject
            Return New JsonObject()
        End Function

        Protected Shared Function AsVariable(t As Tensor, Optional dtype As DType = DType.Float64) As Variable
            If dtype = DType.Float32 Then
                Return New Variable(TensorF.FromDoubles(t.Data, t.Shape), requiresGrad:=False)
            End If

            Return New Variable(t, requiresGrad:=False)
        End Function

        ''' <summary>
        ''' 把标签对齐到预测形状；元素总数相同则只做形状重排。
        ''' </summary>
        Protected Shared Function AlignTarget(yTrue As Tensor, yPred As Variable) As Tensor
            If yTrue.Shape.SequenceEqual(yPred.Shape) Then
                Return yTrue
            End If

            If yTrue.Length = yPred.Length Then
                Return Tensor.Wrap(yTrue.Data, yPred.Shape)
            End If

            Throw New ArgumentException(
                $"标签形状 [{String.Join(", ", yTrue.Shape)}] 与预测形状 " &
                $"[{String.Join(", ", yPred.Shape)}] 不兼容")
        End Function

        ''' <summary>把任意秩的预测摊平成 <c>[rows, cols]</c>，便于按最后一维归约。</summary>
        Protected Shared Function AsMatrix(y As Variable) As Variable
            If y.Rank = 2 Then
                Return y
            End If

            Dim cols As Integer = y.Shape(y.Rank - 1)
            Dim rows As Integer = y.Length \ cols
            Return ops.reshape(y, rows, cols)
        End Function

        Public Overrides Function ToString() As String
            Return Name
        End Function

    End Class

    ''' <summary>均方误差。</summary>
    Public Class MeanSquaredError
        Inherits LossFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "mean_squared_error"
            End Get
        End Property

        Public Overrides Function [Call](yTrue As Tensor, yPred As Variable) As Variable
            Dim target As Tensor = AlignTarget(yTrue, yPred)
            Dim diff As Variable = ops.subtract(yPred, AsVariable(target, yPred.DType))
            Return ops.mean(ops.square(diff))
        End Function

    End Class

    ''' <summary>平均绝对误差。</summary>
    Public Class MeanAbsoluteError
        Inherits LossFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "mean_absolute_error"
            End Get
        End Property

        Public Overrides Function [Call](yTrue As Tensor, yPred As Variable) As Variable
            Dim target As Tensor = AlignTarget(yTrue, yPred)
            Dim diff As Variable = ops.subtract(yPred, AsVariable(target, yPred.DType))
            Return ops.mean(ops.abs(diff))
        End Function

    End Class

    ''' <summary>Huber（Smooth L1）损失。</summary>
    Public Class Huber
        Inherits LossFunction

        Private ReadOnly _delta As Double

        ''' <summary>创建 Huber 损失。</summary>
        ''' <param name="delta">线性区阈值</param>
        Public Sub New(Optional delta As Double = 1.0)
            _delta = delta
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "huber"
            End Get
        End Property

        Public Overrides Function [Call](yTrue As Tensor, yPred As Variable) As Variable
            Dim target As Tensor = AlignTarget(yTrue, yPred)
            Dim diff As Variable = ops.subtract(yPred, AsVariable(target, yPred.DType))
            Dim quadratic As Variable = ops.multiply(ops.square(diff), 0.5)
            Dim linear As Variable = ops.multiply(
                ops.subtract(ops.abs(diff), _delta * 0.5), _delta)
            Return ops.mean(ops.minimum(quadratic, linear))
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("delta") = JsonValue.Create(_delta)
            Return config
        End Function

    End Class

    ''' <summary>二分类交叉熵。</summary>
    Public Class BinaryCrossentropy
        Inherits LossFunction

        Private ReadOnly _fromLogits As Boolean

        ''' <summary>创建二分类交叉熵。</summary>
        ''' <param name="from_logits">输入是 logits 而非概率</param>
        Public Sub New(Optional from_logits As Boolean = False)
            _fromLogits = from_logits
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "binary_crossentropy"
            End Get
        End Property

        Public Overrides Function [Call](yTrue As Tensor, yPred As Variable) As Variable
            Dim target As Tensor = AlignTarget(yTrue, yPred)

            If _fromLogits Then
                ' softplus(x) - x*y 等价于带 logits 的 BCE
                Dim sp As Variable = ops.softplus(yPred)
                Dim xy As Variable = ops.multiply(yPred, AsVariable(target, yPred.DType))
                Return ops.mean(ops.subtract(sp, xy))
            Else
                Dim p As Variable = ops.clip(yPred, 0.0000001, 0.9999999)
                Dim oneMinusP As Variable = ops.subtract(1.0, p)
                Dim left As Variable = ops.multiply(AsVariable(target, yPred.DType), ops.log(p))
                Dim right As Variable = ops.multiply(ops.subtract(1.0, AsVariable(target, yPred.DType)), ops.log(oneMinusP))
                Return ops.negative(ops.mean(ops.add(left, right)))
            End If
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("from_logits") = JsonValue.Create(_fromLogits)
            Return config
        End Function

    End Class

    ''' <summary>多分类交叉熵（标签为 one-hot）。</summary>
    Public Class CategoricalCrossentropy
        Inherits LossFunction

        Private ReadOnly _fromLogits As Boolean

        ''' <summary>创建多分类交叉熵。</summary>
        ''' <param name="from_logits">输入是 logits 而非概率</param>
        Public Sub New(Optional from_logits As Boolean = False)
            _fromLogits = from_logits
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "categorical_crossentropy"
            End Get
        End Property

        Public Overrides Function [Call](yTrue As Tensor, yPred As Variable) As Variable
            Dim matrix As Variable = AsMatrix(yPred)
            Dim target As Tensor = AlignTarget(yTrue, matrix)
            Dim logp As Variable

            If _fromLogits Then
                logp = ops.log_softmax(matrix, -1)
            Else
                logp = ops.log(ops.clip(matrix, 0.0000001, 1.0))
            End If

            Dim product As Variable = ops.multiply(AsVariable(target, yPred.DType), logp)
            Return ops.negative(ops.mean(ops.sum(product, -1, keepdims:=False)))
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("from_logits") = JsonValue.Create(_fromLogits)
            Return config
        End Function

    End Class

    ''' <summary>多分类交叉熵（标签为整数下标）。</summary>
    Public Class SparseCategoricalCrossentropy
        Inherits LossFunction

        Private ReadOnly _fromLogits As Boolean

        ''' <summary>创建稀疏多分类交叉熵。</summary>
        ''' <param name="from_logits">输入是 logits 而非概率</param>
        Public Sub New(Optional from_logits As Boolean = False)
            _fromLogits = from_logits
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "sparse_categorical_crossentropy"
            End Get
        End Property

        Public Overrides Function [Call](yTrue As Tensor, yPred As Variable) As Variable
            Dim matrix As Variable = AsMatrix(yPred)

            If yTrue.Length <> matrix.Shape(0) Then
                Throw New ArgumentException(
                    $"标签数量 {yTrue.Length} 与批样本数 {matrix.Shape(0)} 不一致")
            End If

            Dim logp As Variable

            If _fromLogits Then
                logp = ops.log_softmax(matrix, -1)
            Else
                logp = ops.log(ops.clip(matrix, 0.0000001, 1.0))
            End If

            Dim picked As Variable = ops.gather_last(logp, yTrue.Data)
            Return ops.negative(ops.mean(picked))
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("from_logits") = JsonValue.Create(_fromLogits)
            Return config
        End Function

    End Class


        ''' <summary>按名字取损失函数（支持 Keras 常见别名）。</summary>
        Public Function create(name As String) As LossFunction
            Select Case name.Replace("-", "_").Trim().ToLowerInvariant()
                Case "mean_squared_error", "mse"
                    Return New MeanSquaredError()
                Case "mean_absolute_error", "mae"
                    Return New MeanAbsoluteError()
                Case "huber", "smooth_l1"
                    Return New Huber()
                Case "binary_crossentropy", "bce"
                    Return New BinaryCrossentropy()
                Case "categorical_crossentropy", "cce"
                    Return New CategoricalCrossentropy()
                Case "sparse_categorical_crossentropy", "scce", "sparse_ce"
                    Return New SparseCategoricalCrossentropy()
                Case Else
                    Throw New ArgumentException($"未知的损失函数：{name}")
            End Select
        End Function

        ''' <summary>按类名与配置重建损失函数（存档用）。</summary>
        Public Function from_config(className As String, config As JsonObject) As LossFunction
            Select Case className
                Case "MeanSquaredError"
                    Return New MeanSquaredError()
                Case "MeanAbsoluteError"
                    Return New MeanAbsoluteError()
                Case "Huber"
                    Return New Huber(JsonHelper.GetDouble(config, "delta", 1.0))
                Case "BinaryCrossentropy"
                    Return New BinaryCrossentropy(JsonHelper.GetBool(config, "from_logits", False))
                Case "CategoricalCrossentropy"
                    Return New CategoricalCrossentropy(JsonHelper.GetBool(config, "from_logits", False))
                Case "SparseCategoricalCrossentropy"
                    Return New SparseCategoricalCrossentropy(JsonHelper.GetBool(config, "from_logits", False))
                Case Else
                    Throw New ArgumentException($"未知的损失函数类型：{className}")
            End Select
        End Function

    End Module

End Namespace
