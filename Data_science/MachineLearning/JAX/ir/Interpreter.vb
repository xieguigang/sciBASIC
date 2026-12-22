' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ir/Interpreter.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Backend
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.IR

    ''' <summary>
    ''' jaxpr 的朴素解释执行器。
    ''' </summary>
    Public Module Interpreter

        Public Function Execute(jaxpr As Jaxpr, inputs As JaxArray(),
                                Optional context As JaxContext = Nothing) As JaxArray()
            If jaxpr Is Nothing Then Throw New ArgumentNullException(NameOf(jaxpr))
            If inputs Is Nothing OrElse inputs.Length <> jaxpr.InVars.Length Then
                Throw New ArgumentException(
                    $"jaxpr 需要 {jaxpr.InVars.Length} 个输入，实际收到 {If(inputs Is Nothing, 0, inputs.Length)}",
                    NameOf(inputs))
            End If

            context = If(context, JaxContext.Current)

            Dim env As New Dictionary(Of Integer, JaxArray)()

            For i As Integer = 0 To inputs.Length - 1
                env(jaxpr.InVars(i).Id) = inputs(i)
            Next

            For Each eqn As JaxprEqn In jaxpr.Equations
                Dim result As JaxArray()

                If eqn.Primitive = "literal" Then
                    result = New JaxArray() {DirectCast(eqn.Attrs.GetValue("value"), JaxArray)}
                ElseIf eqn.Primitive = "call" OrElse eqn.Primitive = "grad_call" OrElse eqn.Primitive = "jit_call" Then
                    Dim nested As Jaxpr = eqn.Nested

                    If nested Is Nothing Then
                        nested = DirectCast(eqn.Attrs.GetValue("jaxpr"), Jaxpr)
                    End If

                    Dim args(eqn.Inputs.Length - 1) As JaxArray

                    For i As Integer = 0 To args.Length - 1
                        args(i) = env(eqn.Inputs(i).Id)
                    Next

                    result = Execute(nested, args, context)
                ElseIf eqn.Primitive = "vmap_call" Then
                    Dim nested As Jaxpr = DirectCast(eqn.Attrs.GetValue("jaxpr"), Jaxpr)
                    Dim batchSize As Integer = eqn.Attrs.GetInt("batchSize")
                    Dim mapped As Boolean() = DirectCast(eqn.Attrs.GetValue("mapped"), Boolean())
                    Dim vmapInputs(eqn.Inputs.Length - 1) As JaxArray

                    For i As Integer = 0 To vmapInputs.Length - 1
                        vmapInputs(i) = env(eqn.Inputs(i).Id)
                    Next

                    Dim slices(batchSize - 1)() As JaxArray

                    For item As Integer = 0 To batchSize - 1
                        Dim args(vmapInputs.Length - 1) As JaxArray

                        For j As Integer = 0 To args.Length - 1
                            args(j) = If(mapped(j), Ops.SliceLeading(vmapInputs(j), item), vmapInputs(j))
                        Next

                        slices(item) = Execute(nested, args, context)
                    Next

                    Dim vmapOutputs(nested.OutVars.Length - 1) As JaxArray

                    For outputIndex As Integer = 0 To vmapOutputs.Length - 1
                        Dim items(batchSize - 1) As JaxArray

                        For item As Integer = 0 To batchSize - 1
                            items(item) = slices(item)(outputIndex)
                        Next

                        vmapOutputs(outputIndex) = Ops.StackLeading(items)
                    Next

                    result = vmapOutputs
                Else
                    Dim args(eqn.Inputs.Length - 1) As JaxArray

                    For i As Integer = 0 To args.Length - 1
                        args(i) = env(eqn.Inputs(i).Id)
                    Next

                    Dim output As JaxArray = context.Backend.Execute(
                        eqn.Primitive, args, If(eqn.Attrs, New OpAttrs()), 0)

                    result = New JaxArray() {output}
                End If

                If result.Length <> eqn.Outputs.Length Then
                    Throw New InvalidOperationException(
                        $"算子 '{eqn.Primitive}' 返回 {result.Length} 个输出，IR 期望 {eqn.Outputs.Length}")
                End If

                For i As Integer = 0 To result.Length - 1
                    env(eqn.Outputs(i).Id) = result(i)
                Next
            Next

            Dim outputs(jaxpr.OutVars.Length - 1) As JaxArray

            For i As Integer = 0 To outputs.Length - 1
                outputs(i) = env(jaxpr.OutVars(i).Id)
            Next

            Return outputs
        End Function

    End Module

End Namespace
