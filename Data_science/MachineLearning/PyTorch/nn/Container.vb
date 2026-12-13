' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\nn\Container.vb
' /********************************************************************************/

Imports System.Globalization
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd

Namespace nn

    ''' <summary>顺序容器：把子模块按注册顺序依次前向（对应 <c>nn.Sequential</c>）。</summary>
    ''' <remarks>
    ''' 子模块的注册名是 <c>"0"</c>、<c>"1"</c>……，因此参数名与 PyTorch 完全一致
    ''' （<c>0.weight</c>、<c>2.bias</c>）。
    ''' </remarks>
    Public Class Sequential
        Inherits [Module]

        ''' <summary>创建空容器。</summary>
        Public Sub New()
        End Sub

        ''' <summary>用一组子模块创建容器。</summary>
        ''' <param name="modules">按前向顺序排列的子模块</param>
        Public Sub New(ParamArray modules As [Module]())
            If modules Is Nothing Then
                Return
            End If

            For i As Integer = 0 To modules.Length - 1
                Call Add(modules(i))
            Next
        End Sub

        ''' <summary>追加一个子模块。</summary>
        ''' <param name="child">子模块</param>
        Public Function Add(child As [Module]) As Sequential
            Call RegisterModule(Me.ChildCount.ToString(CultureInfo.InvariantCulture), child)

            Return Me
        End Function

        ''' <summary>子模块个数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return Me.ChildCount
            End Get
        End Property

        ''' <summary>按注册顺序前向。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Dim value As Variable = x

            For Each item As KeyValuePair(Of String, [Module]) In Me.Children
                value = item.Value.Forward(value)
            Next

            Return value
        End Function

    End Class

    ''' <summary>模块列表（对应 <c>nn.ModuleList</c>），只负责注册与按序号访问。</summary>
    Public Class ModuleList
        Inherits [Module]

        ''' <summary>创建空列表。</summary>
        Public Sub New()
        End Sub

        ''' <summary>用一组子模块创建列表。</summary>
        ''' <param name="modules">子模块</param>
        Public Sub New(ParamArray modules As [Module]())
            If modules Is Nothing Then
                Return
            End If

            For i As Integer = 0 To modules.Length - 1
                Call Add(modules(i))
            Next
        End Sub

        ''' <summary>追加一个子模块。</summary>
        ''' <param name="child">子模块</param>
        Public Function Add(child As [Module]) As ModuleList
            Call RegisterModule(Me.ChildCount.ToString(CultureInfo.InvariantCulture), child)

            Return Me
        End Function

        ''' <summary>子模块个数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return Me.ChildCount
            End Get
        End Property

        ''' <summary>按序号取子模块。</summary>
        ''' <param name="index">序号</param>
        Default Public Overloads ReadOnly Property Item(index As Integer) As [Module]
            Get
                Return Me(index.ToString(CultureInfo.InvariantCulture))
            End Get
        End Property

        ''' <summary>
        ''' 模块列表本身不做前向；请自行遍历 <see cref="Children"/>。
        ''' </summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Throw New NotSupportedException("ModuleList 不做前向，请遍历 Children 自行组合")
        End Function

    End Class

    ''' <summary>恒等映射（占位，常用于替换某一层）。</summary>
    Public Class Identity
        Inherits [Module]

        ''' <summary>原样返回输入。</summary>
        ''' <param name="x">输入</param>
        Public Overrides Function Forward(x As Variable) As Variable
            Return x
        End Function

    End Class

End Namespace
