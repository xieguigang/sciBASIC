' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/regularizers.vb
'
'  权重正则化器（对应 keras.regularizers.*）。返回标量惩罚 Variable，
'  由 Layer.Losses 汇总进总损失。
' /********************************************************************************/

Imports System.Text.Json.Nodes

Namespace Keras

    ''' <summary>正则化器入口与类型（对应 <c>keras.regularizers</c>）。</summary>
    Public Module regularizers

        ''' <summary>按名字取正则化器（<c>l1</c> / <c>l2</c> / <c>l1_l2</c>）。</summary>
        Public Function create(name As String) As Regularizer
            Select Case name.Trim().ToLowerInvariant()
                Case "l1"
                    Return New L1()
                Case "l2"
                    Return New L2()
                Case "l1_l2", "l1l2"
                    Return New L1L2()
                Case Else
                    Throw New ArgumentException($"未知的正则化器：{name}")
            End Select
        End Function

        ''' <summary>按类名与配置重建正则化器（存档用）。</summary>
        Public Function from_config(className As String, config As JsonObject) As Regularizer
            Select Case className
                Case "L1"
                    Return New L1(JsonHelper.GetDouble(config, "l1", 0.01))
                Case "L2"
                    Return New L2(JsonHelper.GetDouble(config, "l2", 0.01))
                Case "L1L2"
                    Return New L1L2(JsonHelper.GetDouble(config, "l1", 0.01),
                                    JsonHelper.GetDouble(config, "l2", 0.01))
                Case Else
                    Throw New ArgumentException($"未知的正则化器类型：{className}")
            End Select
        End Function

        ''' <summary>
        ''' 权重正则化器基类（对应 <c>keras.regularizers.Regularizer</c>）。
        ''' </summary>
        ''' <remarks>
        ''' <see cref="Call"/> 返回标量 <see cref="Variable"/>；由于它由 <see cref="ops"/> 组合而成，
        ''' 反向传播会同时把惩罚的梯度写回权重，因此不需要单独实现反向。
        ''' </remarks>
        Public MustInherit Class Regularizer

            ''' <summary>正则化器类名（存档用）。</summary>
            Public MustOverride ReadOnly Property Name As String

            ''' <summary>计算惩罚项。</summary>
            ''' <param name="weight">被正则化的权重</param>
            Public MustOverride Function [Call](weight As Variable) As Variable

            ''' <summary>导出配置。</summary>
            Public Overridable Function GetConfig() As JsonObject
                Return New JsonObject()
            End Function

            Public Overrides Function ToString() As String
                Return Name
            End Function

        End Class

        ''' <summary>L1 正则化：<c>l1 * sum(|w|)</c>。</summary>
        Public Class L1
            Inherits Regularizer

            Private ReadOnly _l1 As Double

            ''' <summary>创建 L1 正则化器。</summary>
            ''' <param name="l1">惩罚系数</param>
            Public Sub New(Optional l1 As Double = 0.01)
                _l1 = l1
            End Sub

            Public Overrides ReadOnly Property Name As String
                Get
                    Return "L1"
                End Get
            End Property

            Public Overrides Function [Call](weight As Variable) As Variable
                Return ops.multiply(ops.sum(ops.abs(weight)), _l1)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As New JsonObject()
                config("l1") = JsonValue.Create(_l1)
                Return config
            End Function

        End Class

        ''' <summary>L2 正则化：<c>l2 * sum(w²)</c>。</summary>
        Public Class L2
            Inherits Regularizer

            Private ReadOnly _l2 As Double

            ''' <summary>创建 L2 正则化器。</summary>
            ''' <param name="l2">惩罚系数</param>
            Public Sub New(Optional l2 As Double = 0.01)
                _l2 = l2
            End Sub

            Public Overrides ReadOnly Property Name As String
                Get
                    Return "L2"
                End Get
            End Property

            Public Overrides Function [Call](weight As Variable) As Variable
                Return ops.multiply(ops.sum(ops.square(weight)), _l2)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As New JsonObject()
                config("l2") = JsonValue.Create(_l2)
                Return config
            End Function

        End Class

        ''' <summary>L1 + L2 正则化。</summary>
        Public Class L1L2
            Inherits Regularizer

            Private ReadOnly _l1 As Double
            Private ReadOnly _l2 As Double

            ''' <summary>创建 L1+L2 正则化器。</summary>
            ''' <param name="l1">L1 惩罚系数</param>
            ''' <param name="l2">L2 惩罚系数</param>
            Public Sub New(Optional l1 As Double = 0.01, Optional l2 As Double = 0.01)
                _l1 = l1
                _l2 = l2
            End Sub

            Public Overrides ReadOnly Property Name As String
                Get
                    Return "L1L2"
                End Get
            End Property

            Public Overrides Function [Call](weight As Variable) As Variable
                Dim l1Term As Variable = ops.multiply(ops.sum(ops.abs(weight)), _l1)
                Dim l2Term As Variable = ops.multiply(ops.sum(ops.square(weight)), _l2)
                Return ops.add(l1Term, l2Term)
            End Function

            Public Overrides Function GetConfig() As JsonObject
                Dim config As New JsonObject()
                config("l1") = JsonValue.Create(_l1)
                config("l2") = JsonValue.Create(_l2)
                Return config
            End Function

        End Class

    End Module

End Namespace
