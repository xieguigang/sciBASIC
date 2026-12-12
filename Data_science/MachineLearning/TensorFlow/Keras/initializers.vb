' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/initializers.vb
'
'  权重初始化器。fanIn / fanOut 由调用方根据层的语义计算并传入。
' /********************************************************************************/

Imports System.Text.Json.Nodes
Imports std = System.Math

Namespace Keras

    ''' <summary>
    ''' 权重初始化器基类（对应 <c>keras.initializers</c>）。
    ''' </summary>
    Public MustInherit Class Initializer

        ''' <summary>初始化器名（存档用）。</summary>
        Public MustOverride ReadOnly Property Name As String

        ''' <summary>生成指定形状的初始权重。</summary>
        ''' <param name="shape">目标形状</param>
        ''' <param name="fanIn">扇入（决定缩放幅度）</param>
        ''' <param name="fanOut">扇出</param>
        Public MustOverride Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor

        ''' <summary>导出配置。</summary>
        Public Overridable Function GetConfig() As JsonObject
            Return New JsonObject()
        End Function

        Protected Shared Function FillUniform(shape As Integer(), low As Double, high As Double) As Tensor
            Dim total As Integer = KerasBackend.SizeOf(shape)
            Dim data(total - 1) As Double

            For i As Integer = 0 To total - 1
                data(i) = low + (high - low) * KerasBackend.NextDouble()
            Next

            Return New Tensor(data, shape)
        End Function

        Protected Shared Function FillNormal(shape As Integer(), mean As Double, stdDev As Double) As Tensor
            Dim total As Integer = KerasBackend.SizeOf(shape)
            Dim data(total - 1) As Double

            For i As Integer = 0 To total - 1
                data(i) = mean + stdDev * KerasBackend.NextNormal()
            Next

            Return New Tensor(data, shape)
        End Function

        Protected Shared Function FillValue(shape As Integer(), value As Double) As Tensor
            Dim total As Integer = KerasBackend.SizeOf(shape)
            Dim data(total - 1) As Double
            Call Array.Fill(data, value)
            Return New Tensor(data, shape)
        End Function

        Public Overrides Function ToString() As String
            Return Name
        End Function

    End Class

    ''' <summary>Glorot 均匀初始化（Keras 中 Dense 的默认值）。</summary>
    Public Class GlorotUniform
        Inherits Initializer

        Public Overrides ReadOnly Property Name As String
            Get
                Return "glorot_uniform"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Dim limit As Double = std.Sqrt(6.0 / (fanIn + fanOut))
            Return FillUniform(shape, -limit, limit)
        End Function

    End Class

    ''' <summary>Glorot 正态初始化。</summary>
    Public Class GlorotNormal
        Inherits Initializer

        Public Overrides ReadOnly Property Name As String
            Get
                Return "glorot_normal"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Dim stdDev As Double = std.Sqrt(2.0 / (fanIn + fanOut))
            Return FillNormal(shape, 0.0, stdDev)
        End Function

    End Class

    ''' <summary>He 正态初始化（ReLU 网络推荐）。</summary>
    Public Class HeNormal
        Inherits Initializer

        Public Overrides ReadOnly Property Name As String
            Get
                Return "he_normal"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Return FillNormal(shape, 0.0, std.Sqrt(2.0 / fanIn))
        End Function

    End Class

    ''' <summary>He 均匀初始化。</summary>
    Public Class HeUniform
        Inherits Initializer

        Public Overrides ReadOnly Property Name As String
            Get
                Return "he_uniform"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Dim limit As Double = std.Sqrt(6.0 / fanIn)
            Return FillUniform(shape, -limit, limit)
        End Function

    End Class

    ''' <summary>正态随机初始化。</summary>
    Public Class RandomNormal
        Inherits Initializer

        Private ReadOnly _mean As Double
        Private ReadOnly _stdDev As Double

        ''' <summary>创建正态随机初始化器。</summary>
        ''' <param name="mean">均值</param>
        ''' <param name="stdDev">标准差</param>
        Public Sub New(Optional mean As Double = 0.0, Optional stdDev As Double = 0.05)
            _mean = mean
            _stdDev = stdDev
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "random_normal"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Return FillNormal(shape, _mean, _stdDev)
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("mean") = JsonValue.Create(_mean)
            config("stddev") = JsonValue.Create(_stdDev)
            Return config
        End Function

    End Class

    ''' <summary>均匀随机初始化。</summary>
    Public Class RandomUniform
        Inherits Initializer

        Private ReadOnly _min As Double
        Private ReadOnly _max As Double

        ''' <summary>创建均匀随机初始化器。</summary>
        ''' <param name="min">下界</param>
        ''' <param name="max">上界</param>
        Public Sub New(Optional min As Double = -0.05, Optional max As Double = 0.05)
            _min = min
            _max = max
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "random_uniform"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Return FillUniform(shape, _min, _max)
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("min") = JsonValue.Create(_min)
            config("max") = JsonValue.Create(_max)
            Return config
        End Function

    End Class

    ''' <summary>全零初始化。</summary>
    Public Class Zeros
        Inherits Initializer

        Public Overrides ReadOnly Property Name As String
            Get
                Return "zeros"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Return Tensor.Zeros(shape)
        End Function

    End Class

    ''' <summary>全一初始化。</summary>
    Public Class Ones
        Inherits Initializer

        Public Overrides ReadOnly Property Name As String
            Get
                Return "ones"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Return Tensor.Ones(shape)
        End Function

    End Class

    ''' <summary>常量初始化。</summary>
    Public Class Constant
        Inherits Initializer

        Private ReadOnly _value As Double

        ''' <summary>创建常量初始化器。</summary>
        ''' <param name="value">常量值</param>
        Public Sub New(Optional value As Double = 0.0)
            _value = value
        End Sub

        Public Overrides ReadOnly Property Name As String
            Get
                Return "constant"
            End Get
        End Property

        Public Overrides Function [Call](shape As Integer(), fanIn As Integer, fanOut As Integer) As Tensor
            Return FillValue(shape, _value)
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As New JsonObject()
            config("value") = JsonValue.Create(_value)
            Return config
        End Function

    End Class

    ''' <summary>初始化器工厂。</summary>
    Public Module initializers

        ''' <summary>按名字取初始化器。</summary>
        Public Function create(name As String) As Initializer
            Select Case name.Trim().ToLowerInvariant()
                Case "glorot_uniform", "xavier_uniform"
                    Return New GlorotUniform()
                Case "glorot_normal", "xavier_normal"
                    Return New GlorotNormal()
                Case "he_normal"
                    Return New HeNormal()
                Case "he_uniform"
                    Return New HeUniform()
                Case "random_normal"
                    Return New RandomNormal()
                Case "random_uniform"
                    Return New RandomUniform()
                Case "zeros"
                    Return New Zeros()
                Case "ones"
                    Return New Ones()
                Case "constant"
                    Return New Constant()
                Case Else
                    Throw New ArgumentException($"未知的初始化器：{name}")
            End Select
        End Function

        ''' <summary>按类名与配置重建初始化器（存档用）。</summary>
        Public Function from_config(className As String, config As JsonObject) As Initializer
            Select Case className
                Case "GlorotUniform"
                    Return New GlorotUniform()
                Case "GlorotNormal"
                    Return New GlorotNormal()
                Case "HeNormal"
                    Return New HeNormal()
                Case "HeUniform"
                    Return New HeUniform()
                Case "RandomNormal"
                    Return New RandomNormal(JsonHelper.GetDouble(config, "mean", 0.0),
                                            JsonHelper.GetDouble(config, "stddev", 0.05))
                Case "RandomUniform"
                    Return New RandomUniform(JsonHelper.GetDouble(config, "min", -0.05),
                                             JsonHelper.GetDouble(config, "max", 0.05))
                Case "Zeros"
                    Return New Zeros()
                Case "Ones"
                    Return New Ones()
                Case "Constant"
                    Return New Constant(JsonHelper.GetDouble(config, "value", 0.0))
                Case Else
                    Throw New ArgumentException($"未知的初始化器类型：{className}")
            End Select
        End Function

    End Module

End Namespace
