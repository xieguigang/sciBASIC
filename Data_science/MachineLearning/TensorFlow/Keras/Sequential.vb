' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/Sequential.vb
'
'  顺序模型：层按添加顺序依次前向。
' /********************************************************************************/

Imports System.Text.Json.Nodes

Namespace Keras

    ''' <summary>
    ''' 顺序模型（对应 <c>keras.Sequential</c>）。
    ''' </summary>
    Public Class Sequential
        Inherits Model

        Private ReadOnly _layers As New List(Of layers.Layer)()
        Private ReadOnly _keys As New List(Of String)()

        ''' <summary>创建空顺序模型。</summary>
        Public Sub New()
        End Sub

        ''' <summary>用一组层创建顺序模型。</summary>
        ''' <param name="layerList">层（按前向顺序）</param>
        Public Sub New(ParamArray layerList As layers.Layer())
            If layerList IsNot Nothing Then
                For Each item As layers.Layer In layerList
                    Call Add(item)
                Next
            End If
        End Sub

        ''' <summary>用指定精度和一组层创建顺序模型。</summary>
        ''' <param name="dtype">权重精度</param>
        ''' <param name="layerList">层（按前向顺序）</param>
        Public Sub New(dtype As DType, ParamArray layerList As layers.Layer())
            Me.DType = dtype

            If layerList IsNot Nothing Then
                For Each item As layers.Layer In layerList
                    Call Add(item)
                Next
            End If
        End Sub

        ''' <summary>已添加的层。</summary>
        Public ReadOnly Property Layers As IReadOnlyList(Of layers.Layer)
            Get
                Return _layers
            End Get
        End Property

        ''' <summary>追加一层。</summary>
        Public Sub Add(layer As layers.Layer)
            If layer Is Nothing Then
                Throw New ArgumentNullException(NameOf(layer))
            End If

            Dim key As String = MakeUniqueKey(layer.Name)
            layer.DType = Me.DType
            Call _keys.Add(key)
            Call _layers.Add(layer)
            Call RegisterLayer(key, layer)
        End Sub

        ''' <summary>移除最后一层。</summary>
        Public Sub Pop()
            If _layers.Count = 0 Then
                Return
            End If

            Call _layers.RemoveAt(_layers.Count - 1)
            Call _keys.RemoveAt(_keys.Count - 1)
        End Sub

        Private Function MakeUniqueKey(baseName As String) As String
            Dim candidate As String = baseName
            Dim suffix As Integer = 0

            While _keys.Contains(candidate)
                suffix += 1
                candidate = $"{baseName}_{suffix}"
            End While

            Return candidate
        End Function

        Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
            Dim shape As Integer() = inputShape

            For Each item As layers.Layer In _layers
                shape = item.ComputeOutputShape(shape)
            Next

            Return shape
        End Function

        Public Overrides Function [Call](x As Variable) As Variable
            If _layers.Count = 0 Then
                Throw New InvalidOperationException("Sequential 模型还没有添加任何层")
            End If

            Dim y As Variable = x

            For Each item As layers.Layer In _layers
                y = item.Invoke(y)
            Next

            Return y
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As JsonObject = MyBase.GetConfig()
            Dim array As New JsonArray()

            For Each item As layers.Layer In _layers
                Dim node As New JsonObject()
                node("class_name") = JsonValue.Create(item.GetType().Name)
                node("config") = item.GetConfig()
                Call array.Add(node)
            Next

            config("layers") = array

            Dim first As layers.Layer = If(_layers.Count > 0, _layers(0), Nothing)

            If first IsNot Nothing AndAlso first.InputShape IsNot Nothing AndAlso first.InputShape.Length > 1 Then
                JsonHelper.SetShape(config, "input_shape",
                    CType(first.InputShape.Skip(1).ToArray(), Integer()))
            End If

            Return config
        End Function

    End Class

End Namespace
