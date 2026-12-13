' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/Model.vb
'
'  模型基类：compile / fit / predict / evaluate / summary。
' /********************************************************************************/

Imports std = System.Math

Namespace Keras

    ''' <summary>
    ''' 模型基类（对应 <c>keras.Model</c>）。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 与 Keras 一样，模型本身就是一层：子类化模型重写 <see cref="layers.Layer.Call"/> 即可，
    ''' 子层用 <c>RegisterLayer</c> 注册（VB 没有属性拦截）。
    ''' </para>
    ''' <para>
    ''' <see cref="Fit"/> 在 <see cref="GradientTape"/> 录制作用域内前向、
    ''' 通过 <see cref="Optimizer.ApplyGradients"/> 更新参数；推理与评估期间关闭录制。
    ''' </para>
    ''' </remarks>
    Public MustInherit Class Model
        Inherits layers.Layer

        Private _optimizer As optimizers.Optimizer
        Private _loss As losses.LossFunction
        Private _metrics As New List(Of metrics.Metric)()
        Private ReadOnly _callbacks As New List(Of Callback)()

        ''' <summary>优化器（<c>Compile</c> 之后可用）。</summary>
        Public Property Optimizer As optimizers.Optimizer
            Get
                Return _optimizer
            End Get
            Set(value As optimizers.Optimizer)
                _optimizer = value
            End Set
        End Property

        ''' <summary>损失函数（<c>Compile</c> 之后可用）。</summary>
        Public Property Loss As losses.LossFunction
            Get
                Return _loss
            End Get
            Set(value As losses.LossFunction)
                _loss = value
            End Set
        End Property

        ''' <summary>已编译的指标集合。</summary>
        Public ReadOnly Property CompiledMetrics As IReadOnlyList(Of metrics.Metric)
            Get
                Return _metrics
            End Get
        End Property

        ''' <summary>已登记的额外回调。</summary>
        Public ReadOnly Property Callbacks As IReadOnlyList(Of Callback)
            Get
                Return _callbacks
            End Get
        End Property

        ''' <summary>是否已调用 <c>Compile</c>。</summary>
        Public ReadOnly Property IsCompiled As Boolean
            Get
                Return _optimizer IsNot Nothing AndAlso _loss IsNot Nothing
            End Get
        End Property

#Region "编译"

        ''' <summary>编译模型。</summary>
        ''' <param name="optimizer">优化器</param>
        ''' <param name="loss">损失函数</param>
        ''' <param name="metricList">指标集合</param>
        Public Sub Compile(optimizer As optimizers.Optimizer, loss As losses.LossFunction,
                           Optional metricList As IEnumerable(Of metrics.Metric) = Nothing)
            If optimizer Is Nothing Then
                Throw New ArgumentNullException(NameOf(optimizer))
            End If

            If loss Is Nothing Then
                Throw New ArgumentNullException(NameOf(loss))
            End If

            _optimizer = optimizer
            _loss = loss
            _metrics = New List(Of metrics.Metric)()

            If metricList IsNot Nothing Then
                Call _metrics.AddRange(metricList)
            End If
        End Sub

        ''' <summary>编译模型（按名字构造优化器 / 损失 / 指标）。</summary>
        ''' <param name="optimizerName">优化器名（<c>sgd</c> / <c>adam</c> / <c>adamw</c> / <c>rmsprop</c>）</param>
        ''' <param name="lossName">损失名（<c>mse</c> / <c>sparse_categorical_crossentropy</c> ...）</param>
        ''' <param name="metricNames">指标名数组</param>
        Public Sub Compile(Optional optimizerName As String = "adam",
                           Optional lossName As String = "mse",
                           Optional metricNames As String() = Nothing)
            Dim list As New List(Of metrics.Metric)()

            If metricNames IsNot Nothing Then
                For Each item As String In metricNames
                    Call list.Add(Keras.metrics.create(item))
                Next
            End If

            Call Compile(Keras.optimizers.create(optimizerName), Keras.losses.create(lossName), list)
        End Sub

        ''' <summary>追加一个训练回调。</summary>
        Public Sub AddCallback(callback As Callback)
            If callback Is Nothing Then
                Throw New ArgumentNullException(NameOf(callback))
            End If

            callback.TrainingModel = Me
            Call _callbacks.Add(callback)
        End Sub

#End Region

#Region "训练"

        ''' <summary>训练模型。</summary>
        ''' <param name="x">特征，形状 <c>[samples, ...]</c></param>
        ''' <param name="y">标签张量</param>
        ''' <param name="epochs">轮数</param>
        ''' <param name="batchSize">批大小</param>
        ''' <param name="validationSplit">从末尾划出的验证比例（<c>0</c> 表示不验证）</param>
        ''' <param name="validationX">显式验证特征</param>
        ''' <param name="validationY">显式验证标签</param>
        ''' <param name="shuffle">每轮是否打乱</param>
        ''' <param name="verbose">是否打印进度</param>
        ''' <param name="callbacks">一次性回调</param>
        Public Function Fit(x As Tensor, y As Tensor,
                            Optional epochs As Integer = 1,
                            Optional batchSize As Integer = 32,
                            Optional validationSplit As Double = 0.0,
                            Optional validationX As Tensor = Nothing,
                            Optional validationY As Tensor = Nothing,
                            Optional shuffle As Boolean = True,
                            Optional verbose As Boolean = True,
                            Optional callbacks As IEnumerable(Of Callback) = Nothing) As History
            If x Is Nothing Then
                Throw New ArgumentNullException(NameOf(x))
            End If

            If y Is Nothing Then
                Throw New ArgumentNullException(NameOf(y))
            End If

            If Not IsCompiled Then
                Throw New InvalidOperationException("请先调用 Compile(optimizer, loss, metrics) 再训练")
            End If

            If x.Shape(0) <> y.Shape(0) Then
                Throw New ArgumentException(
                    $"特征样本数 {x.Shape(0)} 与标签样本数 {y.Shape(0)} 不一致")
            End If

            Dim n As Integer = x.Shape(0)
            Dim valCount As Integer = 0

            If validationX Is Nothing AndAlso validationSplit > 0.0 Then
                valCount = CInt(std.Floor(n * validationSplit))
            End If

            Dim trainCount As Integer = n - valCount

            If trainCount <= 0 Then
                Throw New ArgumentException("训练样本数为 0，请检查 validationSplit")
            End If

            Dim trainX As Tensor
            Dim trainY As Tensor
            Dim validX As Tensor = validationX
            Dim validY As Tensor = validationY
            Dim trainOrder As Integer()

            If valCount > 0 Then
                Dim trainIndices(trainCount - 1) As Integer
                Dim valIndices(valCount - 1) As Integer

                For i As Integer = 0 To trainCount - 1
                    trainIndices(i) = i
                Next

                For i As Integer = 0 To valCount - 1
                    valIndices(i) = trainCount + i
                Next

                trainX = KerasBackend.TakeRows(x, trainIndices)
                trainY = KerasBackend.TakeRows(y, trainIndices)
                validX = KerasBackend.TakeRows(x, valIndices)
                validY = KerasBackend.TakeRows(y, valIndices)
                trainOrder = trainIndices
            Else
                trainX = x
                trainY = y
                trainOrder = New Integer(trainCount - 1) {}

                For i As Integer = 0 To trainCount - 1
                    trainOrder(i) = i
                Next
            End If

            Dim history As New History()
            Dim active As New List(Of Callback)(_callbacks)

            Call active.Add(history)

            If callbacks IsNot Nothing Then
                For Each item As Callback In callbacks
                    item.TrainingModel = Me
                    Call active.Add(item)
                Next
            End If

            For Each item As Callback In active
                item.TrainingModel = Me
            Next

            Dim beginLogs As New Dictionary(Of String, Double)()

            For Each item As Callback In active
                Call item.OnTrainBegin(beginLogs)
            Next

            For epoch As Integer = 0 To epochs - 1
                Dim epochLogs As New Dictionary(Of String, Double)()

                For Each item As Callback In active
                    Call item.OnEpochBegin(epoch, epochLogs)
                Next

                If shuffle Then
                    Call ShuffleOrder(trainOrder)
                End If

                Call SetTraining(True)
                Call GradientTape.SetRecording(True)
                Call ResetMetrics(_metrics)

                Dim lossSum As Double = 0.0
                Dim sampleCount As Integer = 0
                Dim batch As Integer = 0
                Dim cursor As Integer = 0

                While cursor < trainCount
                    Dim count As Integer = std.Min(batchSize, trainCount - cursor)
                    Dim indices(count - 1) As Integer

                    Call Array.Copy(trainOrder, cursor, indices, 0, count)

                    Dim bx As Tensor = KerasBackend.TakeRows(trainX, indices)
                    Dim by As Tensor = KerasBackend.TakeRows(trainY, indices)
                    Dim xVar As Variable = KerasBackend.AsVariable(bx, Me.DType)
                    Dim weights As IReadOnlyList(Of Weight) = TrainableWeights

                    For Each weight As Weight In weights
                        Call weight.ZeroGrad()
                    Next

                    Dim yPred As Variable = Me.Invoke(xVar)
                    Dim batchLoss As Variable = _loss.[Call](by, yPred)
                    Dim total As Variable = batchLoss

                    For Each penalty As Variable In Me.Losses
                        total = ops.add(total, penalty)
                    Next

                    If Not total.RequiresGrad Then
                        Throw New InvalidOperationException(
                            "损失没有挂到计算图上：请确认模型至少包含一个可训练权重，且没有关闭梯度录制")
                    End If

                    Call total.Backward()
                    Call _optimizer.ApplyGradients(weights)

                    For Each metric As metrics.Metric In _metrics
                        Call metric.UpdateState(by, yPred.ToTensor())
                    Next

                    lossSum += batchLoss.ToDoubles()(0) * count
                    sampleCount += count
                    batch += 1
                    cursor += count

                    If verbose Then
                        Call Console.WriteLine(
                            $"  epoch {epoch + 1}/{epochs} - batch {batch}: loss={lossSum / sampleCount:F6}")
                    End If
                End While

                epochLogs("loss") = lossSum / std.Max(sampleCount, 1)

                For Each metric As metrics.Metric In _metrics
                    epochLogs(metric.Name) = metric.Result()
                Next

                If validX IsNot Nothing AndAlso validY IsNot Nothing Then
                    Dim validation As Dictionary(Of String, Double) = EvaluateCore(validX, validY, batchSize)

                    For Each item As KeyValuePair(Of String, Double) In validation
                        epochLogs("val_" & item.Key) = item.Value
                    Next
                End If

                Call SetTraining(True)

                Dim shouldStop As Boolean = False

                For Each item As Callback In active
                    Call item.OnEpochEnd(epoch, epochLogs)

                    If item.StopTraining Then
                        shouldStop = True
                    End If
                Next

                If verbose Then
                    Call Console.WriteLine($"epoch {epoch + 1}/{epochs} - " &
                        String.Join(" - ", epochLogs.Select(Function(pair) $"{pair.Key}: {pair.Value:F6}")))
                End If

                If shouldStop Then
                    Exit For
                End If
            Next

            Dim endLogs As New Dictionary(Of String, Double)()

            For Each item As Callback In active
                Call item.OnTrainEnd(endLogs)
            Next

            Return history
        End Function

        ''' <summary>用整数标签训练模型（等价于把 <paramref name="y"/> 转成 <see cref="Tensor"/>）。</summary>
        Public Function Fit(x As Tensor, y As Integer(),
                            Optional epochs As Integer = 1,
                            Optional batchSize As Integer = 32,
                            Optional validationSplit As Double = 0.0,
                            Optional shuffle As Boolean = True,
                            Optional verbose As Boolean = True,
                            Optional callbacks As IEnumerable(Of Callback) = Nothing) As History
            Dim labels(y.Length - 1) As Double

            For i As Integer = 0 To y.Length - 1
                labels(i) = y(i)
            Next

            Dim target As New Tensor(labels, y.Length)

            Return Fit(x, target, epochs, batchSize, validationSplit,
                       Nothing, Nothing, shuffle, verbose, callbacks)
        End Function

        ''' <summary>每轮打乱训练顺序。</summary>
        Private Shared Sub ShuffleOrder(order As Integer())
            For i As Integer = order.Length - 1 To 1 Step -1
                Dim j As Integer = CInt(std.Floor(KerasBackend.NextDouble() * (i + 1)))
                Dim temp As Integer = order(i)
                order(i) = order(j)
                order(j) = temp
            Next
        End Sub

        Private Shared Sub ResetMetrics(list As IReadOnlyList(Of metrics.Metric))
            For Each metric As metrics.Metric In list
                Call metric.ResetState()
            Next
        End Sub

#End Region

#Region "推理与评估"

        ''' <summary>批量预测。</summary>
        ''' <param name="x">特征</param>
        ''' <param name="batchSize">批大小</param>
        Public Function Predict(x As Tensor, Optional batchSize As Integer = 32) As Tensor
            If x Is Nothing Then
                Throw New ArgumentNullException(NameOf(x))
            End If

            Dim wasTraining As Boolean = Me.IsTraining
            Call SetTraining(False)

            Try
                Using GradientTape.NoGrad()
                    Dim n As Integer = x.Shape(0)
                    Dim parts As New List(Of Tensor)()
                    Dim cursor As Integer = 0

                    While cursor < n
                        Dim count As Integer = std.Min(batchSize, n - cursor)
                        Dim indices(count - 1) As Integer

                        For i As Integer = 0 To count - 1
                            indices(i) = cursor + i
                        Next

                        Dim bx As Tensor = KerasBackend.TakeRows(x, indices)
                        Dim yPred As Variable = Me.Invoke(KerasBackend.AsVariable(bx, Me.DType))
                        Call parts.Add(yPred.ToTensor())
                        cursor += count
                    End While

                    If parts.Count = 1 Then
                        Return parts(0)
                    End If

                    Return Tensor.computeKernel.Concat(parts.ToArray(), 0)
                End Using
            Finally
                Call SetTraining(wasTraining)
            End Try
        End Function

        ''' <summary>评估模型，返回 <c>[loss, metric1, metric2, ...]</c>。</summary>
        Public Function Evaluate(x As Tensor, y As Tensor,
                                 Optional batchSize As Integer = 32) As Double()
            Dim result As Dictionary(Of String, Double) = EvaluateCore(x, y, batchSize)
            Dim values As New List(Of Double)()

            Call values.Add(result("loss"))

            For Each metric As metrics.Metric In _metrics
                Call values.Add(result(metric.Name))
            Next

            Return values.ToArray()
        End Function

        ''' <summary>评估核心：返回 loss 与各指标。</summary>
        Protected Function EvaluateCore(x As Tensor, y As Tensor, batchSize As Integer) As Dictionary(Of String, Double)
            If Not IsCompiled Then
                Throw New InvalidOperationException("请先调用 Compile 再评估")
            End If

            Dim wasTraining As Boolean = Me.IsTraining
            Call SetTraining(False)

            Try
                Using GradientTape.NoGrad()
                    Call ResetMetrics(_metrics)

                    Dim n As Integer = x.Shape(0)
                    Dim lossSum As Double = 0.0
                    Dim sampleCount As Integer = 0
                    Dim cursor As Integer = 0

                    While cursor < n
                        Dim count As Integer = std.Min(batchSize, n - cursor)
                        Dim indices(count - 1) As Integer

                        For i As Integer = 0 To count - 1
                            indices(i) = cursor + i
                        Next

                        Dim bx As Tensor = KerasBackend.TakeRows(x, indices)
                        Dim by As Tensor = KerasBackend.TakeRows(y, indices)
                        Dim yPred As Variable = Me.Invoke(KerasBackend.AsVariable(bx, Me.DType))
                        Dim batchLoss As Variable = _loss.[Call](by, yPred)

                        For Each metric As metrics.Metric In _metrics
                            Call metric.UpdateState(by, yPred.ToTensor())
                        Next

                        lossSum += batchLoss.ToDoubles()(0) * count
                        sampleCount += count
                        cursor += count
                    End While

                    Dim result As New Dictionary(Of String, Double)()
                    result("loss") = lossSum / std.Max(sampleCount, 1)

                    For Each metric As metrics.Metric In _metrics
                        result(metric.Name) = metric.Result()
                    Next

                    Return result
                End Using
            Finally
                Call SetTraining(wasTraining)
            End Try
        End Function

        ''' <summary>保存整个模型（Sequential / Functional 为 <c>.keras</c> zip；子类化模型请用 <see cref="SaveWeights"/>）。</summary>
        Public Sub Save(path As String)
            Call saving.SaveModel(Me, path)
        End Sub

        ''' <summary>只保存权重（单文件，全部模型类型均可）。</summary>
        Public Sub SaveWeights(path As String)
            Call saving.SaveWeights(Me, path)
        End Sub

        ''' <summary>只加载权重。</summary>
        ''' <param name="path">权重文件</param>
        ''' <param name="inputShape">模型尚未构建时的输入形状（不含批量维）</param>
        Public Sub LoadWeights(path As String, Optional inputShape As Integer() = Nothing)
            Call saving.LoadWeights(Me, path, inputShape)
        End Sub

#End Region

#Region "汇总"

        ''' <summary>可训练参数总数。</summary>
        Public ReadOnly Property TrainableParameterCount As Integer
            Get
                Dim total As Integer = 0

                For Each weight As Weight In TrainableWeights
                    total += weight.Length
                Next

                Return total
            End Get
        End Property

        ''' <summary>不可训练参数总数。</summary>
        Public ReadOnly Property NonTrainableParameterCount As Integer
            Get
                Dim total As Integer = 0

                For Each weight As Weight In NonTrainableWeights
                    total += weight.Length
                Next

                Return total
            End Get
        End Property

        ''' <summary>参数总数。</summary>
        Public ReadOnly Property TotalParameterCount As Integer
            Get
                Return TrainableParameterCount + NonTrainableParameterCount
            End Get
        End Property

        ''' <summary>打印 Keras 风格模型摘要。</summary>
        Public Overridable Sub Summary()
            Call Console.WriteLine($"Model: ""{Name}"" ({backend.name(Me.DType)})")
            Call Console.WriteLine(New String("_"c, 65))
            Call Console.WriteLine($"{"Layer (type)",-32}{"Output Shape",-24}{"Param #",12}")
            Call Console.WriteLine(New String("="c, 65))

            For Each item As layers.Layer In CollectLayers()
                If TypeOf item Is Model Then
                    Continue For
                End If

                Dim shape As String = ShapeText(item.OutputShape)
                Dim label As String = item.Name & " (" & item.GetType().Name & ")"
                Call Console.WriteLine($"{label,-32}{shape,-24}{item.ParameterCount,12}")
            Next

            Call Console.WriteLine(New String("="c, 65))
            Call Console.WriteLine($"Total params: {TotalParameterCount:N0}")
            Call Console.WriteLine($"Trainable params: {TrainableParameterCount:N0}")
            Call Console.WriteLine($"Non-trainable params: {NonTrainableParameterCount:N0}")
            Call Console.WriteLine(New String("_"c, 65))
        End Sub

        Private Shared Function ShapeText(shape As Integer()) As String
            If shape Is Nothing Then
                Return "?"
            End If

            Dim items As New List(Of String)()

            For Each size As Integer In shape
                If size < 0 Then
                    Call items.Add("None")
                Else
                    Call items.Add(size.ToString())
                End If
            Next

            Return "(" & String.Join(", ", items) & ")"
        End Function

#End Region

    End Class

End Namespace
