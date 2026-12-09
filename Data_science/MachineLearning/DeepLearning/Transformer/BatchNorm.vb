' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\BatchNorm.vb
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace Transformer

    ''' <summary>
    ''' 一维批归一化（对应 <c>nn.BatchNorm1d</c>）：输入形状 <c>[N, C]</c>。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 推理（<see cref="Training"/> = False）使用 <see cref="RunningMean"/> /
    ''' <see cref="RunningVar"/>，因此与批量大小无关；训练时使用当前批次的均值/方差，
    ''' 并按 <see cref="Momentum"/> 更新运行统计量。
    ''' </para>
    ''' <para>
    ''' 权重名与 PyTorch <c>state_dict</c> 一致：
    ''' <c>prefix.weight</c>、<c>prefix.bias</c>、<c>prefix.running_mean</c>、
    ''' <c>prefix.running_var</c>、<c>prefix.num_batches_tracked</c>。
    ''' </para>
    ''' </remarks>
    Public Class BatchNorm1d

        ''' <summary>通道数。</summary>
        Public ReadOnly Property Channels As Integer

        ''' <summary>数值稳定项（PyTorch 默认 1e-5）。</summary>
        Public Property Eps As Double = 0.00001

        ''' <summary>运行统计量的动量（PyTorch 默认 0.1）。</summary>
        Public Property Momentum As Double = 0.1

        ''' <summary>是否处于训练模式。</summary>
        Public Property Training As Boolean = False

        ''' <summary>缩放参数 γ，形状 <c>[C]</c>。</summary>
        Public Property Gamma As Tensor

        ''' <summary>平移参数 β，形状 <c>[C]</c>。</summary>
        Public Property Beta As Tensor

        ''' <summary>运行均值，形状 <c>[C]</c>。</summary>
        Public Property RunningMean As Tensor

        ''' <summary>运行方差，形状 <c>[C]</c>。</summary>
        Public Property RunningVar As Tensor

        ''' <summary><c>num_batches_tracked</c> 的当前值（仅用于诊断/兼容存档）。</summary>
        Public Property NumBatchesTracked As Long = 0

        Public Sub New(channels As Integer, Optional eps As Double = 0.00001,
                       Optional momentum As Double = 0.1)
            If channels <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(channels))

            Me.Channels = channels
            Me.Eps = eps
            Me.Momentum = momentum

            Gamma = Tensor.Ones(New Integer() {channels})
            Beta = Tensor.Zeros(New Integer() {channels})
            RunningMean = Tensor.Zeros(New Integer() {channels})
            RunningVar = Tensor.Ones(New Integer() {channels})
        End Sub

        ''' <summary>
        ''' 前向：<c>y = (x - μ) / sqrt(σ² + eps) · γ + β</c>。
        ''' </summary>
        ''' <param name="x">输入，形状 <c>[N, C]</c></param>
        Public Function Forward(x As Tensor) As Tensor
            If x Is Nothing Then Throw New ArgumentNullException(NameOf(x))
            If x.Rank <> 2 Then
                Throw New ArgumentException($"BatchNorm1d 目前只支持二维输入 [N, C]，实际 [{String.Join(",", x.Shape)}]")
            End If
            If x.Shape(1) <> Channels Then
                Throw New ArgumentException($"BatchNorm1d 期望 {Channels} 个通道，实际 {x.Shape(1)}")
            End If

            Dim rows As Integer = x.Shape(0)
            Dim y As New Tensor(x.Shape)
            Dim src As Double() = x.Data
            Dim dst As Double() = y.Data
            Dim gammaData As Double() = Gamma.Data
            Dim betaData As Double() = Beta.Data
            Dim mean As Double()
            Dim invStd As Double()

            If Training Then
                mean = New Double(Channels - 1) {}
                Dim variance(Channels - 1) As Double

                For r As Integer = 0 To rows - 1
                    Dim offset As Integer = r * Channels

                    For c As Integer = 0 To Channels - 1
                        mean(c) += src(offset + c)
                    Next
                Next

                For c As Integer = 0 To Channels - 1
                    mean(c) /= std.Max(rows, 1)
                Next

                For r As Integer = 0 To rows - 1
                    Dim offset As Integer = r * Channels

                    For c As Integer = 0 To Channels - 1
                        Dim d As Double = src(offset + c) - mean(c)
                        variance(c) += d * d
                    Next
                Next

                invStd = New Double(Channels - 1) {}

                Dim runMean As Double() = RunningMean.Data
                Dim runVar As Double() = RunningVar.Data

                For c As Integer = 0 To Channels - 1
                    Dim biased As Double = variance(c) / std.Max(rows, 1)
                    Dim unbiased As Double = If(rows > 1, variance(c) / (rows - 1), biased)

                    invStd(c) = 1.0 / std.Sqrt(biased + Eps)
                    runMean(c) = (1.0 - Momentum) * runMean(c) + Momentum * mean(c)
                    runVar(c) = (1.0 - Momentum) * runVar(c) + Momentum * unbiased
                Next

                NumBatchesTracked += 1
                Call RunningMean.MarkHostModified()
                Call RunningVar.MarkHostModified()
            Else
                mean = RunningMean.Data
                invStd = New Double(Channels - 1) {}

                For c As Integer = 0 To Channels - 1
                    invStd(c) = 1.0 / std.Sqrt(RunningVar.Data(c) + Eps)
                Next
            End If

            For r As Integer = 0 To rows - 1
                Dim offset As Integer = r * Channels

                For c As Integer = 0 To Channels - 1
                    dst(offset + c) = (src(offset + c) - mean(c)) * invStd(c) * gammaData(c) + betaData(c)
                Next
            Next

            Call y.MarkHostModified()

            Return y
        End Function

        ''' <summary>
        ''' 从 PyTorch <c>state_dict</c> 绑定权重。
        ''' </summary>
        ''' <param name="weights">名称 → 张量</param>
        ''' <param name="prefix">参数名前缀，例如 <c>prot_norm</c></param>
        ''' <param name="strict">缺少键时是否抛异常</param>
        Public Sub LoadFrom(weights As IDictionary(Of String, Tensor), prefix As String,
                            Optional strict As Boolean = True)
            If weights Is Nothing Then Throw New ArgumentNullException(NameOf(weights))

            Dim scope As String = If(String.IsNullOrEmpty(prefix), "", prefix & ".")

            Call bind(weights, scope & "weight", Gamma, strict)
            Call bind(weights, scope & "bias", Beta, strict)
            Call bind(weights, scope & "running_mean", RunningMean, strict)
            Call bind(weights, scope & "running_var", RunningVar, strict)

            Dim tracked As Tensor = Nothing

            If weights.TryGetValue(scope & "num_batches_tracked", tracked) AndAlso tracked IsNot Nothing Then
                NumBatchesTracked = CLng(std.Round(tracked.Data(0)))
            End If
        End Sub

        Private Shared Sub bind(weights As IDictionary(Of String, Tensor), name As String,
                                target As Tensor, strict As Boolean)
            Dim source As Tensor = Nothing

            If Not weights.TryGetValue(name, source) Then
                If strict Then Throw New KeyNotFoundException($"BatchNorm1d 缺少权重：{name}")
                Return
            End If

            If source Is Nothing OrElse Not source.Shape.SequenceEqual(target.Shape) Then
                Throw New InvalidDataException(
                    $"BatchNorm1d 权重 {name} 形状不匹配：模型 [{String.Join(",", target.Shape)}]，" &
                    $"归档 [{If(source Is Nothing, "null", String.Join(",", source.Shape))}]")
            End If

            Call Array.Copy(source.Data, target.Data, target.Length)
            Call target.MarkHostModified()
        End Sub

    End Class

End Namespace
