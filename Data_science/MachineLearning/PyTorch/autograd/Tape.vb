' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\autograd\Tape.vb
' /********************************************************************************/

Imports System.Threading
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow

Namespace autograd

    ''' <summary>
    ''' 计算图中的一个算子节点：记录输入、输出，以及"给定上游梯度后如何写回各输入梯度"。
    ''' </summary>
    Friend Class TapeNode

        ''' <summary>算子名（诊断用，例如 <c>MatMul</c>）。</summary>
        Friend Property Op As String

        ''' <summary>前向输入。</summary>
        Friend Property Inputs As Variable()

        ''' <summary>前向输出。</summary>
        Friend Property Output As Variable

        ''' <summary>反向闭包：接收输出梯度，把各输入的梯度累加进去。</summary>
        Friend Property Backward As Action(Of Tensor)

        ''' <summary>创建序号，用于拓扑排序（越大越靠近损失）。</summary>
        Friend Property Order As Long

        Public Overrides Function ToString() As String
            Return $"#{Order} {Op}"
        End Function

    End Class

    ''' <summary>
    ''' 记录计算图并在 <see cref="Variable.Backward"/> 时按拓扑逆序执行反向闭包。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 采用"闭包式反向"而不是"每个算子一个 Function 子类"：每个算子的反向逻辑就在它的前向
    ''' 代码旁边，闭包捕获前向已经算好的中间量（例如 <c>softmax</c> 的输出、池化的 <c>argMax</c>），
    ''' 不需要额外的 Context 对象，也不需要反射。
    ''' </para>
    ''' <para>
    ''' 排序依据是节点的创建序号：一条边总是从"先创建"流向"后创建"，因此按序号降序处理，
    ''' 每个节点的输出梯度在被消费之前一定已经累加完毕。
    ''' </para>
    ''' </remarks>
    Friend Module Tape

        <ThreadStatic>
        Private _recording As Boolean
        <ThreadStatic>
        Private _initialized As Boolean
        Private _order As Long

        ''' <summary>当前线程是否正在录制计算图。</summary>
        Friend ReadOnly Property Recording As Boolean
            Get
                If Not _initialized Then
                    _initialized = True
                    _recording = True
                End If

                Return _recording
            End Get
        End Property

        ''' <summary>设置当前线程的录制开关。</summary>
        Friend Sub SetRecording(value As Boolean)
            _initialized = True
            _recording = value
        End Sub

        ''' <summary>取下一个创建序号。</summary>
        Friend Function NextOrder() As Long
            Return Interlocked.Increment(_order)
        End Function

        ''' <summary>
        ''' 如果当前处于录制状态、且至少有一个输入需要梯度，则把 <paramref name="result"/>
        ''' 挂到计算图上。
        ''' </summary>
        ''' <param name="result">前向结果</param>
        ''' <param name="inputs">前向输入</param>
        ''' <param name="op">算子名</param>
        ''' <param name="backward">反向闭包</param>
        Friend Function Attach(result As Variable, inputs As Variable(), op As String,
                               backward As Action(Of Tensor)) As Variable
            If Not Recording Then
                Return result
            End If

            Dim requiresGrad As Boolean = False

            For Each input As Variable In inputs
                If input IsNot Nothing AndAlso input.RequiresGrad Then
                    requiresGrad = True
                    Exit For
                End If
            Next

            If Not requiresGrad Then
                Return result
            End If

            result.RequiresGrad = True
            result.Creator = New TapeNode With {
                .Op = op,
                .Inputs = inputs,
                .Output = result,
                .Backward = backward,
                .Order = NextOrder()
            }

            Return result
        End Function

        ''' <summary>
        ''' 从 <paramref name="root"/> 出发收集可达节点，按创建序号的逆序执行反向闭包。
        ''' </summary>
        ''' <param name="root">反传起点（通常是标量损失）</param>
        Friend Sub ExecuteBackward(root As Variable)
            If root Is Nothing OrElse root.Creator Is Nothing Then
                Return
            End If

            Dim nodes As New List(Of TapeNode)()
            Dim visited As New HashSet(Of TapeNode)()
            Dim stack As New Stack(Of TapeNode)()

            Call stack.Push(root.Creator)

            While stack.Count > 0
                Dim node As TapeNode = stack.Pop()

                If Not visited.Add(node) Then
                    Continue While
                End If

                Call nodes.Add(node)

                For Each input As Variable In node.Inputs
                    If input IsNot Nothing AndAlso input.Creator IsNot Nothing Then
                        Call stack.Push(input.Creator)
                    End If
                Next
            End While

            ' 序号越大越靠近损失：先处理上游，再处理下游
            Call nodes.Sort(Function(x, y) y.Order.CompareTo(x.Order))

            For Each node As TapeNode In nodes
                Dim gradient As Tensor = node.Output.Gradient

                If gradient Is Nothing Then
                    Continue For
                End If

                Call node.Backward.Invoke(gradient)

                ' 中间结果的梯度用完即释放，避免重复反传时静默翻倍
                Call node.Output.ClearGradient()
            Next
        End Sub

    End Module

End Namespace
