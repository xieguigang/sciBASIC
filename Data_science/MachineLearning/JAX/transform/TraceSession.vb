' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/TraceSession.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Transform

    ''' <summary>
    ''' 一次函数 trace 的输入/输出结构。输入叶子可以是具体数组，也可以是外层 tracer。
    ''' </summary>
    Public NotInheritable Class TraceSession

        Private ReadOnly _inputLeaves As New List(Of Object)()
        Private ReadOnly _inputVars As New List(Of Var)()
        Private ReadOnly _argFlatten As New List(Of TraceFlatten)()
        Private ReadOnly _outputFlat As TraceFlatten

        Private Sub New(f As JaxFunction, args As Object(), name As String)
            Me.Context = New TraceContext(name)
            Me.Builder = Context.Builder

            If args Is Nothing OrElse args.Length = 0 Then
                Throw New ArgumentException("JAX 函数至少需要一个参数", NameOf(args))
            End If

            Dim tracedArgs(args.Length - 1) As Object

            For i As Integer = 0 To args.Length - 1
                Dim flat As TraceFlatten = TraceTree.Flatten(args(i))
                Call _argFlatten.Add(flat)

                Dim tracerLeaves(flat.Leaves.Length - 1) As Object

                For j As Integer = 0 To flat.Leaves.Length - 1
                    Dim leaf As Object = flat.Leaves(j)
                    Dim aval As Aval

                    If TypeOf leaf Is Tracer Then
                        aval = DirectCast(leaf, Tracer).Aval
                    ElseIf TypeOf leaf Is JaxArray Then
                        aval = DirectCast(leaf, JaxArray).Aval
                    Else
                        Throw New NotSupportedException($"不支持的输入叶子类型：{leaf.GetType().FullName}")
                    End If

                    Dim inputVar As Var = Builder.NewInput(aval)
                    Call _inputVars.Add(inputVar)
                    Call _inputLeaves.Add(leaf)
                    tracerLeaves(j) = New Tracer(Context, inputVar)
                Next

                tracedArgs(i) = TraceTree.Replace(args(i), tracerLeaves)
            Next

            Me.Output = f(tracedArgs)
            _outputFlat = TraceTree.Flatten(Me.Output)
            Dim outputTracers(_outputFlat.Leaves.Length - 1) As Tracer

            For i As Integer = 0 To outputTracers.Length - 1
                Dim leaf As Object = _outputFlat.Leaves(i)
                Dim tracer As Tracer = TryCast(leaf, Tracer)

                If tracer Is Nothing Then
                    If TypeOf leaf Is JaxArray Then
                        Dim literal As Var = Builder.AddLiteral(DirectCast(leaf, JaxArray))
                        tracer = New Tracer(Context, literal)
                    Else
                        Throw New NotSupportedException($"不支持的输出叶子类型：{leaf.GetType().FullName}")
                    End If
                ElseIf Not ReferenceEquals(tracer.Context, Me.Context) Then
                    Throw New InvalidOperationException("输出 tracer 不属于当前 trace 层")
                End If

                outputTracers(i) = tracer
            Next

            Me.OutputTracers = outputTracers
        End Sub

        Public ReadOnly Property Context As TraceContext
        Public ReadOnly Property Builder As JaxprBuilder
        Public ReadOnly Property InputVars As Var()
            Get
                Return _inputVars.ToArray()
            End Get
        End Property
        Public ReadOnly Property InputLeaves As Object()
            Get
                Return _inputLeaves.ToArray()
            End Get
        End Property
        Public ReadOnly Property ArgFlatten As TraceFlatten()
            Get
                Return _argFlatten.ToArray()
            End Get
        End Property
        Public ReadOnly Property Output As Object
        Public ReadOnly Property OutputTracers As Tracer()

        Public ReadOnly Property OutputFlat As TraceFlatten
            Get
                Return _outputFlat
            End Get
        End Property

        Public Function TracerOf(value As Var) As Tracer
            Return New Tracer(Context, value)
        End Function

        Public Function Finish(name As String, outVars As Var()) As Jaxpr
            Return Builder.Finish(name, outVars)
        End Function

        Public Shared Function Trace(f As JaxFunction, args As Object(), name As String) As TraceSession
            Return New TraceSession(f, args, name)
        End Function

    End Class

End Namespace
