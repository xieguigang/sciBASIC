' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Module.vb
' /********************************************************************************/

Imports System.Collections.Specialized
Imports System.IO
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace nn

    ''' <summary>带全名的参数（<c>NamedParameters()</c> 的元素）。</summary>
    Public Class NamedParameter

        ''' <summary>全名，例如 <c>0.weight</c>、<c>encoder.layers.1.linear1.bias</c>。</summary>
        Public Property Name As String

        ''' <summary>参数本身。</summary>
        Public Property Value As Parameter

        Public Overrides Function ToString() As String
            Return $"{Name}: [{String.Join(", ", Value.Shape)}]"
        End Function

    End Class

    ''' <summary>
    ''' 所有神经网络模块的基类：参数注册表、命名参数、<c>state_dict</c> 读写、训练/推理模式切换。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 名字里的方括号是必需的：<c>Module</c> 是 VB 关键字，声明与继承都要写成
    ''' <c>[Module]</c>（与 PyTorch 的 <c>nn.Module</c> 保持一致）。
    ''' </para>
    ''' <para>
    ''' 树形结构的命名规则完全照 PyTorch：子模块以注册名作为前缀，各段之间用 <c>.</c> 连接，
    ''' 因此 <c>Sequential(Linear, ReLU, Linear)</c> 的参数名是
    ''' <c>0.weight / 0.bias / 2.weight / 2.bias</c>——这与 <c>torch.save(model.state_dict())</c>
    ''' 产出的 <c>.pt</c> 文件逐键对应。
    ''' </para>
    ''' <para>
    ''' 参数与缓冲区都以 <see cref="OrderedDictionary"/> 保存，从而让 <c>state_dict</c> 的键顺序
    ''' 稳定可复现。
    ''' </para>
    ''' </remarks>
    Public MustInherit Class [Module]

        Private ReadOnly _children As New OrderedDictionary(StringComparer.Ordinal)
        Private ReadOnly _parameters As New OrderedDictionary(StringComparer.Ordinal)
        Private ReadOnly _buffers As New OrderedDictionary(StringComparer.Ordinal)

        ''' <summary>模块名（诊断用；不参与 <c>state_dict</c> 的键。键由注册名决定）。</summary>
        Public Property Name As String

        ''' <summary>是否处于训练模式（影响 <c>Dropout</c> 等层的行为）。</summary>
        Public Property IsTraining As Boolean = True

#Region "注册"

        ''' <summary>注册子模块。</summary>
        ''' <param name="name">注册名（作为参数名前缀）</param>
        ''' <param name="child">子模块</param>
        Protected Sub RegisterModule(name As String, child As [Module])
            If String.IsNullOrEmpty(name) Then
                Throw New ArgumentException("子模块的注册名不能为空", NameOf(name))
            End If

            If child Is Nothing Then
                Throw New ArgumentNullException(NameOf(child))
            End If

            _children(name) = child

            If String.IsNullOrEmpty(child.Name) Then
                child.Name = name
            End If
        End Sub

        ''' <summary>注册可训练参数。</summary>
        ''' <param name="name">注册名（叶子参数名）</param>
        ''' <param name="value">参数</param>
        Protected Sub RegisterParameter(name As String, value As Parameter)
            If String.IsNullOrEmpty(name) Then
                Throw New ArgumentException("参数的注册名不能为空", NameOf(name))
            End If

            If value Is Nothing Then
                Throw New ArgumentNullException(NameOf(value))
            End If

            If String.IsNullOrEmpty(value.Name) Then
                value.Name = name
            End If

            _parameters(name) = value
        End Sub

        ''' <summary>注册缓冲区（参与 <c>state_dict</c>，但不求梯度）。</summary>
        ''' <param name="name">注册名</param>
        ''' <param name="value">缓冲区张量</param>
        Protected Sub RegisterBuffer(name As String, value As Tensor)
            If String.IsNullOrEmpty(name) Then
                Throw New ArgumentException("缓冲区的注册名不能为空", NameOf(name))
            End If

            If value Is Nothing Then
                Throw New ArgumentNullException(NameOf(value))
            End If

            _buffers(name) = value
        End Sub

#End Region

#Region "枚举"

        ''' <summary>已注册的子模块（保持注册顺序）。</summary>
        Public ReadOnly Property Children As IEnumerable(Of KeyValuePair(Of String, [Module]))
            Get
                Dim result As New List(Of KeyValuePair(Of String, [Module]))()

                For Each key As Object In _children.Keys
                    Call result.Add(New KeyValuePair(Of String, [Module])(
                        CStr(key), DirectCast(_children(key), [Module])))
                Next

                Return result
            End Get
        End Property

        ''' <summary>已注册的子模块数量。</summary>
        Friend ReadOnly Property ChildCount As Integer
            Get
                Return _children.Count
            End Get
        End Property

        ''' <summary>本模块及全部子模块的参数（不带名字）。</summary>
        Public Function Parameters() As IEnumerable(Of Parameter)
            Dim result As New List(Of Parameter)()

            For Each item As NamedParameter In NamedParameters()
                Call result.Add(item.Value)
            Next

            Return result
        End Function

        ''' <summary>本模块及全部子模块的参数（带全名）。</summary>
        ''' <param name="prefix">名字前缀（递归时由父模块传入）</param>
        Public Iterator Function NamedParameters(Optional prefix As String = Nothing) As IEnumerable(Of NamedParameter)
            Dim scope As String = If(prefix, "")

            For Each key As Object In _parameters.Keys
                Yield New NamedParameter With {
                    .Name = scope & CStr(key),
                    .Value = DirectCast(_parameters(key), Parameter)
                }
            Next

            For Each key As Object In _children.Keys
                Dim child As [Module] = DirectCast(_children(key), [Module])

                For Each item As NamedParameter In child.NamedParameters(scope & CStr(key) & ".")
                    Yield item
                Next
            Next
        End Function

        ''' <summary>本模块及全部子模块的缓冲区（带全名）。</summary>
        ''' <param name="prefix">名字前缀（递归时由父模块传入）</param>
        Public Iterator Function NamedBuffers(Optional prefix As String = Nothing) As IEnumerable(Of KeyValuePair(Of String, Tensor))
            Dim scope As String = If(prefix, "")

            For Each key As Object In _buffers.Keys
                Yield New KeyValuePair(Of String, Tensor)(
                    scope & CStr(key), DirectCast(_buffers(key), Tensor))
            Next

            For Each key As Object In _children.Keys
                Dim child As [Module] = DirectCast(_children(key), [Module])

                For Each item As KeyValuePair(Of String, Tensor) In child.NamedBuffers(scope & CStr(key) & ".")
                    Yield item
                Next
            Next
        End Function

        ''' <summary>按注册名取子模块。</summary>
        ''' <param name="name">注册名</param>
        Default Public ReadOnly Property Item(name As String) As [Module]
            Get
                If name IsNot Nothing AndAlso _children.Contains(name) Then
                    Return DirectCast(_children(name), [Module])
                End If

                Throw New KeyNotFoundException($"模块 '{Me}' 中不存在子模块 '{name}'")
            End Get
        End Property

#End Region

#Region "state_dict"

        ''' <summary>
        ''' 导出 <c>state_dict</c>（参数 + 缓冲区），键名与 PyTorch 一致。
        ''' </summary>
        ''' <remarks>
        ''' 与 <c>nn.Module.state_dict()</c> 一样，这里返回的是参数的<b>引用</b>而不是副本
        ''' （零拷贝，便于直接落盘）。如果需要"训练前的快照"，请自行复制张量，
        ''' 否则后续的参数更新会同时反映到这份字典里。
        ''' </remarks>
        Public Function StateDict() As PtStateDict
            Dim state As New PtStateDict()

            For Each item As NamedParameter In NamedParameters()
                Call state.Add(item.Name, item.Value.Data, item.Value.DType, item.Value.RequiresGrad)
            Next

            For Each item As KeyValuePair(Of String, Tensor) In NamedBuffers()
                Call state.Add(item.Key, item.Value, PtElementType.Float32, False)
            Next

            Return state
        End Function

        ''' <summary>
        ''' 从 <c>state_dict</c> 装载参数。
        ''' </summary>
        ''' <param name="state">权重字典（通常来自 <see cref="PtFile.LoadStateDict(String)"/>)</param>
        ''' <param name="strict">
        ''' <c>True</c> 时出现缺失键或多余键即抛异常；<c>False</c> 时尽量装载并返回报告
        ''' </param>
        ''' <exception cref="InvalidDataException">strict 模式下键不匹配，或任意模式下形状不一致</exception>
        Public Function LoadStateDict(state As PtStateDict, Optional strict As Boolean = True) As PtLoadReport
            If state Is Nothing Then
                Throw New ArgumentNullException(NameOf(state))
            End If

            Dim parameters As New List(Of NamedParameter)(NamedParameters())
            Dim buffers As New List(Of KeyValuePair(Of String, Tensor))(NamedBuffers())
            Dim expected As New HashSet(Of String)(StringComparer.Ordinal)

            For Each item As NamedParameter In parameters
                Call expected.Add(item.Name)
            Next

            For Each item As KeyValuePair(Of String, Tensor) In buffers
                Call expected.Add(item.Key)
            Next

            Dim missing As String() = expected.
                Where(Function(name) Not state.ContainsKey(name)).
                OrderBy(Function(name) name, StringComparer.Ordinal).
                ToArray()
            Dim unexpected As String() = state.Names.
                Where(Function(name) Not expected.Contains(name)).
                OrderBy(Function(name) name, StringComparer.Ordinal).
                ToArray()

            If strict AndAlso (missing.Length > 0 OrElse unexpected.Length > 0) Then
                Throw New InvalidDataException(
                    $"state_dict 与模型 '{Me}' 不匹配：缺失 [{String.Join(", ", missing)}]，" &
                    $"多余 [{String.Join(", ", unexpected)}]")
            End If

            Dim loaded As Integer = 0

            For Each item As NamedParameter In parameters
                Dim tensor As Tensor = Nothing

                If state.TryGetTensor(item.Name, tensor) Then
                    Call CopyInto(item.Name, item.Value.Data, tensor)
                    loaded += 1
                End If
            Next

            For Each item As KeyValuePair(Of String, Tensor) In buffers
                Dim tensor As Tensor = Nothing

                If state.TryGetTensor(item.Key, tensor) Then
                    Call CopyInto(item.Key, item.Value, tensor)
                    loaded += 1
                End If
            Next

            Return New PtLoadReport With {
                .MissingKeys = missing,
                .UnexpectedKeys = unexpected,
                .LoadedCount = loaded,
                .ExpectedCount = expected.Count,
                .IsStrict = strict
            }
        End Function

        Private Shared Sub CopyInto(name As String, target As Tensor, source As Tensor)
            If Not target.Shape.SequenceEqual(source.Shape) Then
                Throw New InvalidDataException(
                    $"参数 '{name}' 的形状不匹配：模型为 [{String.Join(", ", target.Shape)}]，" &
                    $"归档为 [{String.Join(", ", source.Shape)}]")
            End If

            Call Array.Copy(source.Data, target.Data, target.Length)
            Call target.MarkHostModified()
        End Sub

        ''' <summary>把当前的 <c>state_dict</c> 保存为 PyTorch <c>.pt</c> 文件。</summary>
        ''' <param name="path">目标文件路径</param>
        Public Sub Save(path As String)
            Call PtFile.Save(path, StateDict())
        End Sub

#End Region

#Region "训练模式与梯度"

        ''' <summary>切换训练 / 推理模式（递归到全部子模块）。</summary>
        ''' <param name="mode">是否训练模式</param>
        Public Sub Train(Optional mode As Boolean = True)
            Me.IsTraining = mode

            For Each key As Object In _children.Keys
                DirectCast(_children(key), [Module]).Train(mode)
            Next
        End Sub

        ''' <summary>切换到推理模式。</summary>
        Public Sub Eval()
            Call Train(False)
        End Sub

        ''' <summary>清空全部参数的梯度。</summary>
        Public Sub ZeroGrad()
            For Each parameter As Parameter In Me.Parameters()
                Call parameter.ZeroGrad()
            Next
        End Sub

        ''' <summary>前向计算。</summary>
        ''' <param name="x">输入</param>
        Public MustOverride Function Forward(x As Variable) As Variable

        ''' <summary>前向计算的简写（等价于 <see cref="Forward"/>）。</summary>
        ''' <param name="x">输入</param>
        Public Function Invoke(x As Variable) As Variable
            Return Forward(x)
        End Function

#End Region

        Public Overrides Function ToString() As String
            Return $"{Me.GetType().Name}({NamedParameters().Count()} parameters)"
        End Function

    End Class

End Namespace
