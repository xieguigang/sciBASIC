' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ops/OpAttrs.vb
' /********************************************************************************/

Namespace Jax.Ops

    ''' <summary>
    ''' 算子的静态属性：axis、shape、reduction 等，不参与张量数据流。
    ''' </summary>
    Public NotInheritable Class OpAttrs

        Private ReadOnly _values As New Dictionary(Of String, Object)(StringComparer.OrdinalIgnoreCase)

        Public Sub New()
        End Sub

        Public Sub New(values As IDictionary(Of String, Object))
            For Each pair As KeyValuePair(Of String, Object) In values
                _values(pair.Key) = pair.Value
            Next
        End Sub

        Public ReadOnly Property Count As Integer
            Get
                Return _values.Count
            End Get
        End Property

        Public Function GetValue(name As String) As Object
            Dim value As Object = Nothing

            If _values.TryGetValue(name, value) Then
                Return value
            End If

            Return Nothing
        End Function

        Public Function GetInt(name As String, Optional fallback As Integer = 0) As Integer
            Dim value As Object = GetValue(name)

            If value Is Nothing Then Return fallback

            Return Convert.ToInt32(value)
        End Function

        Public Function GetNullableInt(name As String) As Integer?
            Dim value As Object = GetValue(name)

            If value Is Nothing Then Return Nothing

            Return Convert.ToInt32(value)
        End Function

        Public Function GetDouble(name As String, Optional fallback As Double = 0) As Double
            Dim value As Object = GetValue(name)

            If value Is Nothing Then Return fallback

            Return Convert.ToDouble(value)
        End Function

        Public Function GetBoolean(name As String, Optional fallback As Boolean = False) As Boolean
            Dim value As Object = GetValue(name)

            If value Is Nothing Then Return fallback

            Return Convert.ToBoolean(value)
        End Function

        Public Function GetString(name As String, Optional fallback As String = Nothing) As String
            Dim value As Object = GetValue(name)

            If value Is Nothing Then Return fallback

            Return Convert.ToString(value)
        End Function

        Public Function GetShape(name As String) As Integer()
            Dim value As Object = GetValue(name)

            If value Is Nothing Then Return Nothing

            Return DirectCast(value, Integer())
        End Function

        Public Function WithValue(name As String, value As Object) As OpAttrs
            Dim copy As New Dictionary(Of String, Object)(_values, StringComparer.OrdinalIgnoreCase)

            copy(name) = value

            Return New OpAttrs(copy)
        End Function

        Public Function Clone() As OpAttrs
            Return New OpAttrs(New Dictionary(Of String, Object)(_values, StringComparer.OrdinalIgnoreCase))
        End Function

        Public Overrides Function ToString() As String
            Return String.Join(", ", _values.Select(Function(x) $"{x.Key}={x.Value}"))
        End Function

    End Class

End Namespace
