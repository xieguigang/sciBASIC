' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/Grad.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Transform

    Public NotInheritable Class GradResult

        Friend Sub New(value As Object)
            Me.Value = value
        End Sub

        Public ReadOnly Property Value As Object

    End Class

    ''' <summary>
    ''' 标量输出的反向模式梯度变换。
    ''' </summary>
    Public Module GradTransform

        Public Function Apply(f As JaxFunction, ParamArray argnums As Integer()) As JaxFunction
            If f Is Nothing Then Throw New ArgumentNullException(NameOf(f))

            Dim selected As Integer() = If(argnums Is Nothing OrElse argnums.Length = 0,
                                           New Integer() {0}, argnums.OrderBy(Function(x) x).ToArray())

            Return Function(args As Object()) ApplyCore(f, args, selected)
        End Function

        Private Function ApplyCore(f As JaxFunction, args As Object(), argnums As Integer()) As Object
            Dim outerTracer As Tracer = Tracer.First(args)

            If outerTracer IsNot Nothing Then
                Return ApplyAbstract(f, args, argnums, outerTracer.Context)
            End If

            Dim session As TraceSession = TraceSession.Trace(f, args, "grad")
            Dim built As GradBuild = BuildGradJaxpr(session, argnums)

            Dim concrete As JaxArray() = ConcreteInputs(session)
            Dim outputs As JaxArray() = Interpreter.Execute(built.Jaxpr, concrete)

            Return BuildResult(session, argnums, outputs)
        End Function

        Private Function ApplyAbstract(f As JaxFunction, args As Object(), argnums As Integer(),
                                       outer As TraceContext) As Object
            Dim session As TraceSession = TraceSession.Trace(f, args, "grad")
            Dim built As GradBuild = BuildGradJaxpr(session, argnums)

            Dim outerFlat As New List(Of Var)()

            For Each arg As Object In args
                Dim flat As TraceFlatten = TraceTree.Flatten(arg)

                For Each leaf As Object In flat.Leaves
                    Dim tracer As Tracer = TryCast(leaf, Tracer)

                    If tracer IsNot Nothing Then
                        If Not ReferenceEquals(tracer.Context, outer) Then
                            Throw New InvalidOperationException("grad 的输入 tracer 必须属于同一个外层 trace")
                        End If

                        Call outerFlat.Add(tracer.Var)
                    Else
                        Call outerFlat.Add(outer.Builder.AddLiteral(DirectCast(leaf, JaxArray)))
                    End If
                Next
            Next

            Dim outputAvals(built.OutputVars.Length - 1) As Aval

            For i As Integer = 0 To outputAvals.Length - 1
                outputAvals(i) = built.OutputVars(i).Aval
            Next

            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("jaxpr", built.Jaxpr)
            Dim outputVars As Var() = outer.Builder.AddEquation("grad_call", outerFlat.ToArray(),
                                                               attrs, outputAvals)

            Dim outputTracers(outputVars.Length - 1) As Tracer

            For i As Integer = 0 To outputVars.Length - 1
                outputTracers(i) = New Tracer(outer, outputVars(i))
            Next

            Return BuildResult(session, argnums, outputTracers)
        End Function

        Private Function BuildGradJaxpr(session As TraceSession, argnums As Integer()) As GradBuild
            If session.OutputTracers.Length <> 1 Then
                Throw New NotSupportedException("首期 Grad 只支持单输出函数")
            End If

            Dim output As Tracer = session.OutputTracers(0)

            If output.Aval.Length <> 1 Then
                Throw New ArgumentException(
                    $"Grad 要求标量输出，实际形状为 [{ShapeUtil.ShapeText(output.Aval.Shape)}]")
            End If

            Dim selected As New HashSet(Of Integer)(argnums)
            Dim outputVars As New List(Of Var)()
            Dim inputIndex As Integer = 0

            For argIndex As Integer = 0 To session.ArgFlatten.Length - 1
                Dim argFlat As TraceFlatten = session.ArgFlatten(argIndex)

                For leafIndex As Integer = 0 To argFlat.Leaves.Length - 1
                    If selected.Contains(argIndex) Then
                        Call outputVars.Add(session.InputVars(inputIndex))
                    End If

                    inputIndex += 1
                Next
            Next

            Dim seed As Var = session.Builder.AddLiteral(JaxArray.Scalar(1.0, output.Aval.DType))
            Dim cotangents As New Dictionary(Of Integer, Tracer)()
            cotangents(output.Var.Id) = New Tracer(session.Context, seed)

            Dim contributions As New Dictionary(Of Integer, Tracer)()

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
                        outputGrads(j) = New Tracer(session.Context,
                            session.Builder.AddLiteral(JaxArray.Zeros(eqn.Outputs(j).Aval.Shape,
                                                                      eqn.Outputs(j).Aval.DType)))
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

            Dim finalVars(outputVars.Count - 1) As Var

            For i As Integer = 0 To finalVars.Length - 1
                Dim value As Var = outputVars(i)
                Dim gradient As Tracer = Nothing

                If contributions.TryGetValue(value.Id, gradient) Then
                    finalVars(i) = gradient.Var
                Else
                    finalVars(i) = session.Builder.AddLiteral(
                        JaxArray.Zeros(value.Aval.Shape, value.Aval.DType))
                End If
            Next

            Dim jaxpr As Jaxpr = session.Finish("grad", finalVars)

            Return New GradBuild With {
                .Jaxpr = jaxpr,
                .OutputVars = finalVars
            }
        End Function

        Private Function ConcreteInputs(session As TraceSession) As JaxArray()
            Dim result(session.InputLeaves.Length - 1) As JaxArray

            For i As Integer = 0 To result.Length - 1
                Dim value As JaxArray = TryCast(session.InputLeaves(i), JaxArray)

                If value Is Nothing Then
                    Throw New InvalidOperationException(
                        "具体执行路径收到 tracer 输入；应通过 grad_call 在 IR 中执行")
                End If

                result(i) = value
            Next

            Return result
        End Function

        Private Function BuildResult(session As TraceSession, argnums As Integer(),
                                     values As Object()) As Object
            Dim cursor As Integer = 0
            Dim selected(argnums.Length - 1) As Object

            For k As Integer = 0 To argnums.Length - 1
                Dim argIndex As Integer = argnums(k)
                Dim flat As TraceFlatten = session.ArgFlatten(argIndex)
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

        Private Class GradBuild
            Public Property Jaxpr As Jaxpr
            Public Property OutputVars As Var()
        End Class

    End Module

End Namespace
