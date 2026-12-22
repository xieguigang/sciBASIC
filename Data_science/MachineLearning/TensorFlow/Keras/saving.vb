' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/saving.vb
'
'  Keras 风格存档：zip 容器（.keras）+ config.json + weights.bin。
'  权重以双精度小端序落盘；config.json 使用 System.Text.Json.Nodes。
' /********************************************************************************/

Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes

Namespace Keras

    ''' <summary>模型与权重的持久化。</summary>
    Public Module saving

        ''' <summary>存档格式名。</summary>
        Public Const FormatName As String = "keras-vb"

        ''' <summary>存档格式版本。</summary>
        Public Const FormatVersion As Integer = 1

        ''' <summary>
        ''' 保存模型（Sequential / Functional）为 <c>.keras</c> 容器。
        ''' </summary>
        ''' <param name="model">模型</param>
        ''' <param name="path">目标路径</param>
        Public Sub SaveModel(model As Model, path As String)
            If model Is Nothing Then
                Throw New ArgumentNullException(NameOf(model))
            End If

            Dim className As String

            If TypeOf model Is Sequential Then
                className = "Sequential"
            ElseIf TypeOf model Is FunctionalModel Then
                className = "Functional"
            Else
                Throw New NotSupportedException(
                    $"子类化模型 {model.GetType().Name} 不能整体存档；请使用 SaveWeights 只保存权重")
            End If

            Dim root As New JsonObject()
            root("format") = JsonValue.Create(FormatName)
            root("version") = JsonValue.Create(FormatVersion)
            root("class_name") = JsonValue.Create(className)
            root("config") = model.GetConfig()

            If model.IsCompiled Then
                Dim compile As New JsonObject()
                compile("optimizer") = ComponentJson(model.Optimizer.GetType().Name, model.Optimizer.GetConfig())
                compile("loss") = ComponentJson(model.Loss.GetType().Name, model.Loss.GetConfig())

                Dim names As New JsonArray()

                For Each metric As metrics.Metric In model.CompiledMetrics
                    names.Add(JsonValue.Create(metric.Name))
                Next

                compile("metrics") = names
                root("compile") = compile
            End If

            EnsureDirectory(path)

            Using stream As FileStream = File.Create(path)
                Using archive As New ZipArchive(stream, ZipArchiveMode.Create)
                    Dim options As New JsonSerializerOptions With {.WriteIndented = True}
                    Call WriteText(archive, "config.json", root.ToJsonString(options))
                    Call WriteWeights(archive, "weights.bin", model.CollectWeights(""))
                End Using
            End Using
        End Sub

        ''' <summary>加载 <c>.keras</c> 模型。</summary>
        ''' <param name="path">文件路径</param>
        Public Function LoadModel(path As String) As Model
            Using stream As FileStream = File.OpenRead(path)
                Using archive As New ZipArchive(stream, ZipArchiveMode.Read)
                    Dim root As JsonObject = ReadRoot(archive)
                    Dim className As String = JsonHelper.GetString(root, "class_name")
                    Dim config As JsonObject = JsonHelper.GetObject(root, "config")
                    Dim model As Model = BuildModel(className, config)
                    Dim weights As Dictionary(Of String, Tensor) = ReadWeights(archive, "weights.bin")

                    Call ApplyWeights(model, weights)
                    Call RestoreCompile(model, root)

                    Return model
                End Using
            End Using
        End Function

        ''' <summary>只保存权重（单文件，子类化模型亦可用）。</summary>
        ''' <param name="model">模型</param>
        ''' <param name="path">目标文件</param>
        Public Sub SaveWeights(model As Model, path As String)
            If model Is Nothing Then
                Throw New ArgumentNullException(NameOf(model))
            End If

            EnsureDirectory(path)

            Using stream As FileStream = File.Create(path)
                Call WriteWeights(stream, model.CollectWeights(""))
            End Using
        End Sub

        ''' <summary>
        ''' 只加载权重。模型尚未构建时可传入 <paramref name="inputShape"/>（不含批量维）
        ''' 以便通过一次符号前向完成构建。
        ''' </summary>
        ''' <param name="model">模型</param>
        ''' <param name="path">权重文件</param>
        ''' <param name="inputShape">输入形状（不含批量维）</param>
        Public Sub LoadWeights(model As Model, path As String,
                               Optional inputShape As Integer() = Nothing)
            If model Is Nothing Then
                Throw New ArgumentNullException(NameOf(model))
            End If

            If Not model.Built AndAlso inputShape IsNot Nothing Then
                Dim shape(inputShape.Length) As Integer
                shape(0) = -1

                For i As Integer = 0 To inputShape.Length - 1
                    shape(i + 1) = inputShape(i)
                Next

                Dim sequential As Sequential = TryCast(model, Sequential)

                If sequential IsNot Nothing Then
                    Dim tensor As New Variable(shape, symbolic:=True, dtype:=model.DType)

                    For Each item As layers.Layer In sequential.Layers
                        tensor = item.Invoke(tensor)
                    Next
                Else
                    Call model.Invoke(New Variable(shape, symbolic:=True))
                End If
            End If

            Dim weights As Dictionary(Of String, Tensor)

            Using stream As FileStream = File.OpenRead(path)
                weights = ReadWeights(stream)
            End Using

            Call ApplyWeights(model, weights)
        End Sub

#Region "模型重建"

        Private Function BuildModel(className As String, config As JsonObject) As Model
            Select Case className
                Case "Sequential"
                    Return BuildSequential(config)
                Case "Functional"
                    Return BuildFunctional(config)
                Case Else
                    Throw New NotSupportedException($"不支持的模型类型：{className}")
            End Select
        End Function

        Private Function BuildSequential(config As JsonObject) As Model
            Dim array As JsonArray = JsonHelper.GetNode(config, "layers").AsArray()
            Dim layerList(array.Count - 1) As layers.Layer

            For i As Integer = 0 To array.Count - 1
                Dim node As JsonObject = array(i).AsObject()
                layerList(i) = CreateLayer(JsonHelper.GetString(node, "class_name"),
                                           JsonHelper.GetObject(node, "config"))
            Next

            Dim dtype As DType = backend.parse(JsonHelper.GetString(config, "dtype", "float64"))
            Dim model As New Sequential(dtype, layerList)
            Dim inputShape As Integer() = JsonHelper.GetShape(config, "input_shape")

            If inputShape IsNot Nothing Then
                Dim shape(inputShape.Length) As Integer
                shape(0) = -1

                For i As Integer = 0 To inputShape.Length - 1
                    shape(i + 1) = inputShape(i)
                Next

                ' 逐层用符号张量走一遍，触发每个子层 Build（Sequential 自身的 Invoke 会短路）
                Dim tensor As New Variable(shape, symbolic:=True, dtype:=dtype)

                For Each item As layers.Layer In layerList
                    tensor = item.Invoke(tensor)
                Next
            End If

            Return model
        End Function

        Private Function BuildFunctional(config As JsonObject) As Model
            Dim inputArray As JsonArray = JsonHelper.GetNode(config, "inputs").AsArray()
            Dim inputTensors(inputArray.Count - 1) As Variable
            Dim env As New Dictionary(Of Integer, Variable)()

            For i As Integer = 0 To inputArray.Count - 1
                Dim item As JsonObject = inputArray(i).AsObject()
                Dim tensor As Variable = models.Input(JsonHelper.GetShape(item, "shape"), dtype:=backend.parse(JsonHelper.GetString(item, "dtype", "float64")))
                inputTensors(i) = tensor
                env(JsonHelper.GetInt(item, "id")) = tensor
            Next

            Dim layerArray As JsonArray = JsonHelper.GetNode(config, "layers").AsArray()
            Dim layersById As New Dictionary(Of Integer, layers.Layer)()

            For i As Integer = 0 To layerArray.Count - 1
                Dim item As JsonObject = layerArray(i).AsObject()
                layersById(JsonHelper.GetInt(item, "id")) =
                    CreateLayer(JsonHelper.GetString(item, "class_name"),
                                JsonHelper.GetObject(item, "config"))
            Next

            Dim nodeArray As JsonArray = JsonHelper.GetNode(config, "nodes").AsArray()

            For i As Integer = 0 To nodeArray.Count - 1
                Dim item As JsonObject = nodeArray(i).AsObject()
                Dim owner As layers.Layer = layersById(JsonHelper.GetInt(item, "layer"))
                Dim idArray As JsonArray = JsonHelper.GetNode(item, "inputs").AsArray()
                Dim args(idArray.Count - 1) As Variable

                For j As Integer = 0 To idArray.Count - 1
                    args(j) = env(idArray(j).GetValue(Of Integer)())
                Next

                Dim y As Variable = owner.Invoke(args)
                env(JsonHelper.GetInt(item, "output")) = y
            Next

            Dim outputArray As JsonArray = JsonHelper.GetNode(config, "outputs").AsArray()
            Dim outputTensors(outputArray.Count - 1) As Variable

            For i As Integer = 0 To outputArray.Count - 1
                outputTensors(i) = env(JsonHelper.GetInt(outputArray(i).AsObject(), "id"))
            Next

            Return New FunctionalModel(inputTensors, outputTensors)
        End Function

        ''' <summary>
        ''' 按类名 + 配置创建层（存档用）。新增层类型时需要在这里登记。
        ''' </summary>
        Public Function CreateLayer(className As String, config As JsonObject) As layers.Layer
            Dim layer As layers.Layer

            Select Case className
                Case "Dense"
                    layer = New layers.Dense(
                        JsonHelper.GetInt(config, "units"),
                        layers.LayerUtil.ReadActivationJson(JsonHelper.GetObject(config, "activation")),
                        JsonHelper.GetBool(config, "use_bias", True),
                        layers.LayerUtil.ReadInitializerJson(JsonHelper.GetObject(config, "kernel_initializer"),
                                                      New initializers.GlorotUniform()),
                        layers.LayerUtil.ReadInitializerJson(JsonHelper.GetObject(config, "bias_initializer"),
                                                      New initializers.Zeros()),
                        layers.LayerUtil.ReadRegularizerJson(JsonHelper.GetObject(config, "kernel_regularizer")),
                        layers.LayerUtil.ReadRegularizerJson(JsonHelper.GetObject(config, "bias_regularizer")))
                Case "Activation"
                    layer = New layers.Activation(
                        layers.LayerUtil.ReadActivationJson(JsonHelper.GetObject(config, "activation")))
                Case "Dropout"
                    layer = New layers.Dropout(JsonHelper.GetDouble(config, "rate", 0.5))
                Case "Flatten"
                    layer = New layers.Flatten()
                Case "Reshape"
                    layer = New layers.Reshape(JsonHelper.GetShape(config, "target_shape"))
                Case "Identity"
                    layer = New layers.Identity()
                Case "Add"
                    layer = New layers.Add()
                Case "Subtract"
                    layer = New layers.Subtract()
                Case "Multiply"
                    layer = New layers.Multiply()
                Case "Average"
                    layer = New layers.Average()
                Case "Maximum"
                    layer = New layers.Maximum()
                Case "Minimum"
                    layer = New layers.Minimum()
                Case "Concatenate"
                    layer = New layers.Concatenate(JsonHelper.GetInt(config, "axis", -1))
                Case "Conv2D"
                    layer = New layers.Conv2D(
                        JsonHelper.GetInt(config, "filters"),
                        JsonHelper.GetInt(config, "kernel_size"),
                        JsonHelper.GetInt(config, "strides", 1),
                        JsonHelper.GetString(config, "padding", "valid"),
                        layers.LayerUtil.ReadActivationJson(JsonHelper.GetObject(config, "activation")),
                        JsonHelper.GetBool(config, "use_bias", True),
                        layers.LayerUtil.ReadInitializerJson(
                            JsonHelper.GetObject(config, "kernel_initializer"), New initializers.GlorotUniform()),
                        layers.LayerUtil.ReadInitializerJson(
                            JsonHelper.GetObject(config, "bias_initializer"), New initializers.Zeros()),
                        layers.LayerUtil.ReadRegularizerJson(JsonHelper.GetObject(config, "kernel_regularizer")),
                        layers.LayerUtil.ReadRegularizerJson(JsonHelper.GetObject(config, "bias_regularizer")))
                Case "MaxPooling2D"
                    layer = New layers.MaxPooling2D(
                        JsonHelper.GetInt(config, "pool_size", 2),
                        JsonHelper.GetInt(config, "strides", -1),
                        JsonHelper.GetString(config, "padding", "valid"))
                Case "AveragePooling2D"
                    layer = New layers.AveragePooling2D(
                        JsonHelper.GetInt(config, "pool_size", 2),
                        JsonHelper.GetInt(config, "strides", -1),
                        JsonHelper.GetString(config, "padding", "valid"))
                Case "GlobalAveragePooling2D"
                    layer = New layers.GlobalAveragePooling2D()
                Case "GlobalMaxPooling2D"
                    layer = New layers.GlobalMaxPooling2D()
                Case "BatchNormalization"
                    layer = New layers.BatchNormalization(
                        JsonHelper.GetInt(config, "axis", -1),
                        JsonHelper.GetDouble(config, "momentum", 0.99),
                        JsonHelper.GetDouble(config, "epsilon", 0.001),
                        JsonHelper.GetBool(config, "center", True),
                        JsonHelper.GetBool(config, "scale", True))
                Case "LayerNormalization"
                    layer = New layers.LayerNormalization(
                        JsonHelper.GetInt(config, "axis", -1),
                        JsonHelper.GetDouble(config, "epsilon", 0.001),
                        JsonHelper.GetBool(config, "center", True),
                        JsonHelper.GetBool(config, "scale", True))
                Case "Embedding"
                    layer = New layers.Embedding(
                        JsonHelper.GetInt(config, "input_dim"),
                        JsonHelper.GetInt(config, "output_dim"),
                        layers.LayerUtil.ReadInitializerJson(
                            JsonHelper.GetObject(config, "embeddings_initializer"),
                            New initializers.RandomUniform(-0.05, 0.05)),
                        layers.LayerUtil.ReadRegularizerJson(
                            JsonHelper.GetObject(config, "embeddings_regularizer")))
                Case "SimpleRNN"
                    layer = New layers.SimpleRNN(
                        JsonHelper.GetInt(config, "units"),
                        layers.LayerUtil.ReadActivationJson(JsonHelper.GetObject(config, "activation")),
                        JsonHelper.GetBool(config, "return_sequences", False),
                        JsonHelper.GetBool(config, "go_backwards", False),
                        JsonHelper.GetBool(config, "use_bias", True))
                Case "LSTM"
                    layer = New layers.LSTM(
                        JsonHelper.GetInt(config, "units"),
                        JsonHelper.GetBool(config, "return_sequences", False),
                        JsonHelper.GetBool(config, "go_backwards", False),
                        JsonHelper.GetBool(config, "use_bias", True))
                Case "GRU"
                    layer = New layers.GRU(
                        JsonHelper.GetInt(config, "units"),
                        JsonHelper.GetBool(config, "return_sequences", False),
                        JsonHelper.GetBool(config, "go_backwards", False),
                        JsonHelper.GetBool(config, "use_bias", True))
                Case Else
                    Throw New NotSupportedException($"存档中出现了未知层类型：{className}")
            End Select

            Dim name As String = JsonHelper.GetString(config, "name")

            If Not String.IsNullOrEmpty(name) Then
                layer.Name = name
            End If

            layer.DType = backend.parse(JsonHelper.GetString(config, "dtype", "float64"))
            layer.Trainable = JsonHelper.GetBool(config, "trainable", True)
            Return layer
        End Function

#End Region

#Region "编译配置"

        Private Function ComponentJson(className As String, config As JsonObject) As JsonObject
            If config Is Nothing Then
                config = New JsonObject()
            End If

            config("class_name") = JsonValue.Create(className)
            Return config
        End Function

        Private Sub RestoreCompile(model As Model, root As JsonObject)
            Dim compile As JsonObject = JsonHelper.GetObject(root, "compile")

            If compile Is Nothing Then
                Return
            End If

            Dim optimizerNode As JsonObject = JsonHelper.GetObject(compile, "optimizer")
            Dim lossNode As JsonObject = JsonHelper.GetObject(compile, "loss")

            If optimizerNode Is Nothing OrElse lossNode Is Nothing Then
                Return
            End If

            Dim optimizer As optimizers.Optimizer = optimizers.from_config(
                JsonHelper.GetString(optimizerNode, "class_name"), optimizerNode)
            Dim loss As losses.LossFunction = losses.from_config(
                JsonHelper.GetString(lossNode, "class_name"), lossNode)
            Dim metricList As New List(Of metrics.Metric)()
            Dim names As String() = JsonHelper.GetStrings(compile, "metrics")

            If names IsNot Nothing Then
                For Each item As String In names
                    Try
                        Call metricList.Add(metrics.create(item))
                    Catch ex As ArgumentException
                        ' 未知指标（自定义指标）在恢复时忽略
                    End Try
                Next
            End If

            Call model.Compile(optimizer, loss, metricList)
        End Sub

#End Region

#Region "二进制权重"

        Private Sub WriteWeights(archive As ZipArchive, entryName As String,
                                 items As IEnumerable(Of KeyValuePair(Of String, Weight)))
            Dim entry As ZipArchiveEntry = archive.CreateEntry(entryName, CompressionLevel.Fastest)

            Using stream As Stream = entry.Open()
                Call WriteWeights(stream, items)
            End Using
        End Sub

        Private Sub WriteWeights(stream As Stream,
                                 items As IEnumerable(Of KeyValuePair(Of String, Weight)))
            Using writer As New BinaryWriter(stream, Encoding.UTF8, leaveOpen:=True)
                Dim list As KeyValuePair(Of String, Weight)() = items.ToArray()

                writer.Write(list.Length)

                For Each item As KeyValuePair(Of String, Weight) In list
                    Dim shape As Integer() = item.Value.Shape
                    Dim data As Double() = item.Value.ToDoubles()
                    writer.Write(item.Key)
                    writer.Write(shape.Length)

                    For Each size As Integer In shape
                        writer.Write(size)
                    Next

                    For Each value As Double In data
                        writer.Write(value)
                    Next
                Next
            End Using
        End Sub

        Private Function ReadWeights(archive As ZipArchive, entryName As String) As Dictionary(Of String, Tensor)
            Dim entry As ZipArchiveEntry = archive.GetEntry(entryName)

            If entry Is Nothing Then
                Return New Dictionary(Of String, Tensor)()
            End If

            Using stream As Stream = entry.Open()
                Return ReadWeights(stream)
            End Using
        End Function

        Private Function ReadWeights(stream As Stream) As Dictionary(Of String, Tensor)
            Dim result As New Dictionary(Of String, Tensor)(StringComparer.Ordinal)

            Using reader As New BinaryReader(stream, Encoding.UTF8, leaveOpen:=True)
                Dim count As Integer = reader.ReadInt32()

                For i As Integer = 0 To count - 1
                    Dim name As String = reader.ReadString()
                    Dim rank As Integer = reader.ReadInt32()
                    Dim shape(rank - 1) As Integer

                    For d As Integer = 0 To rank - 1
                        shape(d) = reader.ReadInt32()
                    Next

                    Dim total As Integer = KerasBackend.SizeOf(shape)
                    Dim data(total - 1) As Double

                    For j As Integer = 0 To total - 1
                        data(j) = reader.ReadDouble()
                    Next

                    result(name) = New Tensor(data, shape)
                Next
            End Using

            Return result
        End Function

        Private Sub ApplyWeights(model As Model, weights As Dictionary(Of String, Tensor))
            Dim loaded As Integer = 0
            Dim expected As Integer = 0

            For Each item As KeyValuePair(Of String, Weight) In model.CollectWeights("")
                expected += 1

                Dim tensor As Tensor = Nothing

                If Not weights.TryGetValue(item.Key, tensor) Then
                    Continue For
                End If

                If Not item.Value.Shape.SequenceEqual(tensor.Shape) Then
                    Throw New InvalidDataException(
                        $"权重 '{item.Key}' 形状不匹配：模型为 [{String.Join(", ", item.Value.Shape)}]，" &
                        $"文件为 [{String.Join(", ", tensor.Shape)}]")
                End If

                Call item.Value.CopyFromDoubles(tensor.Data)
                loaded += 1
            Next

            If expected > 0 AndAlso loaded = 0 Then
                Throw New InvalidDataException(
                    $"没有加载到任何权重：模型有 {expected} 个权重，文件有 {weights.Count} 条记录。" &
                    "若模型尚未构建，请先调用 LoadWeights(model, path, inputShape)")
            End If
        End Sub

#End Region

#Region "IO 辅助"

        Private Sub EnsureDirectory(path As String)
            Dim dir As String = IO.Path.GetDirectoryName(path)

            If Not String.IsNullOrEmpty(dir) Then
                Call Directory.CreateDirectory(dir)
            End If
        End Sub

        Private Sub WriteText(archive As ZipArchive, entryName As String, text As String)
            Dim entry As ZipArchiveEntry = archive.CreateEntry(entryName, CompressionLevel.Fastest)

            Using stream As Stream = entry.Open()
                Using writer As New StreamWriter(stream, New UTF8Encoding(False))
                    Call writer.Write(text)
                End Using
            End Using
        End Sub

        Private Function ReadRoot(archive As ZipArchive) As JsonObject
            Dim entry As ZipArchiveEntry = archive.GetEntry("config.json")

            If entry Is Nothing Then
                Throw New InvalidDataException("存档缺少 config.json")
            End If

            Using stream As Stream = entry.Open()
                Using reader As New StreamReader(stream, Encoding.UTF8)
                    Return JsonNode.Parse(reader.ReadToEnd()).AsObject()
                End Using
            End Using
        End Function

#End Region

    End Module

End Namespace
