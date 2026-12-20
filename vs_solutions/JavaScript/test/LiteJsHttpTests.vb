Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Sockets
Imports System.Text
Imports System.Threading
Imports Microsoft.VisualBasic.ApplicationServices.VM.JavaScript
Imports Microsoft.VisualBasic.ApplicationServices.VM.JavaScript.Runtime
Imports Xunit

''' <summary>
''' End-to-end tests for browser-style fetch and Node-style http/https modules,
''' exercised against a local loopback TCP server.
''' </summary>
Public Class LiteJsHttpTests

    Private Shared Function run(script As String) As String()
        Dim io As ScriptIO = New LogTextIO()
        Dim engine As New Interpreter(io)
        engine.Run(Parser.Parse(script))
        Return DirectCast(io, LogTextIO).Lines.ToArray()
    End Function

    <Fact>
    Public Sub FetchGetHeadersAndJson()
        Using server As New HttpTestServer()
            Dim lines = run(<js><![CDATA[
(async function () {
    const h = new Headers({ "X-Test": "yes" });
    h.append("X-Other", "two");
    const r = await fetch("__BASE__/json?q=1", { headers: h });
    console.log("fetch:" + r.status + ":" + r.ok + ":" + r.headers.get("content-type") + ":" + h.has("x-other"));
    const data = await r.json();
    console.log("data:" + data.method + ":" + data.path + ":" + data.xTest);
})();
]]></js>.Value.Replace("__BASE__", server.BaseUrl))
            Assert.Contains(lines, Function(l) l = "fetch:200:true:application/json; charset=utf-8:true")
            Assert.Contains(lines, Function(l) l = "data:GET:/json?q=1:yes")
        End Using
    End Sub

    <Fact>
    Public Sub FetchPostStringAndBuffer()
        Using server As New HttpTestServer()
            Dim lines = run(<js><![CDATA[
(async function () {
    const r = await fetch("__BASE__/json", { method: "POST", headers: { "X-Test": "post" }, body: "hello" });
    const d = await r.json();
    console.log("post:" + d.method + ":" + d.body + ":" + d.xTest + ":" + d.contentType.startsWith("text/plain"));
    const r2 = await fetch("__BASE__/json", { method: "PUT", body: Buffer.from("buf-body", "utf8") });
    const d2 = await r2.json();
    console.log("buffer:" + d2.method + ":" + d2.body);
})();
]]></js>.Value.Replace("__BASE__", server.BaseUrl))
            Assert.Contains(lines, Function(l) l = "post:POST:hello:post:true")
            Assert.Contains(lines, Function(l) l = "buffer:PUT:buf-body")
        End Using
    End Sub

    <Fact>
    Public Sub FetchStatusRedirectCookieAndBinary()
        Using server As New HttpTestServer()
            Dim lines = run(<js><![CDATA[
(async function () {
    const missing = await fetch("__BASE__/status404");
    console.log("404:" + missing.status + ":" + missing.ok + ":" + (await missing.text()));
    const follow = await fetch("__BASE__/redirect");
    console.log("follow:" + follow.status + ":" + follow.redirected + ":" + follow.url.endsWith("/json"));
    const manual = await fetch("__BASE__/redirect", { redirect: "manual" });
    console.log("manual:" + manual.status + ":" + manual.headers.get("location"));
    try { await fetch("__BASE__/redirect", { redirect: "error" }); } catch (e) { console.log("redirect-error:" + e.name + ":" + e.code); }
    const cookies = await fetch("__BASE__/cookies");
    const setCookies = cookies.headers.getSetCookie();
    console.log("cookies:" + setCookies.length + ":" + setCookies[0] + ":" + setCookies[1]);
    const bin = await fetch("__BASE__/binary");
    const buf = await bin.arrayBuffer();
    const view = new Uint8Array(buf);
    console.log("bin:" + buf.byteLength + ":" + view[0] + ":" + view[3]);
    const reuse = await bin.text().catch(e => e.name);
    console.log("reuse:" + reuse);
})();
]]></js>.Value.Replace("__BASE__", server.BaseUrl))
            Assert.Contains(lines, Function(l) l = "404:404:false:missing")
            Assert.Contains(lines, Function(l) l = "follow:200:true:true")
            Assert.Contains(lines, Function(l) l = "manual:302:/json")
            Assert.Contains(lines, Function(l) l = "redirect-error:TypeError:ERR_REDIRECT")
            Assert.Contains(lines, Function(l) l = "cookies:2:a=1; Path=/:b=2; Path=/")
            Assert.Contains(lines, Function(l) l = "bin:4:0:255")
            Assert.Contains(lines, Function(l) l = "reuse:TypeError")
        End Using
    End Sub

    <Fact>
    Public Sub FetchNetworkAndUrlErrorsRejectWithTypeError()
        Using server As New HttpTestServer()
            Dim closedPort = HttpTestServer.closedPort()
            Dim lines = run(<js><![CDATA[
(async function () {
    try { await fetch("http://127.0.0.1:__CLOSED__/x"); }
    catch (e) { console.log("net:" + e.name + ":" + e.code + ":" + e.message.startsWith("fetch failed:")); }
    try { await fetch("not-a-url"); }
    catch (e) { console.log("bad:" + e.name + ":" + e.code); }
})();
]]></js>.Value.Replace("__CLOSED__", closedPort.ToString()))
            Assert.Contains(lines, Function(l) l = "net:TypeError:ECONNREFUSED:true")
            Assert.Contains(lines, Function(l) l = "bad:TypeError:ERR_INVALID_URL")
        End Using
    End Sub

    <Fact>
    Public Sub NodeHttpGetEventsAndHeaders()
        Using server As New HttpTestServer()
            Dim lines = run(<js><![CDATA[
const req = http.get("__BASE__/json?from=node", { headers: { "X-Test": "node" } }, function (res) {
    console.log("res:" + res.statusCode + ":" + res.statusMessage + ":" + res.headers["content-type"]);
    res.setEncoding("utf8");
    let body = "";
    res.on("data", chunk => { body += chunk; });
    res.on("end", () => {
        const data = JSON.parse(body);
        console.log("body:" + data.method + ":" + data.path + ":" + data.xTest);
    });
});
req.on("error", err => console.log("req-error:" + err.code));
]]></js>.Value.Replace("__BASE__", server.BaseUrl))
            Assert.Contains(lines, Function(l) l = "res:200:OK:application/json; charset=utf-8")
            Assert.Contains(lines, Function(l) l = "body:GET:/json?from=node:node")
            Assert.DoesNotContain(lines, Function(l) l.StartsWith("req-error:"))
        End Using
    End Sub

    <Fact>
    Public Sub NodeHttpRequestWritesChunksAndReadsBinaryChunks()
        Using server As New HttpTestServer()
            Dim lines = run(<js><![CDATA[
const req = http.request({
    hostname: "127.0.0.1",
    port: __PORT__,
    path: "/json",
    method: "POST",
    headers: { "X-Test": "np" },
    timeout: 5000
}, function (res) {
    let body = "";
    res.setEncoding("utf8");
    res.on("data", chunk => { body += chunk; });
    res.on("end", () => {
        const d = JSON.parse(body);
        console.log("np:" + d.method + ":" + d.body + ":" + d.xTest);
    });
});
req.write("abc-");
req.end("def");
]]></js>.Value.Replace("__PORT__", server.Port.ToString()))
            Assert.Contains(lines, Function(l) l = "np:POST:abc-def:np")
        End Using
    End Sub

    <Fact>
    Public Sub NodeHttpRedirectErrorAndConstants()
        Using server As New HttpTestServer()
            Dim closedPort = HttpTestServer.closedPort()
            Dim lines = run(<js><![CDATA[
http.get("__BASE__/redirect", res => {
    console.log("redirect:" + res.statusCode + ":" + res.headers.location);
    res.on("end", () => console.log("redirect-end"));
});
const bad = http.get({ hostname: "127.0.0.1", port: __CLOSED__, path: "/" }, res => console.log("never"));
bad.on("error", err => console.log("error:" + err.code + ":" + err.syscall + ":" + (err.port === __CLOSED__)));
console.log("const:" + (http.STATUS_CODES[404] === "Not Found") + ":" + http.METHODS.includes("POST") + ":" + typeof https.get);
]]></js>.Value.Replace("__BASE__", server.BaseUrl).Replace("__CLOSED__", closedPort.ToString()))
            Assert.Contains(lines, Function(l) l = "redirect:302:/json")
            Assert.Contains(lines, Function(l) l = "redirect-end")
            Assert.Contains(lines, Function(l) l = "error:ECONNREFUSED:connect:true")
            Assert.Contains(lines, Function(l) l = "const:true:true:function")
            Assert.DoesNotContain(lines, Function(l) l = "never")
        End Using
    End Sub

    <Fact>
    Public Sub FailedAsyncHttpTestSurfacesAsUnhandledRejection()
        Dim ex = Assert.Throws(Of JsRuntimeException)(Sub()
                                                         run(<js><![CDATA[
(async function () {
    await Promise.resolve();
    throw new Error("async assertion failed");
})();
]]></js>.Value)
                                                     End Sub)
        Assert.Contains("Unhandled promise rejection", ex.Message)
        Assert.Contains("async assertion failed", ex.Message)

        Dim lines = run(<js><![CDATA[
(async function () {
    try { await fetch("bad url"); }
    catch (e) { console.log("handled:" + e.name); }
})();
]]></js>.Value)
        Assert.Contains(lines, Function(l) l = "handled:TypeError")
    End Sub

    <Fact>
    Public Sub CodegenKnowsHttpGlobals()
        Dim src = "var x = typeof fetch + typeof Headers + typeof http.get + typeof https.get + typeof ArrayBuffer + typeof Uint8Array;"
        Dim generated = New CodeGenerator().Generate(Parser.Parse(src), "GenHttpGlobals")
        Assert.Contains("JsRuntime.HttpBuiltin", generated)
        Assert.Contains("JsRuntime.HttpsBuiltin", generated)
        Assert.Contains("JsRuntime.ArrayBufferBuiltin", generated)
        Assert.Contains("JsRuntime.Uint8ArrayBuiltin", generated)
        Assert.Contains("""fetch""", generated)
        Assert.Contains("""Headers""", generated)
    End Sub

End Class

''' <summary>Small loopback HTTP/1.1 server used by the HTTP client API tests.</summary>
Public NotInheritable Class HttpTestServer
    Implements IDisposable

    Private ReadOnly listener As TcpListener
    Private ReadOnly thread As Thread
    Private disposed As Boolean

    Public ReadOnly Port As Integer
    Public ReadOnly BaseUrl As String

    Public Sub New()
        listener = New TcpListener(IPAddress.Loopback, 0)
        listener.Start()
        Port = DirectCast(listener.LocalEndpoint, IPEndPoint).Port
        BaseUrl = "http://127.0.0.1:" & Port
        thread = New Thread(AddressOf acceptLoop) With {.IsBackground = True}
        thread.Start()
    End Sub

    Public Shared Function closedPort() As Integer
        Dim probe As New TcpListener(IPAddress.Loopback, 0)
        probe.Start()
        Dim port = DirectCast(probe.LocalEndpoint, IPEndPoint).Port
        probe.Stop()
        Return port
    End Function

    Private Sub acceptLoop()
        While Not disposed
            Try
                Dim client = listener.AcceptTcpClient()
                Using client
                    Try
                        handle(client.GetStream())
                    Catch
                    End Try
                End Using
            Catch ex As SocketException
                Exit While
            Catch ex As ObjectDisposedException
                Exit While
            Catch ex As InvalidOperationException
                Exit While
            End Try
        End While
    End Sub

    Private Sub handle(stream As NetworkStream)
        Dim headerBytes As New List(Of Byte)()
        Dim one(0) As Byte
        Dim matched = 0
        While matched < 4
            If stream.Read(one, 0, 1) <= 0 Then Return
            headerBytes.Add(one(0))
            If (one(0) = 13 AndAlso (matched = 0 OrElse matched = 2)) OrElse
               (one(0) = 10 AndAlso (matched = 1 OrElse matched = 3)) Then
                matched += 1
            Else
                matched = 0
            End If
        End While

        Dim headerText = Encoding.ASCII.GetString(headerBytes.ToArray())
        Dim lines = headerText.Split({vbCrLf}, StringSplitOptions.RemoveEmptyEntries)
        Dim requestLine = lines(0).Split(" "c, StringSplitOptions.RemoveEmptyEntries)
        Dim method = requestLine(0)
        Dim target = requestLine(1)

        Dim headers As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For i = 1 To lines.Length - 1
            Dim colon = lines(i).IndexOf(":"c)
            If colon > 0 Then headers(lines(i).Substring(0, colon).Trim()) = lines(i).Substring(colon + 1).Trim()
        Next

        Dim contentLength = 0
        If headers.ContainsKey("content-length") Then Integer.TryParse(headers("content-length"), contentLength)
        Dim bodyBytes(contentLength - 1) As Byte
        Dim read = 0
        While read < contentLength
            Dim n = stream.Read(bodyBytes, read, contentLength - read)
            If n <= 0 Then Exit While
            read += n
        End While
        Dim bodyText = If(contentLength > 0, Encoding.UTF8.GetString(bodyBytes, 0, read), "")

        Dim status = "200 OK"
        Dim contentType = "application/json; charset=utf-8"
        Dim extra As New List(Of String)()
        Dim bytes As Byte()

        Select Case target.Split("?"c)(0)
            Case "/status404"
                status = "404 Not Found"
                contentType = "text/plain; charset=utf-8"
                bytes = Encoding.UTF8.GetBytes("missing")
            Case "/redirect"
                status = "302 Found"
                contentType = "text/plain; charset=utf-8"
                extra.Add("Location: /json")
                bytes = Array.Empty(Of Byte)()
            Case "/cookies"
                contentType = "text/plain; charset=utf-8"
                extra.Add("Set-Cookie: a=1; Path=/")
                extra.Add("Set-Cookie: b=2; Path=/")
                bytes = Encoding.UTF8.GetBytes("cookies")
            Case "/binary"
                contentType = "application/octet-stream"
                bytes = New Byte() {0, 1, 2, 255}
            Case Else
                Dim xTest = If(headers.ContainsKey("x-test"), headers("x-test"), "")
                Dim requestContentType = If(headers.ContainsKey("content-type"), headers("content-type"), "")
                Dim json = "{""method"":""" & jsonEscape(method) & """,""path"":""" & jsonEscape(target) &
                           """,""body"":""" & jsonEscape(bodyText) & """,""xTest"":""" & jsonEscape(xTest) &
                           """,""contentType"":""" & jsonEscape(requestContentType) & """}"
                bytes = Encoding.UTF8.GetBytes(json)
        End Select

        Dim head As New StringBuilder()
        head.Append("HTTP/1.1 ").Append(status).Append(vbCrLf)
        head.Append("Content-Type: ").Append(contentType).Append(vbCrLf)
        For Each line In extra : head.Append(line).Append(vbCrLf) : Next
        head.Append("Content-Length: ").Append(bytes.Length).Append(vbCrLf)
        head.Append("Connection: close").Append(vbCrLf)
        head.Append(vbCrLf)

        Dim headBytes = Encoding.ASCII.GetBytes(head.ToString())
        stream.Write(headBytes, 0, headBytes.Length)
        If bytes.Length > 0 Then stream.Write(bytes, 0, bytes.Length)
        stream.Flush()
    End Sub

    Private Shared Function jsonEscape(value As String) As String
        Return If(value, "").Replace("\", "\\").Replace("""", "\""").Replace(vbCr, "\r").Replace(vbLf, "\n")
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If disposed Then Return
        disposed = True
        Try
            listener.Stop()
        Catch
        End Try
        Try
            thread.Join(1000)
        Catch
        End Try
    End Sub

End Class
