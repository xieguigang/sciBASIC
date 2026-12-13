' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/Jvp.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Transform

    Public NotInheritable Class JvpResult

        Friend Sub New(value As Object, tangents As Object)
            Me.Value = value
            Me.Tangents = tangents
        End Sub

        Public ReadOnly Property Value As Object
        Public ReadOnly Property Tangents As Object

    End Class

    ''' <summary>
    ''' 正向模式 Jacobian-vector product。
    ''' </summary>
    Public Module JvpTransform

        Public Function Apply(f As JaxFunction, primals As Object(), tangents As Object()) As JvpResult
            If f Is Nothing Then Throw New ArgumentNullException(NameOf(f))
            If Tracer.Any(primals) Then
                Throw New NotSupportedException("首期 Jvp 只支持具体数组输入")
            End If

            Dim session As TraceSession = TraceSession.Trace(f, primals, "jvp")
            Dim tangentFlat As PyTreeFlatten = If(
                tangents Is Nothing, Nothing, PyTree.Flatten(tangents))
            Dim tangentLeaves As JaxArray()

            If tangentFlat Is Nothing Then
                tangentLeaves = New JaxArray(session.InputLeaves.Length - 1) {}

                For i As Integer = 0 To tangentLeaves.Length - 1
                    Dim aval As Aval = DirectCast(session.InputLeaves(i), JaxArray).Aval
                    tangentLeaves(i) = JaxArray.Zeros(aval.Shape, aval.DType)
                Next
            Else
                tangentLeaves = tangentFlat.Leaves

                If tangentLeaves.Length <> session.InputVars.Length Then
                    Throw New ArgumentException(
                        $"tangents 叶子数 {tangentLeaves.Length} 与 primals 叶子数 {session.InputVars.Length} 不一致")
                End If
            End If

            Dim tangentVars(tangentLeaves.Length - 1) As Var
            Dim tangentMap As New Dictionary(Of Integer, Tracer)()

            For i As Integer = 0 To tangentVars.Length - 1
                tangentVars(i) = session.Builder.NewInput(session.InputVars(i).Aval)
                tangentMap(session.InputVars(i).Id) = New Tracer(session.Context, tangentVars(i))
            Next

            Dim originalCount As Integer = session.Builder.EquationCount

            For i As Integer = 0 To originalCount - 1
                Call JvpRules.Propagate(session.Builder.EquationAt(i), session, tangentMap)
            Next

            Dim outputCount As Integer = session.OutputTracers.Length
            Dim tangentOutputs(outputCount - 1) As Var

            For i As Integer = 0 To outputCount - 1
                Dim output As Tracer = session.OutputTracers(i)
                Dim tangent As Tracer = Nothing

                If Not tangentMap.TryGetValue(output.Var.Id, tangent) Then
                    tangent = New Tracer(session.Context,
                        session.Builder.AddLiteral(JaxArray.Zeros(output.Aval.Shape, output.Aval.DType)))
                End If

                tangentOutputs(i) = tangent.Var
            Next

            Dim outVars(outputCount + tangentOutputs.Length - 1) As Var

            For i As Integer = 0 To outputCount - 1
                outVars(i) = session.OutputTracers(i).Var
                outVars(outputCount + i) = tangentOutputs(i)
            Next

            Dim jaxpr As Jaxpr = session.Finish("jvp", outVars)
            Dim primalsConcrete As JaxArray() = ConcreteInputs(session)
            Dim outputs As JaxArray() = Interpreter.Execute(jaxpr, Concat(primalsConcrete, tangentLeaves))

            Dim values(outputCount - 1) As JaxArray
            Dim tangentValues(outputCount - 1) As JaxArray

            For i As Integer = 0 To outputCount - 1
                values(i) = outputs(i)
                tangentValues(i) = outputs(outputCount + i)
            Next

            Return New JvpResult(
                TraceTree.Unflatten(values, session.OutputFlat.TreeDef),
                TraceTree.Unflatten(tangentValues, session.OutputFlat.TreeDef))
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
