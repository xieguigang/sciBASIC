' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/JvpRules.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Transform

    ''' <summary>
    ''' 核心算子的正向模式规则。
    ''' </summary>
    Public Module JvpRules

        Public Sub Propagate(eqn As JaxprEqn, session As TraceSession,
                             tangents As Dictionary(Of Integer, Tracer))
            Dim name As String = eqn.Primitive.ToLowerInvariant()

            Select Case name
                Case "literal"
                    Return
                Case "add", "subtract"
                    Dim tA As Tracer = TangentOrZero(eqn.Inputs(0), session, tangents)
                    Dim tB As Tracer = TangentOrZero(eqn.Inputs(1), session, tangents)
                    Dim result As Tracer = If(name = "add", Tr(Ops.Add(tA, tB)), Tr(Ops.Subtract(tA, tB)))
                    tangents(eqn.Outputs(0).Id) = result
                Case "multiply"
                    Dim a As Tracer = session.TracerOf(eqn.Inputs(0))
                    Dim b As Tracer = session.TracerOf(eqn.Inputs(1))
                    Dim tA As Tracer = TangentOrZero(eqn.Inputs(0), session, tangents)
                    Dim tB As Tracer = TangentOrZero(eqn.Inputs(1), session, tangents)
                    Dim left As Tracer = Tr(Ops.Multiply(tA, b))
                    Dim right As Tracer = Tr(Ops.Multiply(a, tB))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Add(left, right))
                Case "divide"
                    Dim a As Tracer = session.TracerOf(eqn.Inputs(0))
                    Dim b As Tracer = session.TracerOf(eqn.Inputs(1))
                    Dim tA As Tracer = TangentOrZero(eqn.Inputs(0), session, tangents)
                    Dim tB As Tracer = TangentOrZero(eqn.Inputs(1), session, tangents)
                    Dim numerator As Tracer = Tr(Ops.Subtract(Tr(Ops.Multiply(tA, b)), Tr(Ops.Multiply(a, tB))))
                    Dim denominator As Tracer = Tr(Ops.Multiply(b, b))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Divide(numerator, denominator))
                Case "negate"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Negate(
                        TangentOrZero(eqn.Inputs(0), session, tangents)))
                Case "exp"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Multiply(
                        TangentOrZero(eqn.Inputs(0), session, tangents),
                        session.TracerOf(eqn.Outputs(0))))
                Case "log"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Divide(
                        TangentOrZero(eqn.Inputs(0), session, tangents),
                        session.TracerOf(eqn.Inputs(0))))
                Case "sqrt"
                    Dim twoY As Tracer = Tr(Ops.Multiply(
                        session.TracerOf(eqn.Outputs(0)),
                        Ops.Scalar(2.0, eqn.Outputs(0).Aval.DType)))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Divide(
                        TangentOrZero(eqn.Inputs(0), session, tangents), twoY))
                Case "abs"
                    Dim x As Tracer = session.TracerOf(eqn.Inputs(0))
                    Dim sign As Tracer = Tr(Ops.Subtract(
                        Tr(Ops.Heaviside(x)),
                        Tr(Ops.Heaviside(Tr(Ops.Negate(x))))))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Multiply(
                        TangentOrZero(eqn.Inputs(0), session, tangents), sign))
                Case "relu"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Multiply(
                        TangentOrZero(eqn.Inputs(0), session, tangents),
                        Tr(Ops.Heaviside(session.TracerOf(eqn.Inputs(0))))))
                Case "tanh"
                    Dim y As Tracer = session.TracerOf(eqn.Outputs(0))
                    Dim slope As Tracer = Tr(Ops.Subtract(
                        Ops.Scalar(1.0, eqn.Outputs(0).Aval.DType),
                        Tr(Ops.Multiply(y, y))))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Multiply(
                        TangentOrZero(eqn.Inputs(0), session, tangents), slope))
                Case "sigmoid"
                    Dim y As Tracer = session.TracerOf(eqn.Outputs(0))
                    Dim slope As Tracer = Tr(Ops.Multiply(
                        y, Tr(Ops.Subtract(Ops.Scalar(1.0, eqn.Outputs(0).Aval.DType), y))))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Multiply(
                        TangentOrZero(eqn.Inputs(0), session, tangents), slope))
                Case "power"
                    Dim exponent As Double = eqn.Attrs.GetDouble("exponent")
                    Dim x As Tracer = session.TracerOf(eqn.Inputs(0))
                    Dim slope As Tracer = Tr(Ops.Multiply(
                        Tr(Ops.Power(x, exponent - 1.0)),
                        Ops.Scalar(exponent, eqn.Inputs(0).Aval.DType)))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Multiply(
                        TangentOrZero(eqn.Inputs(0), session, tangents), slope))
                Case "matmul"
                    Dim a As Tracer = session.TracerOf(eqn.Inputs(0))
                    Dim b As Tracer = session.TracerOf(eqn.Inputs(1))
                    Dim tA As Tracer = TangentOrZero(eqn.Inputs(0), session, tangents)
                    Dim tB As Tracer = TangentOrZero(eqn.Inputs(1), session, tangents)
                    Dim left As Tracer = Tr(Ops.MatMul(tA, b))
                    Dim right As Tracer = Tr(Ops.MatMul(a, tB))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Add(left, right))
                Case "transpose"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Transpose(
                        TangentOrZero(eqn.Inputs(0), session, tangents)))
                Case "reshape"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Reshape(
                        TangentOrZero(eqn.Inputs(0), session, tangents),
                        eqn.Outputs(0).Aval.Shape))
                Case "broadcast_in_dim"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.BroadcastInDim(
                        TangentOrZero(eqn.Inputs(0), session, tangents),
                        eqn.Outputs(0).Aval.Shape))
                Case "sum_to_shape"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.ReduceToShape(
                        TangentOrZero(eqn.Inputs(0), session, tangents),
                        eqn.Outputs(0).Aval.Shape))
                Case "reduce_sum", "reduce_mean"
                    Dim axis As Integer? = eqn.Attrs.GetNullableInt("axis")
                    Dim keepdims As Boolean = eqn.Attrs.GetBoolean("keepdims")
                    Dim t As Tracer = TangentOrZero(eqn.Inputs(0), session, tangents)
                    tangents(eqn.Outputs(0).Id) = If(
                        name = "reduce_sum",
                        Tr(Ops.ReduceSum(t, axis, keepdims)),
                        Tr(Ops.ReduceMean(t, axis, keepdims)))
                Case "softmax"
                    Dim y As Tracer = session.TracerOf(eqn.Outputs(0))
                    Dim t As Tracer = TangentOrZero(eqn.Inputs(0), session, tangents)
                    Dim axis As Integer = eqn.Attrs.GetInt("axis")
                    Dim weighted As Tracer = Tr(Ops.Multiply(t, y))
                    Dim total As Tracer = Tr(Ops.ReduceSum(weighted, axis, keepdims:=True))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Multiply(y, Tr(Ops.Subtract(t, total))))
                Case "log_softmax"
                    Dim y As Tracer = session.TracerOf(eqn.Outputs(0))
                    Dim t As Tracer = TangentOrZero(eqn.Inputs(0), session, tangents)
                    Dim axis As Integer = eqn.Attrs.GetInt("axis")
                    Dim total As Tracer = Tr(Ops.ReduceSum(t, axis, keepdims:=True))
                    Dim spread As Tracer = Tr(Ops.Multiply(Tr(Ops.Exp(y)), total))
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.Subtract(t, spread))
                Case "convert_element_type"
                    tangents(eqn.Outputs(0).Id) = Tr(Ops.ConvertElementType(
                        TangentOrZero(eqn.Inputs(0), session, tangents),
                        eqn.Outputs(0).Aval.DType))
                Case "stop_gradient"
                    tangents(eqn.Outputs(0).Id) = ZeroLike(eqn.Outputs(0).Aval, session)
                Case Else
                    Throw New NotSupportedException($"算子 '{eqn.Primitive}' 没有 JVP 规则")
            End Select
        End Sub

        Private Function TangentOrZero(value As Var, session As TraceSession,
                                       tangents As Dictionary(Of Integer, Tracer)) As Tracer
            Dim result As Tracer = Nothing

            If tangents.TryGetValue(value.Id, result) Then
                Return result
            End If

            Return ZeroLike(value.Aval, session)
        End Function

        Private Function ZeroLike(aval As Aval, session As TraceSession) As Tracer
            Dim literal As Var = session.Builder.AddLiteral(
                JaxArray.Zeros(aval.Shape, aval.DType))

            Return New Tracer(session.Context, literal)
        End Function

        Private Function Tr(value As Object) As Tracer
            Dim tracer As Tracer = TryCast(value, Tracer)

            If tracer Is Nothing Then
                Throw New InvalidOperationException("JVP 规则期望 tracer 输出")
            End If

            Return tracer
        End Function

    End Module

End Namespace
