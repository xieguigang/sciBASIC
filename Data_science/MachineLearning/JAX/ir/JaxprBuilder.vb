' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ir/JaxprBuilder.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.IR

    ''' <summary>
    ''' 单层 trace 的 SSA 构建器。
    ''' </summary>
    Public NotInheritable Class JaxprBuilder

        Private ReadOnly _vars As New Dictionary(Of Integer, Aval)()
        Private ReadOnly _equations As New List(Of JaxprEqn)()
        Private ReadOnly _inVars As New List(Of Var)()
        Private _nextId As Integer

        Public ReadOnly Property EquationCount As Integer
            Get
                Return _equations.Count
            End Get
        End Property

        Public Function EquationAt(index As Integer) As JaxprEqn
            Return _equations(index)
        End Function

        Public Function NewInput(aval As Aval) As Var
            Dim v As Var = NewValue(aval)
            Call _inVars.Add(v)
            Return v
        End Function

        Public Function NewValue(aval As Aval) As Var
            Dim id As Integer = _nextId
            _nextId += 1
            _vars(id) = aval
            Return New Var(id, aval)
        End Function

        Public Function AddEquation(primitive As String, inputs As Var(),
                                    attrs As OpAttrs, outputAvals As Aval()) As Var()
            If outputAvals Is Nothing OrElse outputAvals.Length = 0 Then
                Throw New ArgumentException("方程至少要有一个输出", NameOf(outputAvals))
            End If

            Dim outputs(outputAvals.Length - 1) As Var

            For i As Integer = 0 To outputs.Length - 1
                outputs(i) = NewValue(outputAvals(i))
            Next

            Call _equations.Add(New JaxprEqn With {
                .Primitive = primitive,
                .Inputs = If(inputs, New Var() {}),
                .Outputs = outputs,
                .Attrs = If(attrs, New OpAttrs())
            })

            Return outputs
        End Function

        Public Function AddLiteral(value As JaxArray) As Var
            Dim output As Var = NewValue(value.Aval)
            Dim attrs As New OpAttrs()
            attrs = attrs.WithValue("value", value)

            Call _equations.Add(New JaxprEqn With {
                .Primitive = "literal",
                .Inputs = New Var() {},
                .Outputs = New Var() {output},
                .Attrs = attrs
            })

            Return output
        End Function

        Public Function Finish(name As String, outVars As Var()) As Jaxpr
            Return New Jaxpr(name, _inVars.ToArray(), _equations.ToArray(), outVars)
        End Function

    End Class

End Namespace
