' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.TensorFlow.Keras
'  Keras/Json.vb
'
'  System.Text.Json.Nodes 的少量读写辅助，供各组件导出/恢复配置。
' /********************************************************************************/

Imports System.Globalization
Imports System.Text.Json.Nodes

Namespace Keras

    ''' <summary>配置 JSON 的读写辅助。</summary>
    Friend Module JsonHelper

        Friend Function GetNode(parent As JsonObject, key As String) As JsonNode
            If parent Is Nothing Then
                Return Nothing
            End If

            Dim node As JsonNode = Nothing

            If parent.TryGetPropertyValue(key, node) Then
                Return node
            End If

            Return Nothing
        End Function

        Friend Function GetDouble(parent As JsonObject, key As String,
                                  Optional fallback As Double = 0.0) As Double
            Dim node As JsonNode = GetNode(parent, key)

            If node Is Nothing Then
                Return fallback
            End If

            Dim value As Double

            If node.AsValue().TryGetValue(value) Then
                Return value
            End If

            Dim text As String = Nothing

            If node.AsValue().TryGetValue(text) AndAlso
               Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, value) Then
                Return value
            End If

            Return fallback
        End Function

        Friend Function GetInt(parent As JsonObject, key As String,
                               Optional fallback As Integer = 0) As Integer
            Dim node As JsonNode = GetNode(parent, key)

            If node Is Nothing Then
                Return fallback
            End If

            Dim value As Integer

            If node.AsValue().TryGetValue(value) Then
                Return value
            End If

            Return CInt(GetDouble(parent, key, fallback))
        End Function

        Friend Function GetBool(parent As JsonObject, key As String,
                                Optional fallback As Boolean = False) As Boolean
            Dim node As JsonNode = GetNode(parent, key)

            If node Is Nothing Then
                Return fallback
            End If

            Dim value As Boolean = False

            If node.AsValue().TryGetValue(value) Then
                Return value
            End If

            Dim text As String = Nothing

            If node.AsValue().TryGetValue(text) AndAlso Boolean.TryParse(text, value) Then
                Return value
            End If

            Return fallback
        End Function

        Friend Function GetString(parent As JsonObject, key As String,
                                  Optional fallback As String = Nothing) As String
            Dim node As JsonNode = GetNode(parent, key)

            If node Is Nothing Then
                Return fallback
            End If

            Dim value As String = Nothing

            If node.AsValue().TryGetValue(value) Then
                Return value
            End If

            Return node.ToJsonString().Trim(""""c)
        End Function

        Friend Function GetShape(parent As JsonObject, key As String) As Integer()
            Dim node As JsonNode = GetNode(parent, key)

            If node Is Nothing Then
                Return Nothing
            End If

            Dim array As JsonArray = node.AsArray()
            Dim result(array.Count - 1) As Integer

            For i As Integer = 0 To array.Count - 1
                result(i) = array(i).GetValue(Of Integer)()
            Next

            Return result
        End Function

        Friend Function GetDoubles(parent As JsonObject, key As String) As Double()
            Dim node As JsonNode = GetNode(parent, key)

            If node Is Nothing Then
                Return Nothing
            End If

            Dim array As JsonArray = node.AsArray()
            Dim result(array.Count - 1) As Double

            For i As Integer = 0 To array.Count - 1
                result(i) = array(i).GetValue(Of Double)()
            Next

            Return result
        End Function

        Friend Function GetStrings(parent As JsonObject, key As String) As String()
            Dim node As JsonNode = GetNode(parent, key)

            If node Is Nothing Then
                Return Nothing
            End If

            Dim array As JsonArray = node.AsArray()
            Dim result(array.Count - 1) As String

            For i As Integer = 0 To array.Count - 1
                result(i) = array(i).GetValue(Of String)()
            Next

            Return result
        End Function

        Friend Function GetObject(parent As JsonObject, key As String) As JsonObject
            Dim node As JsonNode = GetNode(parent, key)

            If node Is Nothing Then
                Return Nothing
            End If

            Return node.AsObject()
        End Function

        Friend Sub SetShape(parent As JsonObject, key As String, shape As Integer())
            If shape Is Nothing Then
                Return
            End If

            Dim array As New JsonArray()

            For Each value As Integer In shape
                array.Add(JsonValue.Create(value))
            Next

            parent(key) = array
        End Sub

        Friend Sub SetDoubles(parent As JsonObject, key As String, values As Double())
            If values Is Nothing Then
                Return
            End If

            Dim array As New JsonArray()

            For Each value As Double In values
                array.Add(JsonValue.Create(value))
            Next

            parent(key) = array
        End Sub

        Friend Sub SetStrings(parent As JsonObject, key As String, values As String())
            If values Is Nothing Then
                Return
            End If

            Dim array As New JsonArray()

            For Each value As String In values
                array.Add(JsonValue.Create(value))
            Next

            parent(key) = array
        End Sub

    End Module

End Namespace
