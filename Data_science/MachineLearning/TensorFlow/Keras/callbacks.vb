' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/callbacks.vb
'
'  训练回调：History / EarlyStopping / ModelCheckpoint / LambdaCallback。
' /********************************************************************************/

Imports std = System.Math

Namespace Keras

    ''' <summary>
    ''' 训练回调基类（对应 <c>keras.callbacks.Callback</c>）。
    ''' </summary>
    Public MustInherit Class Callback

        ''' <summary>正在训练的模型（由 <see cref="Model"/> 注入）。</summary>
        Public Property TrainingModel As Model

        ''' <summary>置为 <c>True</c> 可在本轮结束后停止训练。</summary>
        Public Property StopTraining As Boolean

        ''' <summary>训练开始时调用。</summary>
        Public Overridable Sub OnTrainBegin(logs As IDictionary(Of String, Double))
        End Sub

        ''' <summary>训练结束时调用。</summary>
        Public Overridable Sub OnTrainEnd(logs As IDictionary(Of String, Double))
        End Sub

        ''' <summary>每轮开始时调用。</summary>
        Public Overridable Sub OnEpochBegin(epoch As Integer, logs As IDictionary(Of String, Double))
        End Sub

        ''' <summary>每轮结束时调用。</summary>
        Public Overridable Sub OnEpochEnd(epoch As Integer, logs As IDictionary(Of String, Double))
        End Sub

    End Class

    ''' <summary>训练历史记录（对应 <c>keras.callbacks.History</c>）。</summary>
    ''' <remarks>
    ''' 由于 VB 不允许成员与类同名，Keras 的 <c>history.history</c> 在这里叫
    ''' <see cref="Records"/>。
    ''' </remarks>
    Public Class History
        Inherits Callback

        Private ReadOnly _epoch As New List(Of Dictionary(Of String, Double))()
        Private ReadOnly _records As New Dictionary(Of String, List(Of Double))()

        ''' <summary>逐轮日志（原样保存）。</summary>
        Public ReadOnly Property Epoch As IReadOnlyList(Of Dictionary(Of String, Double))
            Get
                Return _epoch
            End Get
        End Property

        ''' <summary>按指标名横向汇总的训练曲线（Keras 的 <c>history.history</c>）。</summary>
        Public ReadOnly Property Records As IReadOnlyDictionary(Of String, List(Of Double))
            Get
                Return _records
            End Get
        End Property

        ''' <summary>取某条曲线；不存在时返回空数组。</summary>
        Public Function GetValues(key As String) As Double()
            Dim values As List(Of Double) = Nothing

            If _records.TryGetValue(key, values) Then
                Return values.ToArray()
            End If

            Return New Double() {}
        End Function

        Public Overrides Sub OnEpochEnd(epoch As Integer, logs As IDictionary(Of String, Double))
            Dim snapshot As New Dictionary(Of String, Double)()

            For Each item As KeyValuePair(Of String, Double) In logs
                snapshot(item.Key) = item.Value

                Dim values As List(Of Double) = Nothing

                If Not _records.TryGetValue(item.Key, values) Then
                    values = New List(Of Double)()
                    _records(item.Key) = values
                End If

                Call values.Add(item.Value)
            Next

            Call _epoch.Add(snapshot)
        End Sub

    End Class

    ''' <summary>早停回调。</summary>
    Public Class EarlyStopping
        Inherits Callback

        Private _best As Double
        Private _hasBest As Boolean
        Private _wait As Integer
        Private ReadOnly _snapshot As New Dictionary(Of Weight, Double())()

        ''' <summary>创建早停回调。</summary>
        ''' <param name="monitor">监控的日志键</param>
        ''' <param name="patience">容忍轮数</param>
        ''' <param name="minDelta">最小改善幅度</param>
        ''' <param name="mode"><c>min</c> 或 <c>max</c></param>
        ''' <param name="restoreBestWeights">停止后是否回滚到最优权重</param>
        Public Sub New(Optional monitor As String = "val_loss",
                       Optional patience As Integer = 0,
                       Optional minDelta As Double = 0.0,
                       Optional mode As String = "min",
                       Optional restoreBestWeights As Boolean = True)
            Me.Monitor = monitor
            Me.Patience = patience
            Me.MinDelta = minDelta
            Me.Mode = mode
            Me.RestoreBestWeights = restoreBestWeights
        End Sub

        ''' <summary>监控的日志键。</summary>
        Public Property Monitor As String

        ''' <summary>容忍轮数。</summary>
        Public Property Patience As Integer

        ''' <summary>最小改善幅度。</summary>
        Public Property MinDelta As Double

        ''' <summary>优化方向（<c>min</c> / <c>max</c>）。</summary>
        Public Property Mode As String

        ''' <summary>停止后是否回滚到最优权重。</summary>
        Public Property RestoreBestWeights As Boolean

        ''' <summary>当前最优值。</summary>
        Public ReadOnly Property Best As Double
            Get
                If Not _hasBest Then
                    Return If(IsMaxMode(), Double.NegativeInfinity, Double.PositiveInfinity)
                End If

                Return _best
            End Get
        End Property

        Private Function IsMaxMode() As Boolean
            Return String.Equals(Mode, "max", StringComparison.OrdinalIgnoreCase)
        End Function

        Public Overrides Sub OnEpochEnd(epoch As Integer, logs As IDictionary(Of String, Double))
            Dim value As Double

            If Not logs.TryGetValue(Monitor, value) Then
                Return
            End If

            If IsImprovement(value) Then
                _best = value
                _hasBest = True
                _wait = 0
                Call CaptureWeights()
                Return
            End If

            _wait += 1

            If _wait > Patience Then
                Me.StopTraining = True

                If RestoreBestWeights Then
                    Call RestoreWeights()
                End If
            End If
        End Sub

        Private Function IsImprovement(value As Double) As Boolean
            If Not _hasBest Then
                Return True
            End If

            If IsMaxMode() Then
                Return value > _best + MinDelta
            End If

            Return value < _best - MinDelta
        End Function

        Private Sub CaptureWeights()
            Call _snapshot.Clear()

            If TrainingModel Is Nothing Then
                Return
            End If

            For Each weight As Weight In TrainingModel.TrainableWeights
                _snapshot(weight) = CType(weight.Data.Data.Clone(), Double())
            Next
        End Sub

        Private Sub RestoreWeights()
            For Each item As KeyValuePair(Of Weight, Double()) In _snapshot
                If item.Key.Data.Data.Length = item.Value.Length Then
                    Call Array.Copy(item.Value, item.Key.Data.Data, item.Value.Length)
                    Call item.Key.Data.MarkHostModified()
                End If
            Next
        End Sub

    End Class

    ''' <summary>按监控指标保存最优模型的回调。</summary>
    Public Class ModelCheckpoint
        Inherits Callback

        Private _best As Double
        Private _hasBest As Boolean

        ''' <summary>创建检查点回调。</summary>
        ''' <param name="filePath">目标 <c>.keras</c> 路径</param>
        ''' <param name="monitor">监控的日志键</param>
        ''' <param name="saveBestOnly">是否只在改善时保存</param>
        ''' <param name="mode"><c>min</c> 或 <c>max</c></param>
        Public Sub New(filePath As String,
                       Optional monitor As String = "val_loss",
                       Optional saveBestOnly As Boolean = True,
                       Optional mode As String = "min")
            Me.FilePath = filePath
            Me.Monitor = monitor
            Me.SaveBestOnly = saveBestOnly
            Me.Mode = mode
        End Sub

        ''' <summary>目标文件路径。</summary>
        Public Property FilePath As String

        ''' <summary>监控的日志键。</summary>
        Public Property Monitor As String

        ''' <summary>是否只在改善时保存。</summary>
        Public Property SaveBestOnly As Boolean

        ''' <summary>优化方向（<c>min</c> / <c>max</c>）。</summary>
        Public Property Mode As String

        Private Function IsMaxMode() As Boolean
            Return String.Equals(Mode, "max", StringComparison.OrdinalIgnoreCase)
        End Function

        Public Overrides Sub OnEpochEnd(epoch As Integer, logs As IDictionary(Of String, Double))
            If TrainingModel Is Nothing Then
                Return
            End If

            If SaveBestOnly Then
                Dim value As Double

                If Not logs.TryGetValue(Monitor, value) Then
                    Return
                End If

                If _hasBest Then
                    Dim better As Boolean = If(IsMaxMode(), value > _best, value < _best)

                    If Not better Then
                        Return
                    End If
                End If

                _best = value
                _hasBest = True
            End If

            Call saving.SaveModel(TrainingModel, FilePath)
        End Sub

    End Class

    ''' <summary>用委托实现的轻量回调。</summary>
    Public Class LambdaCallback
        Inherits Callback

        ''' <summary>每轮结束时执行的委托（参数：轮次、日志）。</summary>
        Public Property OnEpochEndAction As Action(Of Integer, IDictionary(Of String, Double))

        Public Overrides Sub OnEpochEnd(epoch As Integer, logs As IDictionary(Of String, Double))
            If OnEpochEndAction IsNot Nothing Then
                Call OnEpochEndAction.Invoke(epoch, logs)
            End If
        End Sub

    End Class

End Namespace
