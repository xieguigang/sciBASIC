' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/Jit.vb
' /********************************************************************************/

Imports System.Diagnostics
Imports System.Text
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Transform

    Public NotInheritable Class CompiledFunction

        Private ReadOnly _f As JaxFunction
        Private ReadOnly _cache As New Dictionary(Of String, CompiledEntry)(StringComparer.Ordinal)
        Private _compileCount As Integer
        Private _cacheHitCount As Integer
        Private _lastCompileMilliseconds As Double

        Friend Sub New(f As JaxFunction)
            _f = f
        End Sub

        Public ReadOnly Property CompileCount As Integer
            Get
                Return _compileCount
            End Get
        End Property

        Public ReadOnly Property CacheHitCount As Integer
            Get
                Return _cacheHitCount
            End Get
        End Property

        Public ReadOnly Property CacheMissCount As Integer
            Get
                Return _compileCount
            End Get
        End Property

        Public ReadOnly Property LastCompileMilliseconds As Double
            Get
                Return _lastCompileMilliseconds
            End Get
        End Property

        Public Function Invoke(args As Object()) As Object
            If Tracer.Any(args) Then
                Return InvokeAbstract(args)
            End If

            Dim flatArgs As PyTreeFlatten() = New PyTreeFlatten(args.Length - 1) {}
            Dim leaves(args.Length - 1)() As JaxArray

            For i As Integer = 0 To args.Length - 1
                flatArgs(i) = PyTree.Flatten(args(i))
                leaves(i) = flatArgs(i).Leaves
            Next

            Dim signature As String = SignatureOf(flatArgs)
            Dim entry As CompiledEntry = Nothing

            If _cache.TryGetValue(signature, entry) Then
                _cacheHitCount += 1
            Else
                Dim started As Long = Stopwatch.GetTimestamp()
                Dim session As TraceSession = TraceSession.Trace(_f, args, "jit")
                Dim outputVars(session.OutputTracers.Length - 1) As Var

                For i As Integer = 0 To outputVars.Length - 1
                    outputVars(i) = session.OutputTracers(i).Var
                Next

                entry = New CompiledEntry With {
                    .Jaxpr = Passes.DeadCodeEliminate(session.Finish("jit", outputVars)),
                    .OutputDef = session.OutputFlat.TreeDef,
                    .InputCount = session.InputLeaves.Length
                }

                If _cache.Count >= 32 Then
                    _cache.Clear()
                End If

                _cache(signature) = entry
                _compileCount += 1
                _lastCompileMilliseconds =
                    (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency
            End If

            Dim inputs As New List(Of JaxArray)()

            For Each group As JaxArray() In leaves
                Call inputs.AddRange(group)
            Next

            If inputs.Count <> entry.InputCount Then
                Throw New InvalidOperationException(
                    $"JIT 缓存条目的输入数 {entry.InputCount} 与当前 {inputs.Count} 不一致")
            End If

            Dim outputs As JaxArray() = Interpreter.Execute(entry.Jaxpr, inputs.ToArray())

            Return TraceTree.Unflatten(outputs, entry.OutputDef)
        End Function

        Private Function InvokeAbstract(args As Object()) As Object
            Dim outerTracer As Tracer = Tracer.First(args)

            If outerTracer Is Nothing Then
                Throw New ArgumentException("内部错误：abstract JIT 路径需要 tracer")
            End If

            Dim session As TraceSession = TraceSession.Trace(_f, args, "jit")
            Dim outputVars(session.OutputTracers.Length - 1) As Var
            Dim outputAvals(outputVars.Length - 1) As Aval

            For i As Integer = 0 To outputVars.Length - 1
                outputVars(i) = session.OutputTracers(i).Var
                outputAvals(i) = outputVars(i).Aval
            Next

            Dim nested As Jaxpr = session.Finish("jit", outputVars)
            Dim outer As TraceContext = outerTracer.Context
            Dim outerVars As New List(Of Var)()

            For Each arg As Object In args
                Dim flat As TraceFlatten = TraceTree.Flatten(arg)

                For Each leaf As Object In flat.Leaves
                    Dim tracer As Tracer = TryCast(leaf, Tracer)

                    If tracer IsNot Nothing Then
                        Call outerVars.Add(tracer.Var)
                    Else
                        Call outerVars.Add(outer.Builder.AddLiteral(DirectCast(leaf, JaxArray)))
                    End If
                Next
            Next

            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("jaxpr", nested)
            Dim output As Var() = outer.Builder.AddEquation(
                "jit_call", outerVars.ToArray(), attrs, outputAvals)

            Dim outputTracers(output.Length - 1) As Tracer

            For i As Integer = 0 To outputTracers.Length - 1
                outputTracers(i) = New Tracer(outer, output(i))
            Next

            Return TraceTree.Unflatten(outputTracers, session.OutputFlat.TreeDef)
        End Function

        Private Shared Function SignatureOf(flatArgs As PyTreeFlatten()) As String
            Dim sb As New StringBuilder()
            Dim backend As String = JaxContext.Current.Backend.Name

            Call sb.Append(backend).Append("|")

            For Each arg As PyTreeFlatten In flatArgs
                Call sb.Append(arg.TreeDef.StructuralHash()).Append("#")

                For Each leaf As JaxArray In arg.Leaves
                    Call sb.Append(leaf.Aval.ToString()).Append(",")
                Next

                Call sb.Append(";")
            Next

            Return sb.ToString()
        End Function

        Private Class CompiledEntry
            Public Property Jaxpr As Jaxpr
            Public Property OutputDef As PyTreeDef
            Public Property InputCount As Integer
        End Class

    End Class

    Public Module JitTransform

        Public Function Compile(f As JaxFunction) As CompiledFunction
            If f Is Nothing Then Throw New ArgumentNullException(NameOf(f))

            Return New CompiledFunction(f)
        End Function

        Public Function Apply(f As JaxFunction) As JaxFunction
            Dim compiled As CompiledFunction = Compile(f)

            Return Function(args As Object()) compiled.Invoke(args)
        End Function

    End Module

End Namespace
