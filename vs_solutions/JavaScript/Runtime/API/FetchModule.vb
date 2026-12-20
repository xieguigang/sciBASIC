Imports System.Collections.Generic

Namespace Runtime

    ''' <summary>
    ''' Browser-style global <c>fetch(input, init)</c>. Network I/O completes during the
    ''' call and the returned Promise is settled immediately; <c>await</c> and
    ''' <c>.then()</c> behave normally because the engine has no event loop.
    ''' </summary>
    Public Module FetchModule

        Public Function Fetch(args As Object()) As Object
            Dim promise As New JsPromise()
            Try
                Dim input = If(args.Length > 0, args(0), JsRuntime.Undef)
                If TypeOf input IsNot String Then
                    Throw JsRuntimeException.TypeError("fetch URL must be a string")
                End If
                Dim init = If(args.Length > 1 AndAlso args(1) IsNot JsRuntime.Undef, args(1), Nothing)
                Dim spec = BuildSpec(CStr(input), init)
                Dim result = HttpCore.Send(spec)

                If HttpCore.IsRedirect(result) AndAlso Not spec.FollowRedirects AndAlso redirectMode(init) = "error" Then
                    Throw HttpCore.HttpFailure("TypeError", "fetch failed: redirect mode is set to error", "ERR_REDIRECT", "redirect", spec.Host, spec.Port)
                End If

                promise.Fulfill(New JsFetchResponse(result))
            Catch ex As HttpFailureException
                promise.Reject(HttpCore.AsFetchFailure(ex.Error))
            Catch ex As JsRuntimeException
                promise.Reject(ex.Payload)
            Catch ex As Exception
                promise.Reject(New JsError("TypeError", "fetch failed: " & ex.Message, ex))
            End Try
            Return promise
        End Function

        Private Function BuildSpec(url As String, init As Object) As HttpRequestSpec
            Dim map As Dictionary(Of String, Object) = Nothing
            If init IsNot Nothing AndAlso init IsNot JsRuntime.Undef Then
                If Not JsRuntime.IsJsObject(init) Then Throw JsRuntimeException.TypeError("fetch init must be an object")
                map = DirectCast(init, Dictionary(Of String, Object))
            End If

            Dim method = "GET"
            Dim m = getOption(map, "method")
            If m IsNot Nothing AndAlso m IsNot JsRuntime.Undef Then method = JsRuntime.JsStr(m).Trim().ToUpperInvariant()
            If method = "" Then method = "GET"

            Dim headers = HttpCore.ParseHeaders(getOption(map, "headers"))
            Dim bodyRaw = getOption(map, "body")
            Dim defaultTextPlain As Boolean
            Dim body = HttpCore.ReadBodyBytes(bodyRaw, defaultTextPlain)
            If body IsNot Nothing AndAlso (method = "GET" OrElse method = "HEAD") Then
                Throw JsRuntimeException.TypeError("fetch request with GET/HEAD method cannot have a body")
            End If
            If defaultTextPlain AndAlso Not HttpCore.HasHeader(headers, "content-type") Then
                HttpCore.AddHeader(headers, "content-type", "text/plain;charset=UTF-8")
            End If

            Dim redirect = redirectMode(init)
            Select Case redirect
                Case "follow", "manual", "error"
                Case Else : Throw JsRuntimeException.TypeError("fetch redirect must be 'follow', 'manual' or 'error'")
            End Select

            Dim timeoutMs = 0
            Dim timeoutOption = getOption(map, "timeout")
            If timeoutOption IsNot Nothing AndAlso timeoutOption IsNot JsRuntime.Undef Then
                Dim value = JsRuntime.JsNum(timeoutOption)
                If value > 0 Then timeoutMs = CInt(value)
            End If
            Dim rejectUnauthorized = True
            Dim tlsOption = getOption(map, "rejectUnauthorized")
            If tlsOption IsNot Nothing AndAlso tlsOption IsNot JsRuntime.Undef Then rejectUnauthorized = JsRuntime.JsTruthy(tlsOption)

            Dim uri As Uri = Nothing
            Try
                uri = New Uri(url, UriKind.Absolute)
            Catch ex As Exception
                Throw HttpCore.HttpFailure("TypeError", $"invalid URL: {url}", "ERR_INVALID_URL", "request", "", 0)
            End Try
            If uri.Scheme <> Uri.UriSchemeHttp AndAlso uri.Scheme <> Uri.UriSchemeHttps Then
                Throw HttpCore.HttpFailure("TypeError", $"unsupported protocol '{uri.Scheme}:'", "ERR_INVALID_PROTOCOL", "request", uri.Host, uri.Port)
            End If

            Return New HttpRequestSpec With {
                .Method = method,
                .Url = uri.AbsoluteUri,
                .Host = uri.Host,
                .Port = uri.Port,
                .UrlPath = uri.PathAndQuery,
                .Headers = headers,
                .Body = body,
                .TimeoutMs = timeoutMs,
                .FollowRedirects = (redirect = "follow"),
                .RejectUnauthorized = rejectUnauthorized,
                .AutomaticDecompression = True
            }
        End Function

        Private Function redirectMode(init As Object) As String
            If init Is Nothing OrElse init Is JsRuntime.Undef OrElse Not JsRuntime.IsJsObject(init) Then Return "follow"
            Dim value = getOption(DirectCast(init, Dictionary(Of String, Object)), "redirect")
            If value Is Nothing OrElse value Is JsRuntime.Undef Then Return "follow"
            Return JsRuntime.JsStr(value).Trim().ToLowerInvariant()
        End Function

        Private Function getOption(map As Dictionary(Of String, Object), name As String) As Object
            If map Is Nothing Then Return JsRuntime.Undef
            Dim value As Object = Nothing
            If map.TryGetValue(name, value) Then Return value
            Return JsRuntime.Undef
        End Function

    End Module

    ''' <summary>Browser-style Response returned by <c>fetch</c>.</summary>
    Public NotInheritable Class JsFetchResponse

        Private ReadOnly result As HttpResult
        Private ReadOnly headers As JsFetchHeaders
        Private bodyUsed As Boolean

        Friend Sub New(source As HttpResult)
            result = source
            headers = New JsFetchHeaders(result.Headers)
        End Sub

        Private Function bodyBytes() As Byte()
            If bodyUsed Then Throw JsRuntimeException.TypeError("Body has already been consumed")
            bodyUsed = True
            Return result.Bytes
        End Function

        Public Function GetMember(name As String) As Object
            Select Case name
                Case "ok" : Return result.StatusCode >= 200 AndAlso result.StatusCode < 300
                Case "status" : Return CDbl(result.StatusCode)
                Case "statusText" : Return result.ReasonPhrase
                Case "url" : Return result.Url
                Case "redirected" : Return result.Redirected
                Case "type" : Return "basic"
                Case "headers" : Return headers
                Case "bodyUsed" : Return bodyUsed
                Case "text", "json", "arrayBuffer", "clone", "toString"
                    Return New BuiltinMethod(Me, name)
                Case Else
                    Return JsRuntime.Undef
            End Select
        End Function

        Public Function Invoke(method As String, args As Object()) As Object
            Select Case method
                Case "text"
                    Try
                        Dim bytes = bodyBytes()
                        Return resolved(HttpCore.DecodeUtf8(bytes))
                    Catch ex As JsRuntimeException
                        Return rejected(ex.Payload)
                    End Try
                Case "json"
                    Dim bytes As Byte()
                    Try
                        bytes = bodyBytes()
                    Catch ex As JsRuntimeException
                        Return rejected(ex.Payload)
                    End Try
                    Dim promise As New JsPromise()
                    Try
                        promise.Fulfill(JsRuntime.JsParseJson(HttpCore.DecodeUtf8(bytes)))
                    Catch ex As JsRuntimeException
                        promise.Reject(ex.Payload)
                    Catch ex As Exception
                        promise.Reject(New JsError("SyntaxError", ex.Message, ex))
                    End Try
                    Return promise
                Case "arrayBuffer"
                    Try
                        Dim bytes = bodyBytes()
                        Return resolved(ClrInterop.Wrap(New JsArrayBuffer(bytes)))
                    Catch ex As JsRuntimeException
                        Return rejected(ex.Payload)
                    End Try
                Case "clone"
                    If bodyUsed Then Throw JsRuntimeException.TypeError("Body has already been consumed")
                    Dim copy As New HttpResult With {
                        .StatusCode = result.StatusCode,
                        .ReasonPhrase = result.ReasonPhrase,
                        .Headers = New List(Of KeyValuePair(Of String, String))(result.Headers),
                        .Bytes = result.Bytes,
                        .Url = result.Url,
                        .Redirected = result.Redirected
                    }
                    Return New JsFetchResponse(copy)
                Case "toString"
                    Return Me.ToString()
                Case Else
                    Throw JsRuntimeException.TypeError("Response." & method & " is not a function")
            End Select
        End Function

        Private Shared Function resolved(value As Object) As JsPromise
            Dim promise As New JsPromise()
            promise.Fulfill(value)
            Return promise
        End Function

        Private Shared Function rejected(reason As Object) As JsPromise
            Dim promise As New JsPromise()
            promise.Reject(reason)
            Return promise
        End Function

        Public Overrides Function ToString() As String
            Return "[object Response]"
        End Function

    End Class

End Namespace
