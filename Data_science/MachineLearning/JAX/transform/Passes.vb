' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/Passes.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.IR

Namespace Jax.Transform

    Public Module Passes

        ''' <summary>
        ''' 删除对输出没有贡献的纯方程。仅用于无副作用的 jaxpr。
        ''' </summary>
        Public Function DeadCodeEliminate(jaxpr As Jaxpr) As Jaxpr
            Dim live As New HashSet(Of Integer)(jaxpr.OutVars.Select(Function(x) x.Id))
            Dim kept As New List(Of JaxprEqn)()

            For i As Integer = jaxpr.Equations.Length - 1 To 0 Step -1
                Dim eqn As JaxprEqn = jaxpr.Equations(i)
                Dim needed As Boolean = False

                For Each output As Var In eqn.Outputs
                    If live.Contains(output.Id) Then
                        needed = True
                        Exit For
                    End If
                Next

                If Not needed Then Continue For

                Call kept.Add(eqn)

                For Each input As Var In eqn.Inputs
                    Call live.Add(input.Id)
                Next
            Next

            kept.Reverse()

            Return New Jaxpr(jaxpr.Name, jaxpr.InVars, kept.ToArray(), jaxpr.OutVars)
        End Function

    End Module

End Namespace
