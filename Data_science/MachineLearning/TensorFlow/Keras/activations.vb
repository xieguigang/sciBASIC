' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/activations.vb
'
'  激活函数集合。全部返回 Variable，因此可直接嵌进自定义层。
' /********************************************************************************/

Imports System.Text.Json.Nodes

Namespace Keras

    ''' <summary>
    ''' 激活函数基类（对应 <c>keras.activations</c> 与 <c>keras.layers.Activation</c> 的参数）。
    ''' </summary>
    Public MustInherit Class ActivationFunction

        ''' <summary>激活函数名（存档用）。</summary>
        Public MustOverride ReadOnly Property Name As String

        ''' <summary>对输入施加激活。</summary>
        Public MustOverride Function [Call](x As Variable) As Variable

        ''' <summary>导出配置。</summary>
        Public Overridable Function GetConfig() As JsonObject
            Return New JsonObject()
        End Function

        Public Overrides Function ToString() As String
            Return Name
        End Function

    End Class

    ''' <summary>线性激活（恒等映射）。</summary>
    Public Class Linear
        Inherits ActivationFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "linear"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return x
        End Function

    End Class

    ''' <summary>ReLU 激活。</summary>
    Public Class ReLU
        Inherits ActivationFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "relu"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.relu(x)
        End Function

    End Class

    ''' <summary>LeakyReLU 激活。</summary>
    Public Class LeakyReLU
        Inherits ActivationFunction

        Private ReadOnly _alpha As Double

        ''' <summary>创建 LeakyReLU。</summary>
        ''' <param name="alpha">负半轴斜率（Keras 默认 0.3）</param>
        Public Sub New(Optional alpha As Double = 0.3)
            _alpha = alpha
        End Sub

        ''' <summary>负半轴斜率。</summary>
        Public ReadOnly Property Alpha As Double
            Get
                Return _alpha
            End Get
        End Property

        Public Overrides ReadOnly Property Name As String
            Get
                Return "leaky_relu"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.leaky_relu(x, _alpha)
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("alpha") = JsonValue.Create(_alpha)
            Return config
        End Function

    End Class

    ''' <summary>ELU 激活。</summary>
    Public Class ELU
        Inherits ActivationFunction

        Private ReadOnly _alpha As Double

        ''' <summary>创建 ELU。</summary>
        ''' <param name="alpha">负半轴幅度</param>
        Public Sub New(Optional alpha As Double = 1.0)
            _alpha = alpha
        End Sub

        Public ReadOnly Property Alpha As Double
            Get
                Return _alpha
            End Get
        End Property

        Public Overrides ReadOnly Property Name As String
            Get
                Return "elu"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.elu(x, _alpha)
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("alpha") = JsonValue.Create(_alpha)
            Return config
        End Function

    End Class

    ''' <summary>SELU 激活：<c>scale * elu(x, alpha)</c>。</summary>
    Public Class SELU
        Inherits ActivationFunction

        Private Const Scale As Double = 1.0507009873554805
        Private Const Alpha As Double = 1.6732632423543772

        Public Overrides ReadOnly Property Name As String
            Get
                Return "selu"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.multiply(ops.elu(x, Alpha), Scale)
        End Function

    End Class

    ''' <summary>GELU 激活。</summary>
    Public Class GELU
        Inherits ActivationFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "gelu"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.gelu(x)
        End Function

    End Class

    ''' <summary>Swish / SiLU 激活。</summary>
    Public Class Swish
        Inherits ActivationFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "swish"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.swish(x)
        End Function

    End Class

    ''' <summary>Sigmoid 激活。</summary>
    Public Class Sigmoid
        Inherits ActivationFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "sigmoid"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.sigmoid(x)
        End Function

    End Class

    ''' <summary>Tanh 激活。</summary>
    Public Class Tanh
        Inherits ActivationFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "tanh"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.tanh(x)
        End Function

    End Class

    ''' <summary>Softmax 激活。</summary>
    Public Class Softmax
        Inherits ActivationFunction

        Private ReadOnly _axis As Integer

        ''' <summary>创建 Softmax。</summary>
        ''' <param name="axis">计算轴（默认最后一维）</param>
        Public Sub New(Optional axis As Integer = -1)
            _axis = axis
        End Sub

        Public ReadOnly Property Axis As Integer
            Get
                Return _axis
            End Get
        End Property

        Public Overrides ReadOnly Property Name As String
            Get
                Return "softmax"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.softmax(x, _axis)
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("axis") = JsonValue.Create(_axis)
            Return config
        End Function

    End Class

    ''' <summary>Softplus 激活。</summary>
    Public Class Softplus
        Inherits ActivationFunction

        Public Overrides ReadOnly Property Name As String
            Get
                Return "softplus"
            End Get
        End Property

        Public Overrides Function [Call](x As Variable) As Variable
            Return ops.softplus(x)
        End Function

    End Class

    ''' <summary>激活函数工厂与函数式入口。</summary>
    Public Module activations

        ''' <summary>按名字取激活函数（支持 Keras 常见别名）。</summary>
        Public Function create(name As String) As ActivationFunction
            Select Case name.Trim().ToLowerInvariant()
                Case "linear", "identity", "none"
                    Return New Linear()
                Case "relu"
                    Return New ReLU()
                Case "leaky_relu", "leakyrelu"
                    Return New LeakyReLU()
                Case "elu"
                    Return New ELU()
                Case "selu"
                    Return New SELU()
                Case "gelu"
                    Return New GELU()
                Case "swish", "silu"
                    Return New Swish()
                Case "sigmoid"
                    Return New Sigmoid()
                Case "tanh"
                    Return New Tanh()
                Case "softmax"
                    Return New Softmax()
                Case "softplus"
                    Return New Softplus()
                Case Else
                    Throw New ArgumentException($"未知的激活函数：{name}")
            End Select
        End Function

        ''' <summary>取激活函数名（存档用）。</summary>
        Public Function serialize(fn As ActivationFunction) As String
            If fn Is Nothing Then
                Return Nothing
            End If

            Return fn.Name
        End Function

        ''' <summary>按类名与配置重建激活函数（存档用）。</summary>
        Public Function from_config(className As String, config As JsonObject) As ActivationFunction
            Select Case className
                Case "Linear"
                    Return New Linear()
                Case "ReLU"
                    Return New ReLU()
                Case "LeakyReLU"
                    Return New LeakyReLU(JsonHelper.GetDouble(config, "alpha", 0.3))
                Case "ELU"
                    Return New ELU(JsonHelper.GetDouble(config, "alpha", 1.0))
                Case "SELU"
                    Return New SELU()
                Case "GELU"
                    Return New GELU()
                Case "Swish"
                    Return New Swish()
                Case "Sigmoid"
                    Return New Sigmoid()
                Case "Tanh"
                    Return New Tanh()
                Case "Softmax"
                    Return New Softmax(JsonHelper.GetInt(config, "axis", -1))
                Case "Softplus"
                    Return New Softplus()
                Case Else
                    Throw New ArgumentException($"未知的激活函数类型：{className}")
            End Select
        End Function

        ''' <summary>relu(x)。</summary>
        Public Function relu(x As Variable) As Variable
            Return ops.relu(x)
        End Function

        ''' <summary>sigmoid(x)。</summary>
        Public Function sigmoid(x As Variable) As Variable
            Return ops.sigmoid(x)
        End Function

        ''' <summary>tanh(x)。</summary>
        Public Function tanh(x As Variable) As Variable
            Return ops.tanh(x)
        End Function

        ''' <summary>softmax(x)。</summary>
        Public Function softmax(x As Variable, Optional axis As Integer = -1) As Variable
            Return ops.softmax(x, axis)
        End Function

        ''' <summary>gelu(x)。</summary>
        Public Function gelu(x As Variable) As Variable
            Return ops.gelu(x)
        End Function

        ''' <summary>swish(x)。</summary>
        Public Function swish(x As Variable) As Variable
            Return ops.swish(x)
        End Function

        ''' <summary>elu(x)。</summary>
        Public Function elu(x As Variable, Optional alpha As Double = 1.0) As Variable
            Return ops.elu(x, alpha)
        End Function

        ''' <summary>leaky_relu(x)。</summary>
        Public Function leaky_relu(x As Variable, Optional alpha As Double = 0.3) As Variable
            Return ops.leaky_relu(x, alpha)
        End Function

    End Module

End Namespace
