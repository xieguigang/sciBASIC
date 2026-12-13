' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/Functional.vb
'
'  函数式 API：Input(...) 产生符号张量，层调用记录成 DAG，
'  最后由 FunctionalModel 按节点创建顺序拓扑执行。
' /********************************************************************************/

Imports System.Text.Json.Nodes

Namespace Keras

    ''' <summary>
    ''' Keras 风格模型构造入口（<c>keras.models</c> / <c>keras.Input</c>）。
    ''' </summary>
    Public Module models

        ''' <summary>
        ''' 创建符号输入张量（批次维自动补为 <c>-1</c>，表示未知）。
        ''' </summary>
        ''' <param name="shape">不含批次维的输入形状，例如 <c>{784}</c> 或 <c>{28, 28, 1}</c></param>
        ''' <param name="name">输入名（诊断用）</param>
        ''' <param name="dtype">输入精度</param>
        Public Function Input(shape As Integer(), Optional name As String = Nothing,
                              Optional dtype As DType = DType.Float64) As Variable
            If shape Is Nothing OrElse shape.Length = 0 Then
                Throw New ArgumentException("输入形状不能为空", NameOf(shape))
            End If

            Dim full(shape.Length) As Integer
            full(0) = -1

            For i As Integer = 0 To shape.Length - 1
                If shape(i) <= 0 Then
                    Throw New ArgumentException("输入形状的维度必须为正数", NameOf(shape))
                End If

                full(i + 1) = shape(i)
            Next

            Dim graph As FunctionGraph = GraphBuilding.Current()
            Dim tensor As New Variable(full, symbolic:=True, dtype:=dtype)
            tensor.Name = If(name, $"input_{graph.Nodes.Count}")
            Call GraphBuilding.Attach(tensor, graph)

            Return tensor
        End Function

        ''' <summary>便捷构造顺序模型。</summary>
        Public Function Sequential(ParamArray layerList As layers.Layer()) As Sequential
            Return New Sequential(layerList)
        End Function

    End Module

    ''' <summary>
    ''' 由符号输入 / 输出构成的图模型（对应 <c>keras.Model(inputs, outputs)</c>）。
    ''' </summary>
    ''' <remarks>
    ''' 目前支持单输出；多输入合并（Add / Concatenate 等）完全支持。
    ''' </remarks>
    Public Class FunctionalModel
        Inherits Model

        Private ReadOnly _inputs As Variable()
        Private ReadOnly _outputs As Variable()
        Private ReadOnly _nodes As GraphNode()
        Private ReadOnly _tensorIds As New Dictionary(Of Variable, Integer)()
        Private ReadOnly _layerIds As New Dictionary(Of layers.Layer, Integer)()

        ''' <summary>创建函数式模型。</summary>
        ''' <param name="inputs">输入张量（由 <see cref="models.Input"/> 创建）</param>
        ''' <param name="outputs">输出张量</param>
        Public Sub New(inputs As Variable(), outputs As Variable())
            If inputs Is Nothing OrElse inputs.Length = 0 Then
                Throw New ArgumentException("函数式模型至少需要一个输入", NameOf(inputs))
            End If

            If outputs Is Nothing OrElse outputs.Length = 0 Then
                Throw New ArgumentException("函数式模型至少需要一个输出", NameOf(outputs))
            End If

            If outputs.Length > 1 Then
                Throw New NotSupportedException("当前版本只支持单输出函数式模型")
            End If

            Dim graph As FunctionGraph = GraphBuilding.OwnerOf(outputs(0))

            If graph Is Nothing Then
                Throw New ArgumentException(
                    "输出张量不属于任何函数式图；请先用 models.Input(...) 创建输入", NameOf(outputs))
            End If

            _inputs = CType(inputs.Clone(), Variable())
            _outputs = CType(outputs.Clone(), Variable())
            Me.DType = _inputs(0).DType
            _nodes = graph.Nodes.ToArray()

            Dim nextId As Integer = 0
            Dim inputIds As New List(Of Integer)()

            For Each tensor As Variable In _inputs
                _tensorIds(tensor) = nextId + inputIds.Count
                Call inputIds.Add(_tensorIds(tensor))
            Next

            nextId = inputIds.Count

            For Each node As GraphNode In _nodes
                _tensorIds(node.Output) = nextId
                nextId += 1
            Next

            Dim keySet As New List(Of String)()

            For Each node As GraphNode In _nodes
                If _layerIds.ContainsKey(node.Owner) Then
                    Continue For
                End If

                _layerIds(node.Owner) = _layerIds.Count

                Dim key As String = node.Owner.Name
                Dim candidate As String = key
                Dim suffix As Integer = 0

                While keySet.Contains(candidate)
                    suffix += 1
                    candidate = $"{key}_{suffix}"
                End While

                Call keySet.Add(candidate)
                Call RegisterLayer(candidate, node.Owner)
            Next

            Call GraphBuilding.Clear()
        End Sub

        ''' <summary>输入张量。</summary>
        Public ReadOnly Property InputTensors As IReadOnlyList(Of Variable)
            Get
                Return _inputs
            End Get
        End Property

        ''' <summary>输出张量。</summary>
        Public ReadOnly Property OutputTensors As IReadOnlyList(Of Variable)
            Get
                Return _outputs
            End Get
        End Property

        Public Overrides Function ComputeOutputShape(inputShape As Integer()) As Integer()
            Return CType(_outputs(0).Shape.Clone(), Integer())
        End Function

        Public Overrides Function [Call](x As Variable) As Variable
            Return Execute({x})
        End Function

        Public Overrides Function [Call](inputs As Variable()) As Variable
            Return Execute(inputs)
        End Function

        Private Function Execute(actual As Variable()) As Variable
            If actual.Length <> _inputs.Length Then
                Throw New ArgumentException(
                    $"模型需要 {_inputs.Length} 个输入，实际传入 {actual.Length} 个")
            End If

            Dim env As New Dictionary(Of Variable, Variable)()

            For i As Integer = 0 To _inputs.Length - 1
                env(_inputs(i)) = actual(i)
            Next

            For Each node As GraphNode In _nodes
                Dim args(node.Inputs.Length - 1) As Variable

                For i As Integer = 0 To node.Inputs.Length - 1
                    If Not env.TryGetValue(node.Inputs(i), args(i)) Then
                        Throw New InvalidOperationException(
                            $"函数式图执行失败：节点 {node.Owner.Name} 的输入不在已知张量集合中")
                    End If
                Next

                Dim y As Variable = node.Owner.Invoke(args)
                env(node.Output) = y
            Next

            Return env(_outputs(0))
        End Function

        Public Overrides Function GetConfig() As JsonObject
            Dim config As JsonObject = MyBase.GetConfig()
            Dim inArray As New JsonArray()

            For Each tensor As Variable In _inputs
                Dim item As New JsonObject()
                item("id") = JsonValue.Create(_tensorIds(tensor))
                JsonHelper.SetShape(item, "shape", CType(tensor.Shape.Skip(1).ToArray(), Integer()))
                item("dtype") = JsonValue.Create(backend.name(tensor.DType))
                Call inArray.Add(item)
            Next

            config("inputs") = inArray

            Dim outArray As New JsonArray()

            For Each tensor As Variable In _outputs
                Dim item As New JsonObject()
                item("id") = JsonValue.Create(_tensorIds(tensor))
                Call outArray.Add(item)
            Next

            config("outputs") = outArray

            Dim layerArray As New JsonArray()

            For Each pair As KeyValuePair(Of layers.Layer, Integer) In _layerIds
                Dim item As New JsonObject()
                item("id") = JsonValue.Create(pair.Value)
                item("class_name") = JsonValue.Create(pair.Key.GetType().Name)
                item("config") = pair.Key.GetConfig()
                Call layerArray.Add(item)
            Next

            config("layers") = layerArray

            Dim nodeArray As New JsonArray()

            For Each node As GraphNode In _nodes
                Dim item As New JsonObject()
                item("layer") = JsonValue.Create(_layerIds(node.Owner))

                Dim ids As New JsonArray()

                For Each input As Variable In node.Inputs
                    ids.Add(JsonValue.Create(_tensorIds(input)))
                Next

                item("inputs") = ids
                item("output") = JsonValue.Create(_tensorIds(node.Output))
                Call nodeArray.Add(item)
            Next

            config("nodes") = nodeArray
            Return config
        End Function

    End Class

End Namespace
