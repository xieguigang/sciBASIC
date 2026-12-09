' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\Torch.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

''' <summary>
''' <c>torch</c> 风格的门面：张量构造、随机数、<c>no_grad</c> 作用域，以及
''' <c>save</c> / <c>load</c> 的转发。
''' </summary>
''' <remarks>
''' <para>
''' 门面只做两件事：把参数整理成 <see cref="Variable"/>，以及把随机数集中到一条可复现的序列上。
''' 数值计算全部下沉到 <see cref="Tensor"/> / <c>Tensor.computeKernel</c>。
''' </para>
''' <para>
''' <see cref="ManualSeed"/> 是必要的：<c>Tensor.Random</c> 在没有种子时每次都会
''' <c>New Random()</c>，连续调用可能拿到同一串数，训练与测试都无法复现。
''' </para>
''' </remarks>
Public Module Torch

    Private _random As New Random(20240101)

    ''' <summary>重置随机数序列（影响 <see cref="Rand"/>、<see cref="Randn"/> 与 Dropout）。</summary>
    ''' <param name="seed">随机种子</param>
    Public Sub ManualSeed(seed As Integer)
        _random = New Random(seed)
    End Sub

    ''' <summary>当前是否正在记录计算图（<c>no_grad</c> 作用域内为 <c>False</c>）。</summary>
    Public ReadOnly Property IsGradEnabled As Boolean
        Get
            Return Tape.Recording
        End Get
    End Property

    ''' <summary>
    ''' 进入"不记录计算图"的作用域（对应 <c>torch.no_grad()</c>）。
    ''' </summary>
    ''' <example>
    ''' <code>
    ''' Using Torch.NoGrad()
    '''     Dim y = model.Forward(x)
    ''' End Using
    ''' </code>
    ''' </example>
    Public Function NoGrad() As IDisposable
        Return New NoGradScope(Tape.Recording)
    End Function

    Private NotInheritable Class NoGradScope
        Implements IDisposable

        Private ReadOnly _previous As Boolean

        Public Sub New(previous As Boolean)
            _previous = previous
            Call Tape.SetRecording(False)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Call Tape.SetRecording(_previous)
        End Sub

    End Class

#Region "随机数"

    ''' <summary>取下一个 [0, 1) 均匀随机数（供 Dropout 等使用）。</summary>
    Friend Function NextDouble() As Double
        Return _random.NextDouble()
    End Function

    ''' <summary>均匀分布随机张量。</summary>
    ''' <param name="shape">形状</param>
    ''' <param name="minimum">下界</param>
    ''' <param name="maximum">上界</param>
    Friend Function RandUniform(shape As Integer(), minimum As Double, maximum As Double) As Tensor
        Dim total As Integer = Broadcast.SizeOf(shape)
        Dim data(total - 1) As Double

        For i As Integer = 0 To total - 1
            data(i) = _random.NextDouble() * (maximum - minimum) + minimum
        Next

        Return Tensor.Wrap(data, shape)
    End Function

    ''' <summary>标准正态随机张量（Box-Muller）。</summary>
    ''' <param name="shape">形状</param>
    Friend Function RandNormal(shape As Integer()) As Tensor
        Dim total As Integer = Broadcast.SizeOf(shape)
        Dim data(total - 1) As Double
        Dim i As Integer = 0

        While i < total
            Dim u1 As Double = 1.0 - _random.NextDouble()
            Dim u2 As Double = 1.0 - _random.NextDouble()
            Dim z0 As Double = std.Sqrt(-2.0 * std.Log(u1)) * std.Cos(2.0 * std.PI * u2)
            Dim z1 As Double = std.Sqrt(-2.0 * std.Log(u1)) * std.Sin(2.0 * std.PI * u2)

            data(i) = z0
            i += 1

            If i < total Then
                data(i) = z1
                i += 1
            End If
        End While

        Return Tensor.Wrap(data, shape)
    End Function

#End Region

#Region "构造"

    ''' <summary>全零张量。</summary>
    Public Function Zeros(ParamArray shape As Integer()) As Variable
        Return New Variable(Tensor.Zeros(shape), requiresGrad:=False)
    End Function

    ''' <summary>全一张量。</summary>
    Public Function Ones(ParamArray shape As Integer()) As Variable
        Return New Variable(Tensor.Ones(shape), requiresGrad:=False)
    End Function

    ''' <summary>填充指定值的张量。</summary>
    Public Function Full(shape As Integer(), value As Double) As Variable
        Dim tensor As New Tensor(shape)
        Call Array.Fill(tensor.Data, value)

        Return New Variable(tensor, requiresGrad:=False)
    End Function

    ''' <summary>单位矩阵。</summary>
    Public Function Eye(size As Integer) As Variable
        Return New Variable(Tensor.Identity(size), requiresGrad:=False)
    End Function

    ''' <summary>等差序列（不含终点）。</summary>
    Public Function Arange(start As Integer, [stop] As Integer, Optional stepSize As Integer = 1) As Variable
        Return New Variable(Tensor.Range(start, [stop], stepSize), requiresGrad:=False)
    End Function

    ''' <summary>等距序列（含两端）。</summary>
    Public Function Linspace(start As Double, [stop] As Double, count As Integer) As Variable
        If count <= 0 Then
            Throw New ArgumentOutOfRangeException(NameOf(count), $"元素个数必须为正数：{count}")
        End If

        Dim data(count - 1) As Double

        If count = 1 Then
            data(0) = start
        Else
            Dim stepSize As Double = ([stop] - start) / (count - 1)

            For i As Integer = 0 To count - 1
                data(i) = start + i * stepSize
            Next
        End If

        Return New Variable(New Tensor(data, count), requiresGrad:=False)
    End Function

    ''' <summary>[0, 1) 均匀分布随机张量。</summary>
    Public Function Rand(ParamArray shape As Integer()) As Variable
        Return New Variable(RandUniform(shape, 0.0, 1.0), requiresGrad:=False)
    End Function

    ''' <summary>标准正态随机张量。</summary>
    Public Function Randn(ParamArray shape As Integer()) As Variable
        Return New Variable(RandNormal(shape), requiresGrad:=False)
    End Function

    ''' <summary>由数值数组构造张量（数组会被克隆）。</summary>
    ''' <param name="values">数值</param>
    ''' <param name="shape">形状</param>
    Public Function TensorOf(values As Double(), ParamArray shape As Integer()) As Variable
        Return New Variable(New Tensor(values, shape), requiresGrad:=False)
    End Function

    ''' <summary>包装已有张量。</summary>
    ''' <param name="value">数值张量</param>
    ''' <param name="requiresGrad">是否需要梯度</param>
    Public Function FromTensor(value As Tensor, Optional requiresGrad As Boolean = False) As Variable
        Return New Variable(value, requiresGrad)
    End Function

#End Region

#Region "存档"

    ''' <summary>保存权重字典为 <c>.pt</c> 文件。</summary>
    ''' <param name="path">目标文件路径</param>
    ''' <param name="state">权重字典</param>
    Public Sub Save(path As String, state As PtStateDict)
        Call PtFile.Save(path, state)
    End Sub

    ''' <summary>保存模块的 <c>state_dict</c> 为 <c>.pt</c> 文件。</summary>
    ''' <param name="path">目标文件路径</param>
    ''' <param name="model">模块</param>
    Public Sub Save(path As String, model As nn.[Module])
        Call PtFile.Save(path, model.StateDict())
    End Sub

    ''' <summary>读取 <c>.pt</c> 文件的权重字典。</summary>
    ''' <param name="path">文件路径</param>
    Public Function Load(path As String) As PtStateDict
        Return PtFile.LoadStateDict(path)
    End Function

#End Region

End Module
