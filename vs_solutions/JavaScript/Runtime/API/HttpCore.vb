Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Net.Security
Imports System.Net.Sockets
Imports System.Security.Authentication
Imports System.Security.Cryptography.X509Certificates
Imports System.Text

Namespace Runtime

    ''' <summary>
    ''' Network / HTTP error exposed to scripts. Node-style errors carry a <c>code</c>,
    ''' <c>syscall</c>, <c>address</c> and <c>port</c>; browser fetch failures use the
    ''' same storage with <c>name = "TypeError"</c>.
    ''' </summary>
    Friend NotInheritable Class HttpFailureException
        Inherits Exception

        Public ReadOnly [Error] As JsHttpError

        Public Sub New(httpError As JsHttpError)
            MyBase.New(httpError.Message)
            Me.Error = httpError
        End Sub
    End Class

    Public Class JsHttpError
        Inherits JsError

        Public ReadOnly Code As String
        Public ReadOnly Syscall As String
        Public ReadOnly Address As String
        Public ReadOnly Port As Integer

        Public Sub New(name As String, message As String, code As String, syscall As String, address As String, port As Integer)
            MyBase.New(name, message)
            Me.Code = If(code, "")
            Me.Syscall = If(syscall, "")
            Me.Address = If(address, "")
            Me.Port = port
        End Sub

    End Class

    ''' <summary>Fully resolved request description used by both fetch and node http.</summary>
    Friend NotInheritable Class HttpRequestSpec
        Public Property Method As String = "GET"
        Public Property Url As String
        Public Property Host As String
        Public Property Port As Integer
        Public Property UrlPath As String = "/"
        Public Property Headers As New List(Of KeyValuePair(Of String, String))
        Public Property Body As Byte()
        Public Property TimeoutMs As Integer
        Public Property FollowRedirects As Boolean = True
        Public Property RejectUnauthorized As Boolean = True
        Public Property AutomaticDecompression As Boolean = True
    End Class

    ''' <summary>HTTP response bytes and headers returned by the synchronous transport.</summary>
    Friend NotInheritable Class HttpResult
        Public Property StatusCode As Integer
        Public Property ReasonPhrase As String
        Public Property Headers As New List(Of KeyValuePair(Of String, String))
        Public Property Bytes As Byte()
        Public Property Url As String
        Public Property Redirected As Boolean

        Public Function HeaderValues(name As String) As List(Of String)
            Return HttpCore.HeaderValues(Headers, name)
        End Function

        Public Function Header(name As String) As String
            Return HttpCore.HeaderValue(Headers, name)
        End Function
    End Class

    ''' <summary>
    ''' Shared HTTP plumbing: header parsing/validation, the blocking .NET HttpClient
    ''' transport, error mapping and text codecs. The engine has no event loop, so
    ''' network I/O completes at call time and callers only adapt it to Promise/events.
    ''' </summary>
    Friend Module HttpCore

        Friend ReadOnly StatusCodes As Dictionary(Of String, Object) = buildStatusCodes()
        Friend ReadOnly Methods As List(Of Object) = New List(Of Object) From {
            "ACL", "BIND", "CHECKOUT", "CONNECT", "COPY", "DELETE", "GET", "HEAD", "LINK",
            "LOCK", "M-SEARCH", "MERGE", "MKACTIVITY", "MKCALENDAR", "MKCOL", "MOVE", "NOTIFY",
            "OPTIONS", "PATCH", "POST", "PROPFIND", "PROPPATCH", "PURGE", "PUT", "REBIND",
            "REPORT", "SEARCH", "SOURCE", "SUBSCRIBE", "TRACE", "UNBIND", "UNLINK", "UNLOCK", "UNSUBSCRIBE"
        }

        Private Function buildStatusCodes() As Dictionary(Of String, Object)
            Dim map As New Dictionary(Of String, Object) From {
                {"100", "Continue"}, {"101", "Switching Protocols"}, {"102", "Processing"}, {"103", "Early Hints"},
                {"200", "OK"}, {"201", "Created"}, {"202", "Accepted"}, {"203", "Non-Authoritative Information"},
                {"204", "No Content"}, {"205", "Reset Content"}, {"206", "Partial Content"}, {"207", "Multi-Status"},
                {"208", "Already Reported"}, {"226", "IM Used"}, {"300", "Multiple Choices"}, {"301", "Moved Permanently"},
                {"302", "Found"}, {"303", "See Other"}, {"304", "Not Modified"}, {"305", "Use Proxy"},
                {"307", "Temporary Redirect"}, {"308", "Permanent Redirect"}, {"400", "Bad Request"},
                {"401", "Unauthorized"}, {"402", "Payment Required"}, {"403", "Forbidden"}, {"404", "Not Found"},
                {"405", "Method Not Allowed"}, {"406", "Not Acceptable"}, {"407", "Proxy Authentication Required"},
                {"408", "Request Timeout"}, {"409", "Conflict"}, {"410", "Gone"}, {"411", "Length Required"},
                {"412", "Precondition Failed"}, {"413", "Payload Too Large"}, {"414", "URI Too Long"},
                {"415", "Unsupported Media Type"}, {"416", "Range Not Satisfiable"}, {"417", "Expectation Failed"},
                {"418", "I'm a Teapot"}, {"421", "Misdirected Request"}, {"422", "Unprocessable Entity"},
                {"423", "Locked"}, {"424", "Failed Dependency"}, {"425", "Too Early"}, {"426", "Upgrade Required"},
                {"428", "Precondition Required"}, {"429", "Too Many Requests"}, {"431", "Request Header Fields Too Large"},
                {"451", "Unavailable For Legal Reasons"}, {"500", "Internal Server Error"}, {"501", "Not Implemented"},
                {"502", "Bad Gateway"}, {"503", "Service Unavailable"}, {"504", "Gateway Timeout"},
                {"505", "HTTP Version Not Supported"}, {"506", "Variant Also Negotiates"}, {"507", "Insufficient Storage"},
                {"508", "Loop Detected"}, {"509", "Bandwidth Limit Exceeded"}, {"510", "Not Extended"},
                {"511", "Network Authentication Required"}
            }
            Return map
        End Function

        Friend Function HttpFailure(name As String, message As String, code As String, syscall As String, address As String, port As Integer) As HttpFailureException
            Return New HttpFailureException(New JsHttpError(name, message, code, syscall, address, port))
        End Function

        Friend Function ReasonPhrase(code As Integer) As String
            Dim text As Object = Nothing
            If StatusCodes.TryGetValue(code.ToString(CultureInfo.InvariantCulture), text) Then Return CStr(text)
            Return ""
        End Function

        ' ===================== headers =====================

        Friend Function IsValidHeaderName(name As String) As Boolean
            If String.IsNullOrEmpty(name) Then Return False
            For Each ch As Char In name
                Dim ok As Boolean = (ch >= "a"c AndAlso ch <= "z"c) OrElse
                                    (ch >= "A"c AndAlso ch <= "Z"c) OrElse
                                    (ch >= "0"c AndAlso ch <= "9"c) OrElse
                                    "!#$%&'*+-.^_`|~".IndexOf(ch) >= 0
                If Not ok Then Return False
            Next
            Return True
        End Function

        Friend Sub AddHeader(target As IList(Of KeyValuePair(Of String, String)), name As String, value As String)
            If Not IsValidHeaderName(name) Then
                Throw JsRuntimeException.TypeError($"invalid http header name '{If(name, "")}'")
            End If
            Dim text = If(value, "")
            If text.IndexOfAny({ControlChars.Cr, ControlChars.Lf}) >= 0 Then
                Throw JsRuntimeException.TypeError("http header value must not contain CR or LF")
            End If
            target.Add(New KeyValuePair(Of String, String)(name.ToLowerInvariant(), text))
        End Sub

        Friend Sub AddHeaderValue(target As IList(Of KeyValuePair(Of String, String)), name As String, value As Object)
            If value Is Nothing OrElse value Is JsRuntime.Undef Then Return
            If TypeOf value Is List(Of Object) Then
                For Each item As Object In DirectCast(value, List(Of Object))
                    AddHeaderValue(target, name, item)
                Next
                Return
            End If
            AddHeader(target, name, JsRuntime.JsStr(value))
        End Sub

        Friend Function ParseHeaders(value As Object) As List(Of KeyValuePair(Of String, String))
            Dim result As New List(Of KeyValuePair(Of String, String))()
            If value Is Nothing OrElse value Is JsRuntime.Undef Then Return result
            If TypeOf value Is JsFetchHeaders Then
                result.AddRange(DirectCast(value, JsFetchHeaders).ToPairs())
                Return result
            End If
            If TypeOf value Is JsModule Then
                Dim jm = DirectCast(value, JsModule)
                For Each item In jm.PropertyTable
                    If Not item.Key.StartsWith("__", StringComparison.Ordinal) Then AddHeaderValue(result, item.Key, item.Value)
                Next
                Return result
            End If
            If JsRuntime.IsJsObject(value) Then
                Dim map = DirectCast(value, Dictionary(Of String, Object))
                For Each item In map
                    If item.Key.StartsWith("__", StringComparison.Ordinal) Then Continue For
                    AddHeaderValue(result, item.Key, item.Value)
                Next
                Return result
            End If
            If JsRuntime.IsJsArray(value) Then
                For Each item As Object In DirectCast(value, List(Of Object))
                    If Not JsRuntime.IsJsArray(item) Then
                        Throw JsRuntimeException.TypeError("header pairs must be [name, value] arrays")
                    End If
                    Dim pair = DirectCast(item, List(Of Object))
                    If pair.Count < 2 Then Throw JsRuntimeException.TypeError("header pair requires name and value")
                    AddHeader(result, JsRuntime.JsStr(pair(0)), JsRuntime.JsStr(pair(1)))
                Next
                Return result
            End If
            Throw JsRuntimeException.TypeError("headers must be an object, an array of pairs or a Headers instance")
        End Function

        Friend Function HeaderValues(headers As IEnumerable(Of KeyValuePair(Of String, String)), name As String) As List(Of String)
            Dim values As New List(Of String)()
            For Each pair In headers
                If String.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase) Then values.Add(pair.Value)
            Next
            Return values
        End Function

        Friend Function HeaderValue(headers As IEnumerable(Of KeyValuePair(Of String, String)), name As String) As String
            Dim values = HeaderValues(headers, name)
            If values.Count = 0 Then Return Nothing
            Return String.Join(", ", values)
        End Function

        Friend Function HasHeader(headers As IEnumerable(Of KeyValuePair(Of String, String)), name As String) As Boolean
            Return headers.Any(Function(h) String.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase))
        End Function

        Friend Function ToNodeHeaders(result As HttpResult) As Dictionary(Of String, Object)
            Dim grouped As New Dictionary(Of String, List(Of String))(StringComparer.OrdinalIgnoreCase)
            Dim order As New List(Of String)()
            For Each pair In result.Headers
                Dim key = pair.Key.ToLowerInvariant()
                Dim values As List(Of String) = Nothing
                If Not grouped.TryGetValue(key, values) Then
                    values = New List(Of String)()
                    grouped(key) = values
                    order.Add(key)
                End If
                values.Add(pair.Value)
            Next

            Dim map As New Dictionary(Of String, Object)(StringComparer.Ordinal)
            For Each key In order
                Dim values = grouped(key)
                If key = "set-cookie" Then
                    Dim list As New List(Of Object)()
                    For Each value In values : list.Add(value) : Next
                    map(key) = list
                Else
                    map(key) = String.Join(", ", values)
                End If
            Next
            Return map
        End Function

        ' ===================== transport =====================

        Friend Function Send(spec As HttpRequestSpec) As HttpResult
            Dim uri As Uri
            Try
                uri = New Uri(spec.Url, UriKind.Absolute)
            Catch ex As Exception
                Throw HttpFailure("TypeError", $"invalid URL: {spec.Url}", "ERR_INVALID_URL", "request", spec.Host, spec.Port)
            End Try
            If uri.Scheme <> Uri.UriSchemeHttp AndAlso uri.Scheme <> Uri.UriSchemeHttps Then
                Throw HttpFailure("TypeError", $"unsupported protocol '{uri.Scheme}:'", "ERR_INVALID_PROTOCOL", "request", uri.Host, uri.Port)
            End If

            Dim handler As New HttpClientHandler With {
                .UseCookies = False,
                .UseProxy = False,
                .AllowAutoRedirect = spec.FollowRedirects,
                .AutomaticDecompression = If(spec.AutomaticDecompression,
                                             DecompressionMethods.GZip Or DecompressionMethods.Deflate Or DecompressionMethods.Brotli,
                                             DecompressionMethods.None)
            }
            If Not spec.RejectUnauthorized Then
                handler.ServerCertificateCustomValidationCallback =
                    Function(message As HttpRequestMessage, cert As X509Certificate2, chain As X509Chain, errors As SslPolicyErrors) True
            End If

            Using handler
                Using client As New HttpClient(handler, disposeHandler:=False)
                    Dim timeoutMs = If(spec.TimeoutMs > 0, spec.TimeoutMs, 100000)
                    client.Timeout = TimeSpan.FromMilliseconds(timeoutMs)

                    Using request As New HttpRequestMessage(New HttpMethod(spec.Method), uri)
                        If spec.Body IsNot Nothing Then request.Content = New ByteArrayContent(spec.Body)

                        For Each header In spec.Headers
                            ' HttpClient computes Content-Length from the actual payload.
                            If header.Key.Equals("content-length", StringComparison.OrdinalIgnoreCase) Then Continue For
                            Dim added = request.Headers.TryAddWithoutValidation(header.Key, header.Value)
                            If Not added Then
                                If request.Content Is Nothing Then request.Content = New ByteArrayContent(Array.Empty(Of Byte)())
                                request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value)
                            End If
                        Next

                        Try
                            Using response = client.SendAsync(request, HttpCompletionOption.ResponseContentRead).GetAwaiter().GetResult()
                                Dim body As Byte() = If(response.Content Is Nothing,
                                                       Array.Empty(Of Byte)(),
                                                       response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult())
                                Dim result As New HttpResult With {
                                    .StatusCode = CInt(response.StatusCode),
                                    .ReasonPhrase = If(String.IsNullOrEmpty(response.ReasonPhrase), ReasonPhrase(CInt(response.StatusCode)), response.ReasonPhrase),
                                    .Bytes = If(body, Array.Empty(Of Byte)())
                                }

                                For Each header In response.Headers
                                    For Each value As String In header.Value
                                        result.Headers.Add(New KeyValuePair(Of String, String)(header.Key.ToLowerInvariant(), value))
                                    Next
                                Next
                                For Each header In response.Content.Headers
                                    For Each value As String In header.Value
                                        result.Headers.Add(New KeyValuePair(Of String, String)(header.Key.ToLowerInvariant(), value))
                                    Next
                                Next

                                Dim finalUri = response.RequestMessage?.RequestUri
                                result.Url = If(finalUri IsNot Nothing, finalUri.AbsoluteUri, spec.Url)
                                result.Redirected = finalUri IsNot Nothing AndAlso
                                                    Uri.Compare(uri, finalUri, UriComponents.HttpRequestUrl, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) <> 0
                                Return result
                            End Using
                        Catch ex As Exception
                            Throw New HttpFailureException(MapFailure(ex, spec))
                        End Try
                    End Using
                End Using
            End Using
        End Function

        Private Function MapFailure(ex As Exception, spec As HttpRequestSpec) As JsHttpError
            Dim host = spec.Host
            Dim port = spec.Port
            If String.IsNullOrEmpty(host) OrElse port <= 0 Then
                Dim u As Uri = Nothing
                If Uri.TryCreate(spec.Url, UriKind.Absolute, u) Then
                    host = u.Host
                    port = u.Port
                End If
            End If

            Dim code As String
            Dim syscall = "connect"
            Dim detail As String = Nothing

            If TypeOf ex Is OperationCanceledException Then
                code = "ETIMEDOUT"
                detail = "request timed out"
            Else
                Dim socketEx = findInner(Of SocketException)(ex)
                Dim authEx = findInner(Of AuthenticationException)(ex)
                Dim message = If(ex.Message, "").ToLowerInvariant() & " " &
                              If(ex.InnerException IsNot Nothing, ex.InnerException.Message.ToLowerInvariant(), "")

                If authEx IsNot Nothing Then
                    code = "DEPTH_ZERO_SELF_SIGNED_CERT"
                    detail = authEx.Message
                ElseIf socketEx IsNot Nothing Then
                    Select Case socketEx.SocketErrorCode
                        Case SocketError.ConnectionRefused
                            code = "ECONNREFUSED"
                        Case SocketError.HostNotFound, SocketError.NoData, SocketError.TryAgain
                            code = "ENOTFOUND"
                        Case SocketError.TimedOut
                            code = "ETIMEDOUT"
                        Case SocketError.ConnectionReset, SocketError.ConnectionAborted, SocketError.Shutdown
                            code = "ECONNRESET"
                        Case SocketError.HostUnreachable
                            code = "EHOSTUNREACH"
                        Case SocketError.NetworkUnreachable
                            code = "ENETUNREACH"
                        Case Else
                            code = "EIO"
                            detail = socketEx.Message
                    End Select
                ElseIf message.Contains("refused") Then
                    code = "ECONNREFUSED"
                ElseIf message.Contains("no such host") OrElse message.Contains("name or service") OrElse message.Contains("nodename nor servname") Then
                    code = "ENOTFOUND"
                ElseIf message.Contains("timed out") OrElse message.Contains("timeout") Then
                    code = "ETIMEDOUT"
                ElseIf message.Contains("reset") Then
                    code = "ECONNRESET"
                Else
                    code = "EIO"
                    detail = ex.Message
                End If
            End If

            Dim where = If(String.IsNullOrEmpty(host), spec.Url, host & ":" & port.ToString(CultureInfo.InvariantCulture))
            Dim text As String
            Select Case code
                Case "ETIMEDOUT" : text = $"{syscall} ETIMEDOUT {where}"
                Case "ENOTFOUND" : text = $"getaddrinfo ENOTFOUND {host}"
                Case "DEPTH_ZERO_SELF_SIGNED_CERT" : text = "unable to verify the server certificate"
                Case Else
                    text = $"{syscall} {code} {where}"
                    If Not String.IsNullOrEmpty(detail) AndAlso code = "EIO" Then text &= ": " & detail
            End Select
            Return New JsHttpError("Error", text, code, syscall, host, port)
        End Function

        Private Function findInner(Of T As Exception)(ex As Exception) As T
            Dim current As Exception = ex
            While current IsNot Nothing
                Dim hit = TryCast(current, T)
                If hit IsNot Nothing Then Return hit
                Dim aggregate = TryCast(current, AggregateException)
                If aggregate IsNot Nothing AndAlso aggregate.InnerExceptions.Count > 0 Then
                    current = aggregate.InnerExceptions(0)
                Else
                    current = current.InnerException
                End If
            End While
            Return Nothing
        End Function

        Friend Function AsFetchFailure(failure As JsHttpError) As JsHttpError
            Dim text = failure.Message
            If Not text.StartsWith("fetch failed", StringComparison.OrdinalIgnoreCase) Then text = "fetch failed: " & text
            Return New JsHttpError("TypeError", text, failure.Code, failure.Syscall, failure.Address, failure.Port)
        End Function

        ' ===================== text / binary helpers =====================

        Friend Function ReadBodyBytes(value As Object, ByRef defaultTextPlain As Boolean) As Byte()
            defaultTextPlain = False
            If value Is Nothing OrElse value Is JsRuntime.Undef Then Return Nothing

            If TypeOf value Is String Then
                defaultTextPlain = True
                Return System.Text.Encoding.UTF8.GetBytes(CStr(value))
            End If
            If TypeOf value Is BufferInstance Then Return DirectCast(value, BufferInstance).Data.ToArray()

            Dim proxy = TryCast(value, ClrObject)
            Dim target = If(proxy IsNot Nothing, proxy.Target, value)
            If TypeOf target Is JsArrayBuffer Then Return DirectCast(target, JsArrayBuffer).Data.ToArray()
            If TypeOf target Is JsUint8Array Then
                Dim source = DirectCast(target, JsUint8Array)
                Dim bytes(source.length - 1) As Byte
                For i = 0 To source.length - 1
                    bytes(i) = CByte(source(i))
                Next
                Return bytes
            End If

            Throw JsRuntimeException.TypeError("http body must be a string, Buffer, ArrayBuffer or Uint8Array")
        End Function

        Friend Function DecodeUtf8(bytes As Byte()) As String
            If bytes Is Nothing OrElse bytes.Length = 0 Then Return ""
            If bytes.Length >= 3 AndAlso bytes(0) = &HEF AndAlso bytes(1) = &HBB AndAlso bytes(2) = &HBF Then
                Return System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
            End If
            Return System.Text.Encoding.UTF8.GetString(bytes)
        End Function

        Private Function normalizeEncoding(encoding As String) As String
            Return If(String.IsNullOrEmpty(encoding), "utf8", encoding.Trim().ToLowerInvariant())
        End Function

        ''' <summary>Decode bytes into the text form requested by Node's setSystem.Text.Encoding.</summary>
        Friend Function DecodeChunk(bytes As Byte(), encoding As String) As String
            Select Case normalizeEncoding(encoding)
                Case "utf8", "utf-8" : Return DecodeUtf8(bytes)
                Case "ascii" : Return System.Text.Encoding.ASCII.GetString(bytes)
                Case "latin1", "binary" : Return System.Text.Encoding.Latin1.GetString(bytes)
                Case "utf16le", "utf-16le", "ucs2", "ucs-2" : Return System.Text.Encoding.Unicode.GetString(bytes)
                Case "base64" : Return Convert.ToBase64String(bytes)
                Case "hex" : Return Convert.ToHexString(bytes).ToLowerInvariant()
                Case Else : Throw JsRuntimeException.TypeError("Unknown encoding: " & encoding)
            End Select
        End Function

        ''' <summary>Encode a string written to a request using the Node encoding name.</summary>
        Friend Function EncodeChunk(text As String, encoding As String) As Byte()
            Dim value = If(text, "")
            Select Case normalizeEncoding(encoding)
                Case "utf8", "utf-8" : Return System.Text.Encoding.UTF8.GetBytes(value)
                Case "ascii" : Return System.Text.Encoding.ASCII.GetBytes(value)
                Case "latin1", "binary" : Return System.Text.Encoding.Latin1.GetBytes(value)
                Case "utf16le", "utf-16le", "ucs2", "ucs-2" : Return System.Text.Encoding.Unicode.GetBytes(value)
                Case "base64"
                    Try
                        Return Convert.FromBase64String(value)
                    Catch ex As FormatException
                        Throw JsRuntimeException.TypeError("invalid base64 request chunk")
                    End Try
                Case "hex"
                    If value.Length Mod 2 <> 0 Then Throw JsRuntimeException.TypeError("invalid hex request chunk")
                    Dim bytes(value.Length \ 2 - 1) As Byte
                    For i = 0 To bytes.Length - 1
                        Dim b As Byte
                        If Not Byte.TryParse(value.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, b) Then
                            Throw JsRuntimeException.TypeError("invalid hex request chunk")
                        End If
                        bytes(i) = b
                    Next
                    Return bytes
                Case Else : Throw JsRuntimeException.TypeError("Unknown encoding: " & encoding)
            End Select
        End Function

        Friend Function IsRedirect(result As HttpResult) As Boolean
            Return (result.StatusCode = 301 OrElse result.StatusCode = 302 OrElse result.StatusCode = 303 OrElse
                    result.StatusCode = 307 OrElse result.StatusCode = 308) AndAlso result.Header("location") IsNot Nothing
        End Function

    End Module

End Namespace
