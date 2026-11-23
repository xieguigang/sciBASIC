Imports Microsoft.VisualBasic.Serialization.JSON

Namespace AnomalyDetection

    ''' <summary>
    ''' 8 类异常检测算法共享的结果对象：
    ''' <list type="bullet">
    ''' <item><see cref="Scores"/>：分数越大越异常，长度等于样本数；</item>
    ''' <item><see cref="Labels"/>：0 = 正常，1 = 异常；</item>
    ''' <item><see cref="Cutoff"/>：产生标签的阈值；</item>
    ''' <item><see cref="Ranking"/>：按分数降序排列的样本下标。</item>
    ''' </list>
    ''' </summary>
    Public Class AnomalyResult

        ''' <summary>算法名称。</summary>
        Public Property Algorithm As String

        ''' <summary>每个样本的异常分数（越大越异常）。</summary>
        Public Property Scores As Double()

        ''' <summary>每个样本的 0/1 标签。</summary>
        Public Property Labels As Integer()

        ''' <summary>判定异常的分数阈值。</summary>
        Public Property Cutoff As Double

        ''' <summary>按分数降序排列的样本下标。</summary>
        Public Property Ranking As Integer()

        ''' <summary>样本 ID（可选）。</summary>
        Public Property RowNames As String()

        ''' <summary>
        ''' 用于反序列化或手工构造结果的空构造函数。
        ''' </summary>
        Public Sub New()
        End Sub

        ''' <summary>
        ''' 由分数与阈值构造结果；标签与排名自动计算。
        ''' </summary>
        Public Sub New(algorithm As String, scores As Double(), cutoff As Double, Optional rowNames As String() = Nothing)
            If scores Is Nothing Then Throw New ArgumentNullException(NameOf(scores))

            Me.Algorithm = algorithm
            Me.Scores = scores
            Me.Cutoff = cutoff
            Me.RowNames = rowNames
            Me.Labels = AnomalyValidation.Labels(scores, cutoff)

            Dim ranking As Integer() = New Integer(scores.Length - 1) {}

            For i As Integer = 0 To ranking.Length - 1
                ranking(i) = i
            Next

            Array.Sort(ranking, Function(a As Integer, b As Integer) scores(b).CompareTo(scores(a)))
            Me.Ranking = ranking
        End Sub

        ''' <summary>异常样本数量。</summary>
        Public ReadOnly Property AnomalyCount As Integer
            Get
                If Labels Is Nothing Then Return 0
                Return Labels.Count(Function(x) x = 1)
            End Get
        End Property

        ''' <summary>
        ''' 把分数与标签写回 <see cref="Microsoft.VisualBasic.Data.NumericTable"/> 的标签列。
        ''' </summary>
        Public Function ApplyTo(table As Microsoft.VisualBasic.Data.NumericTable,
                                Optional scoreLabel As String = "anomaly_score",
                                Optional flagLabel As String = "is_anomaly") As Microsoft.VisualBasic.Data.NumericTable
            If table Is Nothing Then Throw New ArgumentNullException(NameOf(table))
            If Scores Is Nothing OrElse Scores.Length <> table.nsamples Then
                Throw New ArgumentException("the result length does not match the table row count!", NameOf(table))
            End If

            Call table.SetLabel(scoreLabel, Scores)
            Call table.SetLabel(flagLabel, Labels)
            Return table
        End Function

        ''' <summary>
        ''' 把结果序列化为 JSON（复用 Core 的 <c>GetJson</c>）。
        ''' </summary>
        Public Function ToJson(Optional indent As Boolean = True) As String
            Return Me.GetJson(indent)
        End Function
    End Class

End Namespace
