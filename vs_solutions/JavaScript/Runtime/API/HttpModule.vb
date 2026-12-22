Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text

Namespace Runtime

    ''' <summary>
    ''' Node.js style <c>http</c> / <c>https</c> modules. The engine has no event loop,
    ''' so <c>end()</c> performs the request synchronously and delivers response/error
    ''' events synchronously; exceptions from listeners therefore propagate to the
    ''' script runner instead of being lost in a microtask.
    ''' </summary>
    Public NotInheritable Class HttpModule

        Private Sub New()
        End Sub

        Public Shared Function MakeModule(secure As Boolean) As JsModule
            Dim props As New Dictionary(Of String, Object) From {
                {"METHODS", HttpCore.Methods},
                {"STATUS_CODES", HttpCore.StatusCodes},
                {"maxHeaderSize", 16384.0},
                {"globalAgent", New Dictionary(Of String, Object) From {
                    {"protocol", If(secure, "https:", "http:")}
                }}
            }
            Return New JsModule(If(secure, "https", "http"), props)
        End Function

        Public Shared Function Dispatch(secure As Boolean, method As String, args As Object()) As Object
            Select Case method
                Case "request" : Return requestInternal(secure, args, False)
                Case "get" : Return requestInternal(secure, args, True)
                Case Else : Throw JsRuntimeException.TypeError(If(secure, "https", "http") & "." & method & " is not a function")
            End Select
        End Function

        Private Shared Function requestInternal(secure As Boolean, args As Object(), autoEnd As Boolean) As JsHttpClientRequest
            Dim list As New List(Of Object)(args)
            Dim callback As Object = Nothing
            If list.Count > 0 AndAlso JsRuntime.IsJsFunction(list(list.Count - 1)) Then
                callback = list(list.Count - 1)
                list.RemoveAt(list.Count - 1)
            End If
            If list.Count = 0 Then
                Throw JsRuntimeException.TypeError("http.request requires a URL string or an options object")
            End If

            Dim first = list(0)
            Dim urlText As String = Nothing
            Dim options As New Dictionary(Of String, Object)(StringComparer.OrdinalIgnoreCase)

            If TypeOf first Is String Then
                urlText = CStr(first)
                If list.Count > 1 AndAlso list(1) IsNot Nothing AndAlso list(1) IsNot JsRuntime.Undef Then
                    MergeOptions(options, list(1))
                End If
            ElseIf JsRuntime.IsJsObject(first) Then
                MergeOptions(options, first)
            Else
                Throw JsRuntimeException.TypeError("http.request requires a URL string or an options object")
            End If

            Dim spec = BuildSpec(secure, urlText, options)
            Dim req As New JsHttpClientRequest(spec)
            If callback IsNot Nothing Then req.AddListener("response", callback, False)
            If autoEnd Then req.Invoke("end", Array.Empty(Of Object)())
            Return req
        End Function

        Private Shared Sub MergeOptions(target As Dictionary(Of String, Object), source As Object)
            If Not JsRuntime.IsJsObject(source) Then
                Throw JsRuntimeException.TypeError("http request options must be an object")
            End If
            For Each item In DirectCast(source, Dictionary(Of String, Object))
                If item.Key.StartsWith("__", StringComparison.Ordinal) Then Continue For
                target(item.Key) = item.Value
            Next
        End Sub

        Private Shared Function getOption(map As Dictionary(Of String, Object), name As String) As Object
            Dim value As Object = Nothing
            If map.TryGetValue(name, value) Then Return value
            Return JsRuntime.Undef
        End Function

        Private Shared Function BuildSpec(secure As Boolean, urlText As String, options As Dictionary(Of String, Object)) As HttpRequestSpec
            Dim protocol = If(secure, "https", "http")
            Dim hostName As String = Nothing
            Dim port = 0
            Dim urlPath As String = Nothing

            If Not String.IsNullOrEmpty(urlText) Then
                If urlText.StartsWith("http://", StringComparison.OrdinalIgnoreCase) OrElse
                   urlText.StartsWith("https://", StringComparison.OrdinalIgnoreCase) Then
                    Dim parsed As Uri = Nothing
                    If Not Uri.TryCreate(urlText, UriKind.Absolute, parsed) Then
                        Throw JsRuntimeException.TypeError("Invalid URL: " & urlText)
                    End If
                    protocol = parsed.Scheme
                    hostName = parsed.Host
                    port = parsed.Port
                    urlPath = parsed.PathAndQuery
                ElseIf urlText.StartsWith("/", StringComparison.Ordinal) Then
                    urlPath = urlText
                Else
                    Throw JsRuntimeException.TypeError("Invalid URL: " & urlText)
                End If
            End If

            Dim protocolOption = getOption(options, "protocol")
            If protocolOption IsNot Nothing AndAlso protocolOption IsNot JsRuntime.Undef Then
                protocol = JsRuntime.JsStr(protocolOption).Trim().TrimEnd(":"c).ToLowerInvariant()
            End If
            If protocol <> "http" AndAlso protocol <> "https" Then
                Throw JsRuntimeException.TypeError("Unsupported protocol: " & protocol & ":")
            End If

            Dim hostOption = getOption(options, "hostname")
            If hostOption Is Nothing OrElse hostOption Is JsRuntime.Undef Then hostOption = getOption(options, "host")
            If hostOption IsNot Nothing AndAlso hostOption IsNot JsRuntime.Undef Then
                Dim hostText = JsRuntime.JsStr(hostOption).Trim()
                If hostText <> "" Then
                    Dim parsedPort = 0
                    hostName = splitHostPort(hostText, parsedPort)
                    If parsedPort > 0 Then port = parsedPort
                End If
            End If
            If String.IsNullOrEmpty(hostName) Then hostName = "localhost"

            Dim portOption = getOption(options, "port")
            If portOption IsNot Nothing AndAlso portOption IsNot JsRuntime.Undef Then
                Dim parsedPort = CInt(JsRuntime.JsNum(portOption))
                If parsedPort > 0 Then port = parsedPort
            End If
            If port <= 0 Then port = If(protocol = "https", 443, 80)

            Dim pathOption = getOption(options, "path")
            If pathOption IsNot Nothing AndAlso pathOption IsNot JsRuntime.Undef Then
                Dim text = JsRuntime.JsStr(pathOption)
                If text <> "" Then urlPath = text
            End If
            If String.IsNullOrEmpty(urlPath) Then urlPath = "/"
            If Not urlPath.StartsWith("/", StringComparison.Ordinal) Then urlPath = "/" & urlPath

            Dim method = "GET"
            Dim methodOption = getOption(options, "method")
            If methodOption IsNot Nothing AndAlso methodOption IsNot JsRuntime.Undef Then
                Dim text = JsRuntime.JsStr(methodOption).Trim().ToUpperInvariant()
                If text <> "" Then method = text
            End If

            Dim headers = HttpCore.ParseHeaders(getOption(options, "headers"))
            Dim authOption = getOption(options, "auth")
            If authOption IsNot Nothing AndAlso authOption IsNot JsRuntime.Undef AndAlso Not HttpCore.HasHeader(headers, "authorization") Then
                Dim credentials = System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(JsRuntime.JsStr(authOption)))
                HttpCore.AddHeader(headers, "authorization", "Basic " & credentials)
            End If

            Dim timeoutMs = 0
            Dim timeoutOption = getOption(options, "timeout")
            If timeoutOption IsNot Nothing AndAlso timeoutOption IsNot JsRuntime.Undef Then
                Dim value = JsRuntime.JsNum(timeoutOption)
                If value > 0 Then timeoutMs = CInt(value)
            End If
            Dim rejectUnauthorized = True
            Dim tlsOption = getOption(options, "rejectUnauthorized")
            If tlsOption IsNot Nothing AndAlso tlsOption IsNot JsRuntime.Undef Then rejectUnauthorized = JsRuntime.JsTruthy(tlsOption)

            Dim authorityHost = hostName
            If authorityHost.Contains(":") AndAlso Not authorityHost.StartsWith("[", StringComparison.Ordinal) Then authorityHost = "[" & authorityHost & "]"
            Dim authority = authorityHost
            If Not ((protocol = "http" AndAlso port = 80) OrElse (protocol = "https" AndAlso port = 443)) Then
                authority &= ":" & port.ToString(CultureInfo.InvariantCulture)
            End If
            Dim fullUrl = protocol & "://" & authority & urlPath
            Dim check As Uri = Nothing
            If Not Uri.TryCreate(fullUrl, UriKind.Absolute, check) Then
                Throw JsRuntimeException.TypeError("Invalid URL: " & fullUrl)
            End If

            Return New HttpRequestSpec With {
                .Method = method,
                .Url = fullUrl,
                .Host = hostName,
                .Port = port,
                .UrlPath = urlPath,
                .Headers = headers,
                .TimeoutMs = timeoutMs,
                .FollowRedirects = False,
                .RejectUnauthorized = rejectUnauthorized,
                .AutomaticDecompression = False
            }
        End Function

        Private Shared Function splitHostPort(text As String, ByRef parsedPort As Integer) As String
            parsedPort = 0
            If text.StartsWith("[", StringComparison.Ordinal) Then
                Dim close = text.IndexOf("]"c)
                If close > 0 Then
                    Dim host = text.Substring(1, close - 1)
                    If close + 2 <= text.Length AndAlso text(close + 1) = ":"c Then
                        Integer.TryParse(text.Substring(close + 2), NumberStyles.Integer, CultureInfo.InvariantCulture, parsedPort)
                    End If
                    Return host
                End If
            End If
            Dim first = text.IndexOf(":"c)
            If first > 0 AndAlso first = text.LastIndexOf(":"c) Then
                Integer.TryParse(text.Substring(first + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, parsedPort)
                Return text.Substring(0, first)
            End If
            Return text
        End Function

    End Class

    ''' <summary>Minimal event emitter used by Node-style HTTP request/response objects.</summary>
    Friend NotInheritable Class JsEventEmitter

        Private NotInheritable Class Listener
            Public Callback As Object
            Public Once As Boolean
        End Class

        Private ReadOnly listeners As New Dictionary(Of String, List(Of Listener))(StringComparer.Ordinal)

        Public Sub Listen(eventName As String, callback As Object, onceOnly As Boolean)
            If Not JsRuntime.IsJsFunction(callback) Then
                Throw JsRuntimeException.TypeError("event listener must be a function")
            End If
            Dim list As List(Of Listener) = Nothing
            If Not listeners.TryGetValue(eventName, list) Then
                list = New List(Of Listener)()
                listeners(eventName) = list
            End If
            list.Add(New Listener With {.Callback = callback, .Once = onceOnly})
        End Sub

        Public Function Remove(eventName As String, callback As Object) As Boolean
            Dim list As List(Of Listener) = Nothing
            If Not listeners.TryGetValue(eventName, list) Then Return False
            Dim removed = False
            For i = list.Count - 1 To 0 Step -1
                If Object.ReferenceEquals(list(i).Callback, callback) Then
                    list.RemoveAt(i)
                    removed = True
                End If
            Next
            Return removed
        End Function

        Public Function HasListeners(eventName As String) As Boolean
            Dim list As List(Of Listener) = Nothing
            Return listeners.TryGetValue(eventName, list) AndAlso list.Count > 0
        End Function

        Public Sub Emit(eventName As String, ParamArray args() As Object)
            Dim list As List(Of Listener) = Nothing
            If Not listeners.TryGetValue(eventName, list) Then Return

            For Each entry In list.ToArray()
                If entry.Once Then list.Remove(entry)
                JsRuntime.JsInvoke(entry.Callback, If(args, Array.Empty(Of Object)()))
            Next
        End Sub

    End Class

    ''' <summary>Node-style ClientRequest returned by <c>http.request</c> / <c>http.get</c>.</summary>
    Public NotInheritable Class JsHttpClientRequest

        Private ReadOnly spec As HttpRequestSpec
        Private ReadOnly headers As New JsFetchHeaders()
        Private ReadOnly events As New JsEventEmitter()
        Private ReadOnly chunks As New List(Of Byte())()
        Private ReadOnly chunkCallbacks As New List(Of Object)()
        Private timeoutMs As Integer
        Private sent As Boolean
        Private ended As Boolean
        Private aborted As Boolean
        Private destroyed As Boolean
        Private endCallback As Object
        Private pendingResponse As JsHttpIncomingMessage
        Private pendingError As JsHttpError

        Friend Sub New(requestSpec As HttpRequestSpec)
            spec = requestSpec
            timeoutMs = requestSpec.TimeoutMs
            For Each header In requestSpec.Headers
                headers.AppendValue(header.Key, header.Value)
            Next
        End Sub

        Friend Sub AddListener(eventName As String, callback As Object, once As Boolean)
            events.Listen(eventName, callback, once)
            If eventName = "error" AndAlso pendingError IsNot Nothing Then
                deliverError()
            ElseIf eventName = "response" AndAlso pendingResponse IsNot Nothing Then
                deliverResponse()
            End If
        End Sub

        Public Function GetMember(name As String) As Object
            Select Case name
                Case "method" : Return spec.Method
                Case "path" : Return spec.UrlPath
                Case "host" : Return spec.Host
                Case "protocol" : Return spec.Url.Substring(0, spec.Url.IndexOf(":"c) + 1)
                Case "timeout" : Return CDbl(timeoutMs)
                Case "aborted" : Return aborted
                Case "destroyed" : Return destroyed
                Case "finished" : Return ended
                Case "on", "addListener", "once", "off", "removeListener",
                     "write", "end", "setHeader", "getHeader", "getHeaders", "hasHeader", "removeHeader",
                     "setTimeout", "abort", "destroy", "flushHeaders", "toString"
                    Return New BuiltinMethod(Me, name)
                Case Else
                    Return JsRuntime.Undef
            End Select
        End Function

        Public Function Invoke(method As String, args As Object()) As Object
            Dim callback = If(args.Length > 0, args(args.Length - 1), JsRuntime.Undef)
            Select Case method
                Case "on", "addListener"
                    If args.Length < 2 Then Throw JsRuntimeException.TypeError("addListener requires event and callback")
                    AddListener(JsRuntime.JsStr(args(0)), args(1), False)
                    Return Me
                Case "once"
                    If args.Length < 2 Then Throw JsRuntimeException.TypeError("once requires event and callback")
                    AddListener(JsRuntime.JsStr(args(0)), args(1), True)
                    Return Me
                Case "off", "removeListener"
                    If args.Length >= 2 Then events.Remove(JsRuntime.JsStr(args(0)), args(1))
                    Return Me
                Case "setHeader"
                    If args.Length < 2 Then Throw JsRuntimeException.TypeError("setHeader requires a name and value")
                    SetHeaderValue(JsRuntime.JsStr(args(0)), args(1))
                    Return Me
                Case "getHeader"
                    Dim value = headers.Combined(If(args.Length > 0, JsRuntime.JsStr(args(0)), ""))
                    Return If(value Is Nothing, JsRuntime.Undef, CObj(value))
                Case "getHeaders"
                    Return clientHeadersObject()
                Case "hasHeader"
                    Return headers.Has(If(args.Length > 0, JsRuntime.JsStr(args(0)), ""))
                Case "removeHeader"
                    headers.DeleteValue(If(args.Length > 0, JsRuntime.JsStr(args(0)), ""))
                    Return Me
                Case "setTimeout"
                    If args.Length < 1 Then Return Me
                    Dim ms = CInt(JsRuntime.JsNum(args(0)))
                    If ms > 0 Then timeoutMs = ms
                    If args.Length > 1 AndAlso JsRuntime.IsJsFunction(args(1)) Then events.Listen("timeout", args(1), False)
                    Return Me
                Case "write"
                    If args.Length < 1 Then Throw JsRuntimeException.TypeError("write requires a chunk")
                    Dim enc = If(args.Length > 1 AndAlso TypeOf args(1) Is String, CStr(args(1)), Nothing)
                    AppendChunk(args(0), enc)
                    If callback IsNot Nothing AndAlso JsRuntime.IsJsFunction(callback) Then chunkCallbacks.Add(callback)
                    Return True
                Case "end"
                    If ended Then Return Me
                    If args.Length > 0 AndAlso JsRuntime.IsJsFunction(args(0)) Then
                        endCallback = args(0)
                    ElseIf args.Length > 0 Then
                        Dim enc = If(args.Length > 1 AndAlso TypeOf args(1) Is String, CStr(args(1)), Nothing)
                        AppendChunk(args(0), enc)
                        If callback IsNot Nothing AndAlso JsRuntime.IsJsFunction(callback) Then endCallback = callback
                    End If
                    ended = True
                    sendNow()
                    Return Me
                Case "abort"
                    aborted = True
                    events.Emit("abort", Array.Empty(Of Object)())
                    events.Emit("close", Array.Empty(Of Object)())
                    Return Me
                Case "destroy"
                    destroyed = True
                    If args.Length > 0 AndAlso args(0) IsNot Nothing AndAlso args(0) IsNot JsRuntime.Undef AndAlso events.HasListeners("error") Then
                        events.Emit("error", {args(0)})
                    End If
                    events.Emit("close", Array.Empty(Of Object)())
                    Return Me
                Case "flushHeaders"
                    Return Me
                Case "toString"
                    Return Me.ToString()
                Case Else
                    Throw JsRuntimeException.TypeError("ClientRequest." & method & " is not a function")
            End Select
        End Function

        Private Sub SetHeaderValue(name As String, value As Object)
            headers.DeleteValue(name)
            If TypeOf value Is List(Of Object) Then
                For Each item As Object In DirectCast(value, List(Of Object))
                    headers.AppendValue(name, JsRuntime.JsStr(item))
                Next
            Else
                headers.AppendValue(name, JsRuntime.JsStr(value))
            End If
        End Sub

        Private Function clientHeadersObject() As Dictionary(Of String, Object)
            Dim map As New Dictionary(Of String, Object)(StringComparer.Ordinal)
            For Each name In headers.HeaderNames()
                Dim values = headers.GetAll(name)
                If values.Count = 1 Then
                    map(name) = values(0)
                Else
                    Dim list As New List(Of Object)()
                    For Each value In values : list.Add(value) : Next
                    map(name) = list
                End If
            Next
            Return map
        End Function

        Private Sub AppendChunk(value As Object, encoding As String)
            If value Is Nothing OrElse value Is JsRuntime.Undef Then Return
            If TypeOf value Is String Then
                chunks.Add(HttpCore.EncodeChunk(CStr(value), encoding))
                Return
            End If
            If TypeOf value Is BufferInstance Then
                chunks.Add(DirectCast(value, BufferInstance).Data.ToArray())
                Return
            End If
            Dim proxy = TryCast(value, ClrObject)
            Dim target = If(proxy IsNot Nothing, proxy.Target, value)
            If TypeOf target Is JsArrayBuffer Then
                chunks.Add(DirectCast(target, JsArrayBuffer).Data.ToArray())
                Return
            End If
            If TypeOf target Is JsUint8Array Then
                Dim source = DirectCast(target, JsUint8Array)
                Dim bytes(source.length - 1) As Byte
                For i = 0 To source.length - 1 : bytes(i) = CByte(source(i)) : Next
                chunks.Add(bytes)
                Return
            End If
            Throw JsRuntimeException.TypeError("request chunk must be a string, Buffer, ArrayBuffer or Uint8Array")
        End Sub

        Private Function composeBody() As Byte()
            If chunks.Count = 0 Then
                If spec.Method = "POST" OrElse spec.Method = "PUT" OrElse spec.Method = "PATCH" Then
                    Return Array.Empty(Of Byte)()
                End If
                Return Nothing
            End If
            Dim total = 0
            For Each part In chunks : total += part.Length : Next
            Dim body(total - 1) As Byte
            Dim offset = 0
            For Each part In chunks
                If part.Length > 0 Then Array.Copy(part, 0, body, offset, part.Length)
                offset += part.Length
            Next
            Return body
        End Function

        Private Sub sendNow()
            If sent Then Return
            sent = True
            spec.Headers = headers.ToPairs()
            spec.Body = composeBody()
            spec.TimeoutMs = timeoutMs
            spec.FollowRedirects = False
            spec.AutomaticDecompression = False

            Try
                Dim result = HttpCore.Send(spec)
                pendingResponse = New JsHttpIncomingMessage(result)
            Catch ex As HttpFailureException
                pendingError = ex.Error
            Catch ex As Exception
                pendingError = New JsHttpError("Error", ex.Message, "EIO", "request", spec.Host, spec.Port)
            End Try

            events.Emit("finish", Array.Empty(Of Object)())
            If endCallback IsNot Nothing Then JsRuntime.JsInvoke(endCallback, Array.Empty(Of Object)())
            For Each cb In chunkCallbacks
                JsRuntime.JsInvoke(cb, Array.Empty(Of Object)())
            Next

            If pendingError IsNot Nothing Then
                If pendingError.Code = "ETIMEDOUT" Then events.Emit("timeout", Array.Empty(Of Object)())
                If events.HasListeners("error") Then deliverError()
            ElseIf pendingResponse IsNot Nothing Then
                If events.HasListeners("response") Then deliverResponse()
            End If
        End Sub

        Private Sub deliverError()
            Dim err = pendingError
            If err Is Nothing Then Return
            pendingError = Nothing
            events.Emit("error", {err})
            events.Emit("close", Array.Empty(Of Object)())
        End Sub

        Private Sub deliverResponse()
            Dim response = pendingResponse
            If response Is Nothing Then Return
            pendingResponse = Nothing
            events.Emit("response", {response})
            response.FlushBody()
            events.Emit("close", Array.Empty(Of Object)())
        End Sub

        Public Overrides Function ToString() As String
            Return "[object ClientRequest]"
        End Function

    End Class

    ''' <summary>Node-style IncomingMessage with status/headers and data/end events.</summary>
    Public NotInheritable Class JsHttpIncomingMessage

        Private ReadOnly result As HttpResult
        Private ReadOnly events As New JsEventEmitter()
        Private encoding As String
        Private rawHeadersCache As List(Of Object)
        Private headersCache As Dictionary(Of String, Object)
        Private flushed As Boolean
        Private completed As Boolean

        Friend Sub New(source As HttpResult)
            result = source
        End Sub

        Public Function GetMember(name As String) As Object
            Select Case name
                Case "statusCode" : Return CDbl(result.StatusCode)
                Case "statusMessage" : Return result.ReasonPhrase
                Case "headers"
                    If headersCache Is Nothing Then headersCache = HttpCore.ToNodeHeaders(result)
                    Return headersCache
                Case "rawHeaders"
                    If rawHeadersCache Is Nothing Then
                        rawHeadersCache = New List(Of Object)()
                        For Each header In result.Headers
                            rawHeadersCache.Add(header.Key)
                            rawHeadersCache.Add(header.Value)
                        Next
                    End If
                    Return rawHeadersCache
                Case "httpVersion" : Return "1.1"
                Case "url" : Return result.Url
                Case "complete" : Return completed
                Case "on", "addListener", "once", "off", "removeListener", "setEncoding", "resume", "pause", "toString"
                    Return New BuiltinMethod(Me, name)
                Case Else
                    Return JsRuntime.Undef
            End Select
        End Function

        Public Function Invoke(method As String, args As Object()) As Object
            Select Case method
                Case "on", "addListener"
                    If args.Length < 2 Then Throw JsRuntimeException.TypeError("addListener requires event and callback")
                    events.Listen(JsRuntime.JsStr(args(0)), args(1), False)
                    Return Me
                Case "once"
                    If args.Length < 2 Then Throw JsRuntimeException.TypeError("once requires event and callback")
                    events.Listen(JsRuntime.JsStr(args(0)), args(1), True)
                    Return Me
                Case "off", "removeListener"
                    If args.Length >= 2 Then events.Remove(JsRuntime.JsStr(args(0)), args(1))
                    Return Me
                Case "setEncoding"
                    Dim enc = If(args.Length > 0, JsRuntime.JsStr(args(0)), "utf8")
                    HttpCore.DecodeChunk(Array.Empty(Of Byte)(), enc)
                    encoding = enc
                    Return Me
                Case "resume", "pause"
                    Return Me
                Case "toString"
                    Return Me.ToString()
                Case Else
                    Throw JsRuntimeException.TypeError("IncomingMessage." & method & " is not a function")
            End Select
        End Function

        Friend Sub FlushBody()
            If flushed Then Return
            flushed = True
            If result.Bytes IsNot Nothing AndAlso result.Bytes.Length > 0 Then
                Dim chunk As Object
                If String.IsNullOrEmpty(encoding) Then
                    chunk = New BufferInstance(result.Bytes)
                Else
                    chunk = HttpCore.DecodeChunk(result.Bytes, encoding)
                End If
                events.Emit("data", {chunk})
            End If
            completed = True
            events.Emit("end", Array.Empty(Of Object)())
            events.Emit("close", Array.Empty(Of Object)())
        End Sub

        Public Overrides Function ToString() As String
            Return "[object IncomingMessage]"
        End Function

    End Class

End Namespace
