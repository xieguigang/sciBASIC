Imports System.Collections
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports Microsoft.VisualBasic.Data
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.nn
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.optim
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Engine = Microsoft.VisualBasic.MachineLearning.PyTorch.Torch
Imports NNModule = Microsoft.VisualBasic.MachineLearning.PyTorch.nn.[Module]

''' <summary>
''' PyTorch 兼容模块：用脚本搭建 ``torch.nn`` 风格的网络、训练、预测，并读写 ``.pt`` 权重文件。
''' <para>
''' 脚本先按 ``torch.linear / torch.relu / ...`` 逐个构造层，再用 <see cref="sequential"/> 组装成模型；
''' <see cref="train"/> 负责标签编码、mini-batch 训练循环与评估，训练完成后模型会记住类别顺序，
''' 因此 <see cref="predict"/> / <see cref="predictLabel"/> 返回的是原始标签值而不是内部编号。
''' </para>
''' <para>
''' 参数名与权重布局与 PyTorch 完全一致（``0.weight``、``2.bias`` …），所以 <see cref="save"/>
''' 写出的 ``.pt`` 可以直接被 Python 的 ``torch.load`` 读取，反之 <see cref="loadInto"/> 也能载入
''' 已有检查点。
''' </para>
''' </summary>
''' <example>
''' <code>
''' Imports stdlib
''' 
''' Dim net = torch.sequential(
'''     torch.linear(8, 32), torch.relu(),
'''     torch.linear(32, 3)
''' )
''' 
''' Dim report = torch.train(net, table, "class", epochs:=200, learningRate:=0.01)
''' 
''' Print report.accuracy
''' Call torch.save(net, "./model.pt")
''' </code>
''' </example>
Public Module torch

    ''' <summary>支持的层构造器名称（可直接打印到终端）。</summary>
    Public Function layers() As String()
        Return {
            "linear(inFeatures, outFeatures, useBias)",
            "conv2d(inChannels, outChannels, kernelSize, stride, padding, useBias)",
            "maxPool2d(kernelSize, stride, padding)",
            "relu()  leakyRelu(slope)  elu(alpha)  gelu()  sigmoid()  tanh()",
            "softmax(axis)  logSoftmax(axis)  flatten()  identity()",
            "dropout(p)  layerNorm(normalizedShape, eps)",
            "embedding(numEmbeddings, embeddingDim)"
        }
    End Function

#Region "层构造"

    ''' <summary>全连接层（权重布局与 ``nn.Linear`` 一致：``W [out, in]``）。</summary>
    Public Function linear(inFeatures As Integer, outFeatures As Integer, Optional useBias As Boolean = True) As TorchLayer
        Return New TorchLayer(New Linear(inFeatures, outFeatures, useBias), $"Linear({inFeatures} -> {outFeatures})")
    End Function

    ''' <summary>二维卷积层（``[out_channels, in_channels, kH, kW]``）。</summary>
    Public Function conv2d(inChannels As Integer, outChannels As Integer, kernelSize As Integer,
                           Optional stride As Integer = 1, Optional padding As Integer = 0,
                           Optional useBias As Boolean = True) As TorchLayer

        Return New TorchLayer(
            New Conv2d(inChannels, outChannels, kernelSize, stride, padding, useBias),
            $"Conv2d({inChannels} -> {outChannels}, k={kernelSize}, s={stride})")
    End Function

    ''' <summary>二维最大池化层。</summary>
    Public Function maxPool2d(kernelSize As Integer, Optional stride As Integer = 0, Optional padding As Integer = 0) As TorchLayer
        Return New TorchLayer(New MaxPool2d(kernelSize, stride, padding), $"MaxPool2d(k={kernelSize})")
    End Function

    ''' <summary>ReLU 激活。</summary>
    Public Function relu() As TorchLayer
        Return New TorchLayer(New ReLU(), "ReLU")
    End Function

    ''' <summary>LeakyReLU 激活。</summary>
    Public Function leakyRelu(Optional negativeSlope As Double = 0.01) As TorchLayer
        Return New TorchLayer(New LeakyReLU(negativeSlope), $"LeakyReLU({negativeSlope})")
    End Function

    ''' <summary>ELU 激活。</summary>
    Public Function elu(Optional alpha As Double = 1.0) As TorchLayer
        Return New TorchLayer(New ELU(alpha), $"ELU({alpha})")
    End Function

    ''' <summary>GELU 激活。</summary>
    Public Function gelu() As TorchLayer
        Return New TorchLayer(New GELU(), "GELU")
    End Function

    ''' <summary>Sigmoid 激活。</summary>
    Public Function sigmoid() As TorchLayer
        Return New TorchLayer(New Sigmoid(), "Sigmoid")
    End Function

    ''' <summary>Tanh 激活。</summary>
    Public Function tanh() As TorchLayer
        Return New TorchLayer(New Tanh(), "Tanh")
    End Function

    ''' <summary>Softmax 层（负数轴表示从末尾倒数）。</summary>
    Public Function softmax(Optional axis As Integer = -1) As TorchLayer
        Return New TorchLayer(New Softmax(axis), "Softmax")
    End Function

    ''' <summary>LogSoftmax 层。</summary>
    Public Function logSoftmax(Optional axis As Integer = -1) As TorchLayer
        Return New TorchLayer(New LogSoftmax(axis), "LogSoftmax")
    End Function

    ''' <summary>把最后若干维摊平成一维。</summary>
    Public Function flatten(Optional startDim As Integer = 1, Optional endDim As Integer = -1) As TorchLayer
        Return New TorchLayer(New FlattenLayer(startDim, endDim), "Flatten")
    End Function

    ''' <summary>原样返回输入（用于占位）。</summary>
    Public Function identity() As TorchLayer
        Return New TorchLayer(New Identity(), "Identity")
    End Function

    ''' <summary>Dropout（训练期按 ``1/(1-p)`` 放大保留元素）。</summary>
    Public Function dropout(Optional p As Double = 0.5) As TorchLayer
        Return New TorchLayer(New Dropout(p), $"Dropout({p})")
    End Function

    ''' <summary>层归一化（``normalizedShape`` 与 PyTorch 的 ``normalized_shape`` 一致）。</summary>
    Public Function layerNorm(normalizedShape As Integer(), Optional eps As Double = 1.0E-05) As TorchLayer
        If normalizedShape Is Nothing OrElse normalizedShape.Length = 0 Then
            Throw New ArgumentException("the normalized shape can not be empty!", NameOf(normalizedShape))
        End If

        Return New TorchLayer(
            New LayerNorm(normalizedShape, eps),
            $"LayerNorm({String.Join(", ", normalizedShape)})")
    End Function

    ''' <summary>嵌入查表层（输入为整数下标）。</summary>
    Public Function embedding(numEmbeddings As Integer, embeddingDim As Integer) As TorchLayer
        Return New TorchLayer(New Embedding(numEmbeddings, embeddingDim), $"Embedding({numEmbeddings} -> {embeddingDim})")
    End Function

    ''' <summary>按顺序把若干层组装成一个模型。</summary>
    ''' <param name="layers">层对象；也接受一个层数组（脚本宿主通常以数组形式传入）</param>
    Public Function sequential(ParamArray layers As Object()) As TorchModel
        Dim list As New List(Of TorchLayer)

        Call CollectLayers(list, layers)

        If list.Count = 0 Then
            Throw New ArgumentException("the layer list can not be empty!", NameOf(layers))
        End If

        Dim network As New Sequential(list.Select(Function(l) l.inner).ToArray)
        Dim model As New TorchModel(network)

        ' 首层是全连接层时自动推断输入维度，用于训练前的维度校验
        Dim first As NNModule = Nothing

        Try
            first = network("0")
        Catch ex As Exception
            first = Nothing
        End Try

        If TypeOf first Is Linear Then
            model.inputSize = DirectCast(first, Linear).InFeatures
        End If

        Return model
    End Function

#End Region

#Region "训练与预测"

    ''' <summary>
    ''' 用交叉熵损失训练分类网络（标签列可以是字符串之外任意离散取值）。
    ''' </summary>
    ''' <param name="model">由 <see cref="sequential"/> 组装出的模型</param>
    ''' <param name="table">带标签列的表格</param>
    ''' <param name="label">标签列名；为空时使用表格的第一条标签列</param>
    ''' <param name="epochs">训练轮数</param>
    ''' <param name="batchSize">mini-batch 大小</param>
    ''' <param name="learningRate">学习率</param>
    ''' <param name="optimizer">``adam``（默认）/ ``adamw`` / ``sgd``</param>
    ''' <param name="seed">随机种子（权重初始化与样本打乱）</param>
    ''' <param name="weightDecay">权重衰减系数</param>
    Public Function train(model As TorchModel,
                          table As NumericTable,
                          Optional label As String = Nothing,
                          Optional epochs As Integer = 200,
                          Optional batchSize As Integer = 32,
                          Optional learningRate As Double = 0.01R,
                          Optional optimizer As String = "adam",
                          Optional seed As Integer = 42,
                          Optional weightDecay As Double = 0.0R) As TorchReport

        Dim labelName As String = RequireLabelName(table, label)

        Return trainMatrix(model, table.features, table.GetLabel(labelName),
                           epochs, batchSize, learningRate, optimizer, seed, weightDecay)
    End Function

    ''' <summary>
    ''' 训练的矩阵入口：直接给出特征矩阵与标签向量。
    ''' <para>
    ''' Lua 宿主会把 <see cref="NumericTable"/> 转换成普通表，此时请使用本入口
    ''' （``stdlib.table.matrix(t)`` 与 ``stdlib.table.label(t, "class")`` 得到两个参数）。
    ''' </para>
    ''' </summary>
    Public Function trainMatrix(model As TorchModel,
                                x As Double()(),
                                truth As Double(),
                                Optional epochs As Integer = 200,
                                Optional batchSize As Integer = 32,
                                Optional learningRate As Double = 0.01R,
                                Optional optimizer As String = "adam",
                                Optional seed As Integer = 42,
                                Optional weightDecay As Double = 0.0R) As TorchReport

        If model Is Nothing Then
            Throw New ArgumentNullException(NameOf(model))
        End If
        If x Is Nothing OrElse x.Length = 0 Then
            Throw New ArgumentException("the feature matrix is empty", NameOf(x))
        End If
        If truth Is Nothing OrElse truth.Length <> x.Length Then
            Throw New ArgumentException("the label vector length must match the sample count", NameOf(truth))
        End If
        If epochs < 1 Then
            Throw New ArgumentOutOfRangeException(NameOf(epochs), "epochs must be at least one")
        End If
        If batchSize < 1 Then
            Throw New ArgumentOutOfRangeException(NameOf(batchSize), "batchSize must be at least one")
        End If

        Dim width As Integer = x(0).Length

        If model.inputSize > 0 AndAlso model.inputSize <> width Then
            Throw New ArgumentException(
                $"网络期望 {model.inputSize} 个输入特征，但表格提供了 {width} 个")
        End If

        Dim classes As Double() = DistinctClasses(truth)
        Dim yIndex As Integer() = EncodeLabels(truth, classes)
        Dim order As Integer() = Enumerable.Range(0, x.Length).ToArray
        Dim random As New Random(seed)

        Call Engine.ManualSeed(seed)
        Call model.inner.Train()

        Dim criterion As New CrossEntropyLoss()
        Dim opt As Optimizer = CreateOptimizer(optimizer, model.inner.Parameters(), learningRate, weightDecay)
        Dim lossHistory(epochs - 1) As Double
        Dim watch As Stopwatch = Stopwatch.StartNew()

        For epoch As Integer = 1 To epochs
            Call Shuffle(order, random)

            Dim lossSum As Double = 0
            Dim batches As Integer = 0

            For start As Integer = 0 To order.Length - 1 Step batchSize
                Dim count As Integer = System.Math.Min(batchSize, order.Length - start)
                Dim buffer(count * width - 1) As Double
                Dim labels(count - 1) As Integer

                For i As Integer = 0 To count - 1
                    Dim row As Double() = x(order(start + i))

                    For j As Integer = 0 To width - 1
                        buffer(i * width + j) = row(j)
                    Next

                    labels(i) = yIndex(order(start + i))
                Next

                Call opt.ZeroGrad()

                Dim logits As Variable = model.inner.Invoke(New Variable(buffer, {count, width}))
                Dim loss As Variable = criterion.Compute(logits, labels)

                Call loss.Backward()
                Call opt.[Step]()

                lossSum += loss.Data(0)
                batches += 1
            Next

            lossHistory(epoch - 1) = lossSum / System.Math.Max(1, batches)
        Next

        watch.Stop()
        Call model.inner.Eval()

        model.classes = classes
        model.inputSize = width

        Dim report As New TorchReport With {
            .epochs = epochs,
            .batchSize = batchSize,
            .learningRate = learningRate,
            .optimizer = NormalizeName(optimizer, "adam"),
            .samples = x.Length,
            .features = width,
            .classes = classes,
            .parameters = model.parameterCount,
            .loss = lossHistory(lossHistory.Length - 1),
            .lossHistory = lossHistory,
            .seconds = watch.Elapsed.TotalSeconds
        }

        report.accuracy = accuracyMatrix(model, x, truth)

        Return report
    End Function

    ''' <summary>单样本的后验概率向量（内部做 softmax，与 <see cref="TorchModel.classes"/> 对齐）。</summary>
    Public Function probability(model As TorchModel, x As Double()) As Double()
        Dim logits As Double()() = Forward(model, {x})

        Return SoftmaxValues(logits(0))
    End Function

    ''' <summary>单样本的预测类别标签（模型未训练过类别时返回 argmax 编号）。</summary>
    Public Function predictLabel(model As TorchModel, x As Double()) As Double
        Dim posterior As Double() = probability(model, x)
        Dim best As Integer = 0

        For i As Integer = 1 To posterior.Length - 1
            If posterior(i) > posterior(best) Then
                best = i
            End If
        Next

        If model.classes Is Nothing OrElse model.classes.Length = 0 Then
            Return best
        End If

        Return model.classes(best)
    End Function

    ''' <summary>逐个特征向量预测类别标签。</summary>
    Public Function predictBatch(model As TorchModel, features As Double()()) As Double()
        Dim logits As Double()() = Forward(model, features)
        Dim out(features.Length - 1) As Double

        For i As Integer = 0 To features.Length - 1
            Dim p As Double() = SoftmaxValues(logits(i))
            Dim best As Integer = 0

            For j As Integer = 1 To p.Length - 1
                If p(j) > p(best) Then
                    best = j
                End If
            Next

            out(i) = If(model.classes Is Nothing OrElse model.classes.Length = 0, best, model.classes(best))
        Next

        Return out
    End Function

    ''' <summary>对整张表做预测，返回与行一一对应的预测标签。</summary>
    Public Function predictTable(model As TorchModel, table As NumericTable) As Double()
        Return predictBatch(model, table.features)
    End Function

    ''' <summary>分类准确率（在给定表格上重新前向计算）。</summary>
    Public Function accuracy(model As TorchModel, table As NumericTable, Optional label As String = Nothing) As Double
        Return accuracyMatrix(model, table.features, table.GetLabel(RequireLabelName(table, label)))
    End Function

    ''' <summary>分类准确率的矩阵入口。</summary>
    Public Function accuracyMatrix(model As TorchModel, x As Double()(), truth As Double()) As Double
        Dim prediction As Double() = predictBatch(model, x)

        If truth Is Nothing OrElse truth.Length = 0 OrElse prediction.Length <> truth.Length Then
            Return Double.NaN
        End If

        Dim correct As Integer = 0

        For i As Integer = 0 To truth.Length - 1
            If System.Math.Abs(prediction(i) - truth(i)) < 1.0E-06 Then
                correct += 1
            End If
        Next

        Return correct / truth.Length
    End Function

#End Region

#Region "检查点（.pt）"

    ''' <summary>把模型的 ``state_dict`` 写成 PyTorch ``.pt`` 文件，返回文件的绝对路径。</summary>
    Public Function save(model As TorchModel, file As String) As String
        If model Is Nothing Then
            Throw New ArgumentNullException(NameOf(model))
        End If
        If String.IsNullOrEmpty(file) Then
            Throw New ArgumentException("the checkpoint file can not be empty!", NameOf(file))
        End If

        Dim full As String = Path.GetFullPath(file)
        Dim folder As String = Path.GetDirectoryName(full)

        If Not String.IsNullOrEmpty(folder) AndAlso Not Directory.Exists(folder) Then
            Call Directory.CreateDirectory(folder)
        End If

        Call Engine.Save(full, model.inner)

        Return full
    End Function

    ''' <summary>读取一个 ``.pt`` 文件并返回权重字典（不修改任何模型）。</summary>
    Public Function load(file As String) As TorchState
        Return New TorchState(PtFile.LoadStateDict(file), file)
    End Function

    ''' <summary>把 ``.pt`` 文件中的权重载入已有模型，返回加载报告。</summary>
    ''' <param name="model">目标模型（结构需与检查点一致）</param>
    ''' <param name="file">``.pt`` 文件路径</param>
    ''' <param name="strict">是否要求键完全匹配（对应 <c>load_state_dict(strict=True)</c>）</param>
    Public Function loadInto(model As TorchModel, file As String, Optional strict As Boolean = True) As PtLoadReport
        Dim state As PtStateDict = PtFile.LoadStateDict(file)

        Return model.inner.LoadStateDict(state, strict)
    End Function

#End Region

#Region "内部工具"

    ''' <summary>
    ''' 收集层参数：脚本宿主可能把数组形式的层列表整体作为「一个」参数传进来
    ''' （JS 数组 → <c>List</c>），因此这里对可枚举参数做一次展开。
    ''' </summary>
    Private Sub CollectLayers(list As List(Of TorchLayer), items As IEnumerable)
        If items Is Nothing Then
            Return
        End If

        For Each item As Object In items
            If item Is Nothing Then
                Continue For
            End If

            Dim layer As TorchLayer = UnwrapLayer(item)

            If layer IsNot Nothing Then
                Call list.Add(layer)
                Continue For
            End If

            Dim nested As IEnumerable = If(TypeOf item Is String, Nothing, TryCast(item, IEnumerable))

            If nested IsNot Nothing Then
                Call CollectLayers(list, nested)
            Else
                Throw New ArgumentException(
                    $"层列表中存在无效的元素（期望 torch.linear / torch.relu 等构造出来的层，实际为 {item.GetType.Name}）")
            End If
        Next
    End Sub

    ''' <summary>
    ''' 取出真正的层对象：脚本宿主（LiteJs 等）会把 .NET 对象包在代理里，代理上带有 ``Target`` 属性。
    ''' </summary>
    Private Function UnwrapLayer(item As Object) As TorchLayer
        Dim layer As TorchLayer = TryCast(item, TorchLayer)

        If layer IsNot Nothing Then
            Return layer
        End If

        Dim target As PropertyInfo = item.GetType().GetProperty("Target", BindingFlags.Public Or BindingFlags.Instance)

        If target IsNot Nothing AndAlso target.CanRead Then
            Return TryCast(target.GetValue(item), TorchLayer)
        End If

        Dim field As FieldInfo = item.GetType().GetField("Target", BindingFlags.Public Or BindingFlags.Instance)

        If field IsNot Nothing Then
            Return TryCast(field.GetValue(item), TorchLayer)
        End If

        Return Nothing
    End Function

    ''' <summary>不带计算图的前向传播，返回 ``[rows][classes]`` 的原始 logits。</summary>
    Private Function Forward(model As TorchModel, features As Double()()) As Double()()
        If features Is Nothing OrElse features.Length = 0 Then
            Throw New ArgumentException("the feature matrix is empty", NameOf(features))
        End If

        Dim rows As Integer = features.Length
        Dim width As Integer = features(0).Length
        Dim buffer(rows * width - 1) As Double

        For i As Integer = 0 To rows - 1
            For j As Integer = 0 To width - 1
                buffer(i * width + j) = features(i)(j)
            Next
        Next

        Dim logits As Variable

        Using Engine.NoGrad()
            Call model.inner.Eval()
            logits = model.inner.Invoke(New Variable(buffer, {rows, width}))
        End Using

        Dim shape As Integer() = logits.Data.Shape
        Dim columns As Integer = If(shape.Length > 1, shape(shape.Length - 1), 1)
        Dim values As Double() = logits.Data.Data
        Dim out(rows - 1)() As Double

        For i As Integer = 0 To rows - 1
            Dim row(columns - 1) As Double

            For j As Integer = 0 To columns - 1
                row(j) = values(i * columns + j)
            Next

            out(i) = row
        Next

        Return out
    End Function

    Private Function SoftmaxValues(values As Double()) As Double()
        Dim max As Double = values.Max
        Dim sum As Double = 0
        Dim out(values.Length - 1) As Double

        For i As Integer = 0 To values.Length - 1
            out(i) = System.Math.Exp(values(i) - max)
            sum += out(i)
        Next

        For i As Integer = 0 To out.Length - 1
            out(i) /= sum
        Next

        Return out
    End Function

    Private Function CreateOptimizer(name As String, parameters As IEnumerable(Of Parameter),
                                     learningRate As Double, weightDecay As Double) As Optimizer

        Select Case NormalizeName(name, "adam")
            Case "adam" : Return New Adam(parameters, learningRate, weightDecay:=weightDecay)
            Case "adamw" : Return New AdamW(parameters, learningRate, weightDecay:=System.Math.Max(weightDecay, 0.01R))
            Case "sgd" : Return New SGD(parameters, learningRate, momentum:=0.9R, weightDecay:=weightDecay)
        End Select

        Throw New ArgumentException($"未知的优化器 '{name}'，可用：adam / adamw / sgd", NameOf(name))
    End Function

    Private Function NormalizeName(name As String, fallback As String) As String
        Dim value As String = If(name, "").Trim.ToLowerInvariant

        Return If(value.Length = 0, fallback, value)
    End Function

    Private Function RequireLabelName(table As NumericTable, label As String) As String
        If table Is Nothing Then
            Throw New ArgumentNullException(NameOf(table))
        End If

        If Not String.IsNullOrEmpty(label) Then
            If Not table.HasLabel(label) Then
                Throw New ArgumentException(
                    $"表格中不存在标签列 '{label}'，可用的标签列：{String.Join(", ", table.labelNames)}")
            End If

            Return label
        End If

        If table.labelNames Is Nothing OrElse table.labelNames.Length = 0 Then
            Throw New ArgumentException(
                "表格中没有任何标签列；请先 table.setLabel(name, values) 写入标签列，或显式传入 label 参数")
        End If

        Return table.labelNames(0)
    End Function

    Private Function DistinctClasses(y As Double()) As Double()
        Dim values As New List(Of Double)

        For Each item As Double In y
            If Not values.Any(Function(v) System.Math.Abs(v - item) < 1.0E-09) Then
                Call values.Add(item)
            End If
        Next

        Call values.Sort()

        Return values.ToArray
    End Function

    Private Function EncodeLabels(y As Double(), classes As Double()) As Integer()
        Dim out(y.Length - 1) As Integer

        For i As Integer = 0 To y.Length - 1
            Dim best As Integer = 0

            For j As Integer = 1 To classes.Length - 1
                If System.Math.Abs(y(i) - classes(j)) < System.Math.Abs(y(i) - classes(best)) Then
                    best = j
                End If
            Next

            out(i) = best
        Next

        Return out
    End Function

    Private Sub Shuffle(order As Integer(), random As Random)
        For i As Integer = order.Length - 1 To 1 Step -1
            Dim j As Integer = random.Next(i + 1)
            Dim swap As Integer = order(i)

            order(i) = order(j)
            order(j) = swap
        Next
    End Sub

#End Region

End Module

''' <summary>
''' 单个网络层的包装对象（脚本里只用于组装模型，不直接调用）。
''' </summary>
Public Class TorchLayer

    Friend ReadOnly inner As NNModule

    ''' <summary>层的可读名称（含关键参数）。</summary>
    Public ReadOnly Property name As String

    Friend Sub New(inner As NNModule, name As String)
        Me.inner = inner
        Me.name = name
    End Sub

    Public Overrides Function ToString() As String
        Return name
    End Function
End Class

''' <summary>
''' 由 <see cref="torch.sequential"/> 组装出的模型对象。
''' </summary>
Public Class TorchModel

    Friend ReadOnly inner As Sequential

    ''' <summary>模型名称（仅用于打印）。</summary>
    Public Property name As String = "sequential"
    ''' <summary>训练时学到的类别顺序；预测结果按此顺序还原标签值。</summary>
    Public Property classes As Double()
    ''' <summary>输入特征维度；由首层 ``Linear`` 推断或由训练过程写入。</summary>
    Public Property inputSize As Integer

    Friend Sub New(network As Sequential)
        Me.inner = network
    End Sub

    ''' <summary>层的数量。</summary>
    Public ReadOnly Property layerCount As Integer
        Get
            Return inner.Count
        End Get
    End Property

    ''' <summary>可训练参数总数。</summary>
    Public ReadOnly Property parameterCount As Integer
        Get
            Return inner.Parameters().Count
        End Get
    End Property

    ''' <summary>参数张量的总数（带名字，顺序与 ``state_dict`` 一致）。</summary>
    Public Function parameterNames() As String()
        Return inner.NamedParameters().Select(Function(p) p.Name).ToArray
    End Function

    ''' <summary>参数清单（名称 / 形状 / 元素个数），可直接逐行打印。</summary>
    Public Function summary() As String()
        Dim lines As New List(Of String)

        Call lines.Add($"{name}: {layerCount} layer(s), {parameterCount} parameter tensor(s)")

        For Each item In inner.NamedParameters()
            Dim shape As String = String.Join(", ", item.Value.Shape)

            Call lines.Add($"  {item.Name,-28}[{shape}]{"",2}{item.Value.Length}")
        Next

        Return lines.ToArray
    End Function

    Public Overrides Function ToString() As String
        Return $"{name}: {layerCount} layer(s), {parameterCount} parameter tensor(s)"
    End Function
End Class

''' <summary>
''' 训练报告。
''' </summary>
Public Class TorchReport

    ''' <summary>训练轮数。</summary>
    Public Property epochs As Integer
    ''' <summary>mini-batch 大小。</summary>
    Public Property batchSize As Integer
    ''' <summary>学习率。</summary>
    Public Property learningRate As Double
    ''' <summary>优化器名称。</summary>
    Public Property optimizer As String
    ''' <summary>训练样本数。</summary>
    Public Property samples As Integer
    ''' <summary>特征维度。</summary>
    Public Property features As Integer
    ''' <summary>类别顺序。</summary>
    Public Property classes As Double()
    ''' <summary>参与训练的参数总数。</summary>
    Public Property parameters As Integer
    ''' <summary>最后一轮的平均损失。</summary>
    Public Property loss As Double
    ''' <summary>每轮的平均损失。</summary>
    Public Property lossHistory As Double()
    ''' <summary>训练集上的分类准确率。</summary>
    Public Property accuracy As Double
    ''' <summary>训练耗时（秒）。</summary>
    Public Property seconds As Double

    Public Overrides Function ToString() As String
        Return $"torch.train: {epochs} epoch(s), {samples} sample(s), loss={loss.ToString("F5")}, accuracy={accuracy.ToString("P2")}, {seconds.ToString("F2")}s"
    End Function
End Class

''' <summary>
''' ``.pt`` 权重字典的只读视图（脚本可读取参数名、形状与数值）。
''' </summary>
Public Class TorchState

    Friend ReadOnly inner As PtStateDict

    ''' <summary>来源文件路径。</summary>
    Public Property file As String

    Friend Sub New(state As PtStateDict, file As String)
        Me.inner = state
        Me.file = file
    End Sub

    ''' <summary>参数个数。</summary>
    Public ReadOnly Property count As Integer
        Get
            Return inner.Count
        End Get
    End Property

    ''' <summary>全部参数名（与 ``state_dict`` 的键一致）。</summary>
    Public ReadOnly Property names As String()
        Get
            Return inner.Names
        End Get
    End Property

    ''' <summary>某个参数的形状。</summary>
    Public Function shape(name As String) As Integer()
        Return inner.GetEntry(name).Shape
    End Function

    ''' <summary>某个参数的数值（行主序展开）。</summary>
    Public Function values(name As String) As Double()
        Return inner.GetTensor(name).Data
    End Function

    ''' <summary>某个参数落盘时使用的元素类型（``Float32`` / ``Float16`` / …）。</summary>
    Public Function dtype(name As String) As String
        Return inner.GetEntry(name).ElementType.ToString
    End Function

    ''' <summary>权重清单（名称 / 类型 / 形状），可直接逐行打印。</summary>
    Public Function summary() As String()
        Dim lines As New List(Of String)

        Call lines.Add($"{file}: {count} tensor(s)")

        For Each entry As PtTensorEntry In inner.Entries
            Dim shape As String = String.Join(", ", entry.Shape)

            Call lines.Add($"  {entry.Name,-28}{entry.ElementType.ToString,-10}[{shape}]")
        Next

        Return lines.ToArray
    End Function

    Public Overrides Function ToString() As String
        Return $"state_dict({count} tensor(s)) <- {file}"
    End Function
End Class
