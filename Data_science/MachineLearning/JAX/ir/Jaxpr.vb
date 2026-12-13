' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ir/Jaxpr.vb
' /********************************************************************************/

Imports System.Text
Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.IR

    Public NotInheritable Class JaxprEqn

        Public Property Primitive As String
        Public Property Inputs As Var()
        Public Property Outputs As Var()
        Public Property Attrs As OpAttrs
        Public Property Nested As Jaxpr

        Public Overrides Function ToString() As String
            Return $"{Primitive}({String.Join(", ", Inputs.Select(Function(x) x.Id))}) " &
                $"-> ({String.Join(", ", Outputs.Select(Function(x) x.Id))})"
        End Function

    End Class

    ''' <summary>
    ''' 扁平 SSA IR。方程顺序即拓扑顺序。
    ''' </summary>
    Public NotInheritable Class Jaxpr

        Public Sub New(name As String, inVars As Var(), equations As JaxprEqn(), outVars As Var())
            Me.Name = name
            Me.InVars = inVars
            Me.Equations = equations
            Me.OutVars = outVars
        End Sub

        Public ReadOnly Property Name As String
        Public ReadOnly Property InVars As Var()
        Public ReadOnly Property Equations As JaxprEqn()
        Public ReadOnly Property OutVars As Var()

        Public Function StructuralHash() As String
            Dim sb As New StringBuilder()

            Call sb.Append(Name).Append("|in[")

            For Each v As Var In InVars
                Call sb.Append(v.Aval.ToString()).Append(",")
            Next

            Call sb.Append("]|")

            For Each eqn As JaxprEqn In Equations
                Call sb.Append(eqn.Primitive).Append("(")

                For Each v As Var In eqn.Inputs
                    Call sb.Append(v.Id).Append(",")
                Next

                Call sb.Append(")[")
                Call sb.Append(eqn.Attrs.ToString())
                Call sb.Append("]->(")

                For Each v As Var In eqn.Outputs
                    Call sb.Append(v.Aval.ToString()).Append(",")
                Next

                Call sb.Append(");")
            Next

            Call sb.Append("|out[")

            For Each v As Var In OutVars
                Call sb.Append(v.Id).Append(",")
            Next

            Call sb.Append("]")
            Return sb.ToString()
        End Function

        Public Overrides Function ToString() As String
            Return StructuralHash()
        End Function

    End Class

End Namespace
