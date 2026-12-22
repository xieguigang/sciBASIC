Imports System.Collections.Generic
Imports System.Linq
Imports System.Text

Namespace Runtime

    ''' <summary>
    ''' Browser-style <c>Headers</c> collection. Names are case-insensitive and stored
    ''' lower-case; <c>get()</c> combines duplicate values with ", " while
    ''' <c>getSetCookie()</c> keeps each Set-Cookie value separate.
    ''' </summary>
    Public NotInheritable Class JsFetchHeaders

        Private ReadOnly pairs As New List(Of KeyValuePair(Of String, String))()

        Public Sub New(Optional init As Object = Nothing)
            If init IsNot Nothing AndAlso init IsNot JsRuntime.Undef Then
                Dim parsed = HttpCore.ParseHeaders(init)
                pairs.AddRange(parsed)
            End If
        End Sub

        Friend Sub New(source As IEnumerable(Of KeyValuePair(Of String, String)))
            If source IsNot Nothing Then
                For Each item In source
                    pairs.Add(New KeyValuePair(Of String, String)(item.Key.ToLowerInvariant(), item.Value))
                Next
            End If
        End Sub

        Friend Function ToPairs() As List(Of KeyValuePair(Of String, String))
            Return New List(Of KeyValuePair(Of String, String))(pairs)
        End Function

        Friend Function HeaderNames() As List(Of String)
            Dim names As New List(Of String)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each item In pairs
                If seen.Add(item.Key) Then names.Add(item.Key)
            Next
            Return names
        End Function

        Friend Function GetAll(name As String) As List(Of String)
            Return HttpCore.HeaderValues(pairs, name)
        End Function

        Friend Function Combined(name As String) As String
            Return HttpCore.HeaderValue(pairs, name)
        End Function

        Friend Function Has(name As String) As Boolean
            Return HttpCore.HasHeader(pairs, name)
        End Function

        Friend Sub SetValue(name As String, value As String)
            ' Validate before changing anything: an invalid name/value must not half-apply.
            HttpCore.AddHeader(New List(Of KeyValuePair(Of String, String))(), name, value)
            pairs.RemoveAll(Function(item) String.Equals(item.Key, name, StringComparison.OrdinalIgnoreCase))
            Dim added As New List(Of KeyValuePair(Of String, String))()
            HttpCore.AddHeader(added, name, value)
            pairs.Add(added(0))
        End Sub

        Friend Sub AppendValue(name As String, value As String)
            HttpCore.AddHeader(pairs, name, value)
        End Sub

        Friend Sub DeleteValue(name As String)
            pairs.RemoveAll(Function(item) String.Equals(item.Key, name, StringComparison.OrdinalIgnoreCase))
        End Sub

        Friend Function CombinedPairs() As List(Of KeyValuePair(Of String, String))
            Dim result As New List(Of KeyValuePair(Of String, String))()
            For Each name In HeaderNames()
                result.Add(New KeyValuePair(Of String, String)(name, Combined(name)))
            Next
            Return result
        End Function

        Public Function GetMember(name As String) As Object
            Select Case name
                Case "size"
                    Return CDbl(HeaderNames().Count)
                Case "get", "getAll", "getSetCookie", "has", "set", "append", "delete",
                     "forEach", "entries", "keys", "values", "toString"
                    Return New BuiltinMethod(Me, name)
                Case Else
                    Return JsRuntime.Undef
            End Select
        End Function

        Public Function Invoke(method As String, args As Object()) As Object
            Dim name = If(args.Length > 0, JsRuntime.JsStr(args(0)), "")
            Select Case method
                Case "get"
                    Return Combined(name)
                Case "getAll"
                    Dim list As New List(Of Object)()
                    For Each value In GetAll(name) : list.Add(value) : Next
                    Return list
                Case "getSetCookie"
                    Dim cookies As New List(Of Object)()
                    For Each value In GetAll("set-cookie") : cookies.Add(value) : Next
                    Return cookies
                Case "has"
                    Return Has(name)
                Case "set"
                    SetValue(name, If(args.Length > 1, JsRuntime.JsStr(args(1)), "undefined"))
                    Return JsRuntime.Undef
                Case "append"
                    AppendValue(name, If(args.Length > 1, JsRuntime.JsStr(args(1)), "undefined"))
                    Return JsRuntime.Undef
                Case "delete"
                    DeleteValue(name)
                    Return JsRuntime.Undef
                Case "forEach"
                    Dim callback = If(args.Length > 0, args(0), JsRuntime.Undef)
                    If Not JsRuntime.IsJsFunction(callback) Then
                        Throw JsRuntimeException.TypeError("Headers.forEach requires a callback")
                    End If
                    For Each item In CombinedPairs()
                        JsRuntime.JsInvoke(callback, {item.Value, item.Key, Me})
                    Next
                    Return JsRuntime.Undef
                Case "entries"
                    Dim list As New List(Of Object)()
                    For Each item In CombinedPairs()
                        list.Add(New List(Of Object) From {item.Key, item.Value})
                    Next
                    Return list
                Case "keys"
                    Dim list As New List(Of Object)()
                    For Each nameItem In HeaderNames() : list.Add(nameItem) : Next
                    Return list
                Case "values"
                    Dim list As New List(Of Object)()
                    For Each item In CombinedPairs() : list.Add(item.Value) : Next
                    Return list
                Case "toString"
                    Return Me.ToString()
                Case Else
                    Throw JsRuntimeException.TypeError("Headers." & method & " is not a function")
            End Select
        End Function

        Public Overrides Function ToString() As String
            Dim sb As New StringBuilder()
            For Each name In HeaderNames().OrderBy(Function(n) n, StringComparer.Ordinal)
                sb.Append(name).Append(": ").Append(Combined(name)).Append(vbCrLf)
            Next
            Return sb.ToString()
        End Function

    End Class

End Namespace
