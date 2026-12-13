' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/VjpRules.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Transform

    ''' <summary>
    ''' 核心算子的反向规则。规则在同一个 jaxpr builder 中追加反向方程。
    ''' </summary>
    Public Module VjpRules

        Public Sub Propagate(eqn As JaxprEqn, session As TraceSession,
                             outputGrads As Tracer(), contributions As Dictionary(Of Integer, Tracer))
            Dim name As String = eqn.Primitive.ToLowerInvariant()

            Select Case name
                Case "literal", "stop_gradient", "heaviside"
                    Return
                Case "add", "subtract"
                    Dim x As Var = eqn.Inputs(0)
                    Dim y As Var = eqn.Inputs(1)
                    Dim g As Tracer = outputGrads(0)

                    Call Accumulate(contributions, x,                                     Tr(Ops.ReduceToShape(g, x.Aval.Shape)))
                    Dim gy As Tracer = Tr(Ops.ReduceToShape(g, y.Aval.Shape))

                    If name = "subtract" Then
                        gy = Tr(Ops.Negate(gy))
                    End If

                    Call Accumulate(contributions, y, gy)
                Case "multiply"
                    Dim x As Var = eqn.Inputs(0)
                    Dim y As Var = eqn.Inputs(1)
                    Dim g As Tracer = outputGrads(0)

                    Call Accumulate(contributions, x,
                                    Tr(Ops.ReduceToShape(Tr(Ops.Multiply(g, session.TracerOf(y))), x.Aval.Shape)))
                    Call Accumulate(contributions, y,
                                    Tr(Ops.ReduceToShape(Tr(Ops.Multiply(g, session.TracerOf(x))), y.Aval.Shape)))
                Case "divide"
                    Dim x As Var = eqn.Inputs(0)
                    Dim y As Var = eqn.Inputs(1)
                    Dim g As Tracer = outputGrads(0)

                    Call Accumulate(contributions, x,
                                    Tr(Ops.ReduceToShape(Tr(Ops.Divide(g, session.TracerOf(y))), x.Aval.Shape)))

                    Dim neg As Tracer = Tr(Ops.Negate(Tr(Ops.Divide(
                        Tr(Ops.Multiply(g, session.TracerOf(x))),
                        Tr(Ops.Multiply(session.TracerOf(y), session.TracerOf(y)))))))

                    Call Accumulate(contributions, y, Tr(Ops.ReduceToShape(neg, y.Aval.Shape)))
                Case "negate"
                    Call Accumulate(contributions, eqn.Inputs(0), Tr(Ops.Negate(outputGrads(0))))
                Case "exp"
                    Call Accumulate(contributions, eqn.Inputs(0),
                                    Tr(Ops.Multiply(outputGrads(0), session.TracerOf(eqn.Outputs(0)))))
                Case "log"
                    Call Accumulate(contributions, eqn.Inputs(0),
                                    Tr(Ops.Divide(outputGrads(0), session.TracerOf(eqn.Inputs(0)))))
                Case "sqrt"
                    Dim twoY As Tracer = Tr(Ops.Multiply(
                        session.TracerOf(eqn.Outputs(0)), Ops.Scalar(2.0, eqn.Outputs(0).Aval.DType)))

                    Call Accumulate(contributions, eqn.Inputs(0), Tr(Ops.Divide(outputGrads(0), twoY)))
                Case "abs"
                    Dim x As Tracer = session.TracerOf(eqn.Inputs(0))
                    Dim sign As Tracer = Tr(Ops.Subtract(
                        Tr(Ops.Heaviside(x)),
                        Tr(Ops.Heaviside(Tr(Ops.Negate(x))))))

                    Call Accumulate(contributions, eqn.Inputs(0), Tr(Ops.Multiply(outputGrads(0), sign)))
                Case "relu"
                    Call Accumulate(contributions, eqn.Inputs(0),
                                    Tr(Ops.Multiply(outputGrads(0), Tr(Ops.Heaviside(session.TracerOf(eqn.Inputs(0)))))))
                Case "tanh"
                    Dim y As Tracer = session.TracerOf(eqn.Outputs(0))
                    Dim slope As Tracer = Tr(Ops.Subtract(
                        Ops.Scalar(1.0, eqn.Outputs(0).Aval.DType),
                        Tr(Ops.Multiply(y, y))))

                    Call Accumulate(contributions, eqn.Inputs(0), Tr(Ops.Multiply(outputGrads(0), slope)))
                Case "sigmoid"
                    Dim y As Tracer = session.TracerOf(eqn.Outputs(0))
                    Dim slope As Tracer = Tr(Ops.Multiply(
                        y,
                        Tr(Ops.Subtract(Ops.Scalar(1.0, eqn.Outputs(0).Aval.DType), y))))

                    Call Accumulate(contributions, eqn.Inputs(0), Tr(Ops.Multiply(outputGrads(0), slope)))
                Case "power"
                    Dim exponent As Double = eqn.Attrs.GetDouble("exponent")
                    Dim x As Tracer = session.TracerOf(eqn.Inputs(0))
                    Dim slope As Tracer = Tr(Ops.Multiply(
                        Tr(Ops.Power(x, exponent - 1.0)),
                        Ops.Scalar(exponent, eqn.Inputs(0).Aval.DType)))

                    Call Accumulate(contributions, eqn.Inputs(0), Tr(Ops.Multiply(outputGrads(0), slope)))
                Case "matmul"
                    Dim a As Var = eqn.Inputs(0)
                    Dim b As Var = eqn.Inputs(1)
                    Dim g As Tracer = outputGrads(0)

                    Call Accumulate(contributions, a,
                                    Tr(Ops.MatMul(g, Tr(Ops.Transpose(session.TracerOf(b))))))
                    Call Accumulate(contributions, b,
                                    Tr(Ops.MatMul(Tr(Ops.Transpose(session.TracerOf(a))), g)))
                Case "transpose"
                    Call Accumulate(contributions, eqn.Inputs(0), Tr(Ops.Transpose(outputGrads(0))))
                Case "reshape"
                    Call Accumulate(contributions, eqn.Inputs(0),
                                    Tr(Ops.Reshape(outputGrads(0), eqn.Inputs(0).Aval.Shape)))
                Case "broadcast_in_dim"
                    Call Accumulate(contributions, eqn.Inputs(0),
                                    Tr(Ops.ReduceToShape(outputGrads(0), eqn.Inputs(0).Aval.Shape)))
                Case "sum_to_shape"
                    Call Accumulate(contributions, eqn.Inputs(0),
                                    Tr(Ops.BroadcastInDim(outputGrads(0), eqn.Inputs(0).Aval.Shape)))
                Case "reduce_sum", "reduce_mean"
                    Call AccumulateReduction(eqn, session, outputGrads(0), contributions, name)
                Case "softmax"
                    Call AccumulateSoftmax(eqn, session, outputGrads(0), contributions)
                Case "log_softmax"
                    Call AccumulateLogSoftmax(eqn, session, outputGrads(0), contributions)
                Case "convert_element_type"
                    Dim casted As Tracer = Tr(Ops.ConvertElementType(
                        outputGrads(0), eqn.Inputs(0).Aval.DType))

                    Call Accumulate(contributions, eqn.Inputs(0), casted)
                Case Else
                    Throw New NotSupportedException($"算子 '{eqn.Primitive}' 没有 VJP 规则")
            End Select
        End Sub

        Private Sub AccumulateReduction(eqn As JaxprEqn, session As TraceSession,
                                        g As Tracer, contributions As Dictionary(Of Integer, Tracer),
                                        op As String)
            Dim input As Var = eqn.Inputs(0)
            Dim axis As Integer? = eqn.Attrs.GetNullableInt("axis")
            Dim keepdims As Boolean = eqn.Attrs.GetBoolean("keepdims")
            Dim expanded As Tracer

            If Not axis.HasValue Then
                expanded = Tr(Ops.BroadcastInDim(g, input.Aval.Shape))
            Else
                Dim keepShape As Integer() = Ops.ReducedShape(input.Aval.Shape, axis, keepdims:=True)
                expanded = Tr(Ops.BroadcastInDim(Tr(Ops.Reshape(g, keepShape)), input.Aval.Shape))
            End If

            If op = "reduce_mean" Then
                Dim count As Double = If(axis.HasValue, input.Aval.Shape(axis.Value), input.Aval.Length)
                expanded = Tr(Ops.Multiply(expanded, Ops.Scalar(1.0 / count, input.Aval.DType)))
            End If

            Call Accumulate(contributions, input, expanded)
        End Sub

        Private Sub AccumulateSoftmax(eqn As JaxprEqn, session As TraceSession,
                                      g As Tracer, contributions As Dictionary(Of Integer, Tracer))
            Dim x As Var = eqn.Inputs(0)
            Dim y As Tracer = session.TracerOf(eqn.Outputs(0))
            Dim axis As Integer = eqn.Attrs.GetInt("axis")
            Dim weighted As Tracer = Tr(Ops.Multiply(g, y))
            Dim total As Tracer = Tr(Ops.ReduceSum(weighted, axis, keepdims:=True))
            Dim shifted As Tracer = Tr(Ops.Subtract(g, total))
            Dim dx As Tracer = Tr(Ops.Multiply(y, shifted))

            Call Accumulate(contributions, x, dx)
        End Sub

        Private Sub AccumulateLogSoftmax(eqn As JaxprEqn, session As TraceSession,
                                         g As Tracer, contributions As Dictionary(Of Integer, Tracer))
            Dim x As Var = eqn.Inputs(0)
            Dim y As Tracer = session.TracerOf(eqn.Outputs(0))
            Dim axis As Integer = eqn.Attrs.GetInt("axis")
            Dim total As Tracer = Tr(Ops.ReduceSum(g, axis, keepdims:=True))
            Dim spread As Tracer = Tr(Ops.Multiply(Tr(Ops.Exp(y)), total))
            Dim dx As Tracer = Tr(Ops.Subtract(g, spread))

            Call Accumulate(contributions, x, dx)
        End Sub

        Private Function Tr(value As Object) As Tracer
            Dim tracer As Tracer = TryCast(value, Tracer)

            If tracer Is Nothing Then
                Throw New InvalidOperationException("VJP 规则期望 tracer 输出")
            End If

            Return tracer
        End Function

        Private Sub Accumulate(contributions As Dictionary(Of Integer, Tracer),
                               value As Var, gradient As Tracer)
            If gradient Is Nothing Then Return

            Dim existing As Tracer = Nothing

            If contributions.TryGetValue(value.Id, existing) Then
                contributions(value.Id) = Tr(Ops.Add(existing, gradient))
            Else
                contributions(value.Id) = gradient
            End If
        End Sub

    End Module

End Namespace
