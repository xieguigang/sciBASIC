' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/Vjp.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Transform

    Public NotInheritable Class VjpResult

        Friend Sub New(value As Object, vjp As Func(Of Object, Object))
            Me.Value = value
            Me.Vjp = vjp
        End Sub

        Public ReadOnly Property Value As Object
        Public ReadOnly Property Vjp As Func(Of Object, Object)

    End Class

    ''' <summary>
    ''' 向量-雅可比积：给定输出 cotangent，返回输入 cotangent。
    ''' </summary>
    Public Module VjpTransform

        Public Function Apply(f As JaxFunction, ParamArray argnums As Integer()) As JaxFunction
            If f Is Nothing Then Throw New ArgumentNullException(NameOf(f))

            Return Function(args As Object()) ApplyCore(f, args, argnums)
        End Function

        Private Function ApplyCore(f As JaxFunction, args As Object(), argnums As Integer()) As Object
            If Tracer.Any(args) Then
                Throw New NotSupportedException(
                    "首期 Vjp 只支持具体数组；嵌套 Vjp 可使用 Grad 或先显式 Vjp 再组合")
            End If

            Dim session As TraceSession = TraceSession.Trace(f, args, "vjp")
            Dim selected As Integer() = If(argnums Is Nothing OrElse argnums.Length = 0,
                                           Enumerable.Range(0, session.ArgFlatten.Length).ToArray(),
                                           argnums.OrderBy(Function(x) x).ToArray())

            Dim outputCount As Integer = session.OutputTracers.Length
            Dim cotangentVars(outputCount - 1) As Var

            For i As Integer = 0 To outputCount - 1
                cotangentVars(i) = session.Builder.NewInput(session.OutputTracers(i).Aval)
            Next

            Dim cotangents As New Dictionary(Of Integer, Tracer)()
            Dim contributions As New Dictionary(Of Integer, Tracer)()

            For i As Integer = 0 To outputCount - 1
                cotangents(session.OutputTracers(i).Var.Id) =
                    New Tracer(session.Context, cotangentVars(i))
            Next

            For i As Integer = session.Builder.EquationCount - 1 To 0 Step -1
                Dim eqn As JaxprEqn = session.Builder.EquationAt(i)
                Dim outputGrads(eqn.Outputs.Length - 1) As Tracer
                Dim hasGradient As Boolean = False

                For j As Integer = 0 To eqn.Outputs.Length - 1
                    Dim grad As Tracer = Nothing

                    If cotangents.TryGetValue(eqn.Outputs(j).Id, grad) Then
                        outputGrads(j) = grad
                        hasGradient = True
                    End If
                Next

                If Not hasGradient Then Continue For

                For j As Integer = 0 To outputGrads.Length - 1
                    If outputGrads(j) Is Nothing Then
                        Dim aval As Aval = eqn.Outputs(j).Aval
                        outputGrads(j) = New Tracer(session.Context,
                            session.Builder.AddLiteral(JaxArray.Zeros(aval.Shape, aval.DType)))
                    End If
                Next

                Call VjpRules.Propagate(eqn, session, outputGrads, contributions)

                For j As Integer = 0 To eqn.Outputs.Length - 1
                    cotangents.Remove(eqn.Outputs(j).Id)
                Next

                For j As Integer = 0 To eqn.Inputs.Length - 1
                    Dim accumulated As Tracer = Nothing

                    If contributions.TryGetValue(eqn.Inputs(j).Id, accumulated) Then
                        cotangents(eqn.Inputs(j).Id) = accumulated
                    End If
                Next
            Next

            Dim selectedVars As New List(Of Var)()
            Dim cursor As Integer = 0

            For argIndex As Integer = 0 To session.ArgFlatten.Length - 1
                Dim flat As TraceFlatten = session.ArgFlatten(argIndex)

                For leafIndex As Integer = 0 To flat.Leaves.Length - 1
                    If selected.Contains(argIndex) Then
                        Call selectedVars.Add(session.InputVars(cursor))
                    End If

                    cursor += 1
                Next
            Next

            Dim gradientVars(selectedVars.Count - 1) As Var

            For i As Integer = 0 To gradientVars.Length - 1
                Dim inputVar As Var = selectedVars(i)
                Dim gradient As Tracer = Nothing

                If contributions.TryGetValue(inputVar.Id, gradient) Then
                    gradientVars(i) = gradient.Var
                Else
                    gradientVars(i) = session.Builder.AddLiteral(
                        JaxArray.Zeros(inputVar.Aval.Shape, inputVar.Aval.DType))
                End If
            Next

            Dim outVars(outputCount + gradientVars.Length - 1) As Var

            For i As Integer = 0 To outputCount - 1
                outVars(i) = session.OutputTracers(i).Var
            Next

            Call System.Array.Copy(gradientVars, 0, outVars, outputCount, gradientVars.Length)

            Dim jaxpr As Jaxpr = session.Finish("vjp", outVars)
            Dim primals As JaxArray() = ConcreteInputs(session)

            Dim zeroCotangents(outputCount - 1) As JaxArray

            For i As Integer = 0 To outputCount - 1
                Dim aval As Aval = session.OutputTracers(i).Aval
                zeroCotangents(i) = JaxArray.Zeros(aval.Shape, aval.DType)
            Next

            Dim forwardOutputs As JaxArray() = Interpreter.Execute(jaxpr, Concat(primals, zeroCotangents))
            Dim valueLeaves(outputCount - 1) As JaxArray

            For i As Integer = 0 To outputCount - 1
                valueLeaves(i) = forwardOutputs(i)
            Next

            Dim value As Object = TraceTree.Unflatten(valueLeaves, session.OutputFlat.TreeDef)

            Dim vjpFunction As Func(Of Object, Object) =
                Function(cotangent As Object)
                    Dim cotangentFlat As PyTreeFlatten = PyTree.Flatten(cotangent)

                    If cotangentFlat.Leaves.Length <> outputCount Then
                        Throw New ArgumentException(
                            $"cotangent 叶子数 {cotangentFlat.Leaves.Length} 与输出叶子数 {outputCount} 不一致")
                    End If

                    Dim outputs As JaxArray() = Interpreter.Execute(
                        jaxpr, Concat(primals, cotangentFlat.Leaves))
                    Dim gradientLeaves(gradientVars.Length - 1) As JaxArray

                    For i As Integer = 0 To gradientLeaves.Length - 1
                        gradientLeaves(i) = outputs(outputCount + i)
                    Next

                    Return BuildResult(session, selected, gradientLeaves)
                End Function

            Return New VjpResult(value, vjpFunction)
        End Function

        Private Function BuildResult(session As TraceSession, argnums As Integer(),
                                     values As JaxArray()) As Object
            Dim cursor As Integer = 0
            Dim selected(argnums.Length - 1) As Object

            For k As Integer = 0 To argnums.Length - 1
                Dim flat As TraceFlatten = session.ArgFlatten(argnums(k))
                Dim leaves(flat.Leaves.Length - 1) As Object

                For i As Integer = 0 To leaves.Length - 1
                    leaves(i) = values(cursor)
                    cursor += 1
                Next

                selected(k) = TraceTree.Unflatten(leaves, flat.TreeDef)
            Next

            If selected.Length = 1 Then
                Return selected(0)
            End If

            Return selected
        End Function

        Private Function ConcreteInputs(session As TraceSession) As JaxArray()
            Dim result(session.InputLeaves.Length - 1) As JaxArray

            For i As Integer = 0 To result.Length - 1
                result(i) = DirectCast(session.InputLeaves(i), JaxArray)
            Next

            Return result
        End Function

        Private Function Concat(a As JaxArray(), b As JaxArray()) As JaxArray()
            Dim result(a.Length + b.Length - 1) As JaxArray

            Call System.Array.Copy(a, 0, result, 0, a.Length)
            Call System.Array.Copy(b, 0, result, a.Length, b.Length)

            Return result
        End Function

    End Module

End Namespace
