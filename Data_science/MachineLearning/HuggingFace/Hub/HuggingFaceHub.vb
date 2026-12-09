' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\Hub\HuggingFaceHub.vb
' /********************************************************************************/

Imports System.Globalization
Imports System.IO
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports Microsoft.VisualBasic.Data.Repository
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.Net.Http
Imports Microsoft.VisualBasic.Serialization.JSON
Imports IOPath = System.IO.Path

Namespace Hub

    ''' <summary>
    ''' Hugging Face Hub 的只读客户端：列举仓库文件、下载文件与快照，并读取远程 safetensors 头部。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 下载使用 <c>HttpClientFactory.Client</c> 的统一代理/UA 设置，先写 <c>.part</c> 临时文件，
    ''' 校验大小与哈希后原子改名；命中缓存且校验通过时直接返回缓存路径。
    ''' </para>
    ''' <para>
    ''' 缓存按仓库与 revision 分目录，调用方不应原地修改缓存中的文件（与 Python 的
    ''' <c>hf_hub_download</c> 语义一致）。本模块不支持上传，也不执行仓库内的自定义代码。
    ''' </para>
    ''' </remarks>
    Public Class HuggingFaceHub

        ''' <summary>Hub 站点根目录。</summary>
        Public Const HubBase As String = "https://huggingface.co"

        Private ReadOnly m_token As String
        Private ReadOnly m_cacheRoot As String

        ''' <summary>创建客户端；token 缺省从 <c>HF_TOKEN</c> 环境变量读取。</summary>
        Public Sub New(Optional token As String = Nothing, Optional cacheRoot As String = Nothing)
            m_token = If(token, Environment.GetEnvironmentVariable("HF_TOKEN"))
            m_cacheRoot = If(cacheRoot, DefaultCacheRoot())
        End Sub

        ''' <summary>本地缓存根目录。</summary>
        Public ReadOnly Property CacheRoot As String
            Get
                Return m_cacheRoot
            End Get
        End Property

        ''' <summary>递归列举模型仓库中的全部条目。</summary>
        Public Iterator Function ListFiles(repoId As String, Optional revision As String = "main") As IEnumerable(Of HubFileInfo)
            Call ValidateRepoId(repoId)
            Dim url As String = $"{HubBase}/api/models/{repoId}/tree/{Uri.EscapeDataString(If(revision, "main"))}?recursive=true"

            While Not String.IsNullOrEmpty(url)
                Dim pageUrl As String = url
                Dim page As List(Of HubFileInfo) = Nothing

                Using request As New HttpRequestMessage(HttpMethod.Get, pageUrl)
                    Call AddAuth(request)

                    Dim response As HttpResponseMessage = Nothing

                    Try
                        response = HttpClientFactory.Client.SendAsync(request).GetAwaiter().GetResult()
                        Call response.EnsureSuccessStatusCode()
                        Dim text As String = response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                        page = text.LoadJSON(Of List(Of HubFileInfo))()
                        url = NextLink(response)
                    Catch ex As HttpRequestException
                        Throw New IOException($"列举 Hugging Face 仓库 '{repoId}' 失败：{ex.Message}", ex)
                    Catch ex As TaskCanceledException
                        Throw New IOException($"列举 Hugging Face 仓库 '{repoId}' 超时：{ex.Message}", ex)
                    Finally
                        If response IsNot Nothing Then
                            Call response.Dispose()
                        End If
                    End Try
                End Using

                If page IsNot Nothing Then
                    For Each item As HubFileInfo In page
                        Yield item
                    Next
                End If
            End While
        End Function

        ''' <summary>下载单个文件，返回本地缓存路径。</summary>
        Public Function DownloadFile(repoId As String, path As String,
                                     Optional revision As String = "main",
                                     Optional targetDir As String = Nothing) As String
            Dim info As HubFileInfo = FindFile(repoId, path, revision)

            If info Is Nothing OrElse Not info.IsFile Then
                Throw New FileNotFoundException($"仓库 '{repoId}' 中不存在文件 '{path}'（revision={revision}）")
            End If

            Return DownloadFile(repoId, info, revision, targetDir)
        End Function

        ''' <summary>
        ''' 下载整个快照（可按通配符过滤），返回下载到的本地文件路径。
        ''' </summary>
        ''' <param name="allowPatterns">允许的模式，例如 <c>*.json</c>、<c>tokenizer*</c>、<c>*.safetensors</c>；为空表示全部。</param>
        Public Function DownloadSnapshot(repoId As String, revision As String, targetDir As String,
                                         allowPatterns As String(),
                                         Optional denyPatterns As String() = Nothing) As String()
            If String.IsNullOrEmpty(targetDir) Then
                Throw New ArgumentException("快照目标目录不能为空", NameOf(targetDir))
            End If

            Dim allow As String() = If(allowPatterns, New String() {})
            Dim deny As String() = If(denyPatterns, New String() {})
            Dim paths As New List(Of String)()

            For Each info As HubFileInfo In ListFiles(repoId, revision)
                If Not info.IsFile Then
                    Continue For
                End If

                If allow.Length > 0 AndAlso Not allow.Any(Function(p) Matches(info.path, p)) Then
                    Continue For
                End If

                If deny.Any(Function(p) Matches(info.path, p)) Then
                    Continue For
                End If

                Call paths.Add(DownloadFile(repoId, info, revision, targetDir))
            Next

            Return paths.ToArray()
        End Function

        ''' <summary>
        ''' 只读取远程 safetensors 的头部：两次 HTTP Range 请求，不下载权重。
        ''' </summary>
        Public Function ReadSafeTensorHeader(repoId As String, path As String, Optional revision As String = "main") As SafeTensorHeader
            Dim url As String = ResolveUrl(repoId, revision, path)
            Dim prefix As Byte() = DownloadRange(url, 0, SafeTensorFile.HeaderLengthSize - 1)
            Dim length As Long = SafeTensorFile.ReadHeaderLength(prefix)
            Dim headerBytes As Byte() = DownloadRange(url, SafeTensorFile.HeaderLengthSize,
                                                      SafeTensorFile.HeaderLengthSize + length - 1)
            Dim combined As Byte() = New Byte(SafeTensorFile.HeaderLengthSize + length - 1) {}
            Call Array.Copy(prefix, 0, combined, 0, prefix.Length)
            Call Array.Copy(headerBytes, 0, combined, prefix.Length, headerBytes.Length)

            Return SafeTensorFile.ReadHeaderRange(combined)
        End Function

        Private Function FindFile(repoId As String, path As String, revision As String) As HubFileInfo
            For Each info As HubFileInfo In ListFiles(repoId, revision)
                If String.Equals(info.path, path, StringComparison.OrdinalIgnoreCase) Then
                    Return info
                End If
            Next

            Return Nothing
        End Function

        Private Function DownloadFile(repoId As String, info As HubFileInfo, revision As String, targetDir As String) As String
            Dim root As String = If(targetDir, CacheDirectory(repoId, revision))
            Dim localPath As String = ResolveLocalPath(root, info.path)
            Dim useLfs As Boolean = info.lfs IsNot Nothing AndAlso Not String.IsNullOrEmpty(info.lfs.oid)
            Dim expectedHash As String = If(useLfs, info.lfs.oid, info.oid)

            If File.Exists(localPath) AndAlso New FileInfo(localPath).Length = info.size Then
                If String.IsNullOrEmpty(expectedHash) OrElse VerifyDownload(localPath, expectedHash, useLfs) Then
                    Return localPath
                End If
            End If

            Dim folder As String = IOPath.GetDirectoryName(localPath)

            If Not String.IsNullOrEmpty(folder) AndAlso Not Directory.Exists(folder) Then
                Call Directory.CreateDirectory(folder)
            End If

            Dim part As String = localPath & ".part"
            Dim url As String = ResolveUrl(repoId, revision, info.path)
            Dim written As Long = 0

            Try
                Using request As New HttpRequestMessage(HttpMethod.Get, url)
                    Call AddAuth(request)

                    Using response As HttpResponseMessage = HttpClientFactory.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()
                        Call response.EnsureSuccessStatusCode()

                        Using source As Stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
                            Using target As New FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920)
                                Call source.CopyTo(target, 81920)
                                written = target.Length
                            End Using
                        End Using
                    End Using
                End Using

                If info.size > 0 AndAlso written <> info.size Then
                    Throw New IOException($"下载 '{info.path}' 的大小不符：期望 {info.size}，实际 {written}")
                End If

                If Not String.IsNullOrEmpty(expectedHash) AndAlso Not VerifyDownload(part, expectedHash, useLfs) Then
                    Throw New IOException($"下载 '{info.path}' 的哈希校验失败：期望 {expectedHash}")
                End If

                Call File.Move(part, localPath, overwrite:=True)

                Return localPath
            Catch ex As HttpRequestException
                Call TryDelete(part)
                Throw New IOException($"下载 Hugging Face 文件 '{repoId}/{info.path}' 失败：{ex.Message}", ex)
            Catch ex As TaskCanceledException
                Call TryDelete(part)
                Throw New IOException($"下载 Hugging Face 文件 '{repoId}/{info.path}' 超时：{ex.Message}", ex)
            Catch ex As IOException
                Call TryDelete(part)
                Throw
            End Try
        End Function

        Private Function DownloadRange(url As String, start As Long, finish As Long) As Byte()
            Using request As New HttpRequestMessage(HttpMethod.Get, url)
                Call AddAuth(request)
                request.Headers.Range = New RangeHeaderValue(start, finish)

                Using response As HttpResponseMessage = HttpClientFactory.Client.SendAsync(request).GetAwaiter().GetResult()
                    Call response.EnsureSuccessStatusCode()

                    Return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
                End Using
            End Using
        End Function

        Private Sub AddAuth(request As HttpRequestMessage)
            If String.IsNullOrEmpty(m_token) Then
                Return
            End If

            request.Headers.Authorization = New AuthenticationHeaderValue("Bearer", m_token)
        End Sub

        Private Function ResolveUrl(repoId As String, revision As String, path As String) As String
            Call ValidateRepoId(repoId)

            If String.IsNullOrEmpty(path) OrElse path.Contains("..") Then
                Throw New ArgumentException($"非法的仓库文件路径：'{path}'", NameOf(path))
            End If

            Dim encodedPath As String = String.Join("/", path.Split("/"c).Select(Function(s) Uri.EscapeDataString(s)))

            Return $"{HubBase}/{repoId}/resolve/{Uri.EscapeDataString(If(revision, "main"))}/{encodedPath}"
        End Function

        Private Function ResolveLocalPath(root As String, relative As String) As String
            Dim normalized As String = relative.Replace("/"c, IOPath.DirectorySeparatorChar)

            If IOPath.IsPathRooted(normalized) OrElse normalized.Contains("..") Then
                Throw New IOException($"非法的仓库文件路径：'{relative}'")
            End If

            Return IOPath.GetFullPath(IOPath.Combine(root, normalized))
        End Function

        ''' <summary>计算某个仓库 revision 的本地缓存快照目录。</summary>
        Public Function CacheDirectory(repoId As String, revision As String) As String
            Dim segments As String() = repoId.Split("/"c)
            Dim folder As String = "models--" & String.Join("--", segments)
            Dim safeRevision As String = revision

            For Each c As Char In IOPath.GetInvalidFileNameChars()
                safeRevision = safeRevision.Replace(c, "_"c)
            Next

            Return IOPath.Combine(m_cacheRoot, folder, "snapshots", safeRevision)
        End Function

        Private Shared Function DefaultCacheRoot() As String
            Dim hfHome As String = Environment.GetEnvironmentVariable("HF_HOME")

            If Not String.IsNullOrEmpty(hfHome) Then
                Return IOPath.Combine(hfHome, "hub")
            End If

            Return IOPath.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "huggingface", "hub")
        End Function

        Private Shared Function NextLink(response As HttpResponseMessage) As String
            Dim values As IEnumerable(Of String) = Nothing

            If Not response.Headers.TryGetValues("Link", values) Then
                Return Nothing
            End If

            For Each header As String In values
                For Each part As String In header.Split(","c)
                    If part.Contains("rel=""next""") Then
                        Dim left As Integer = part.IndexOf("<"c)
                        Dim right As Integer = part.IndexOf(">"c)

                        If left >= 0 AndAlso right > left Then
                            Return part.Substring(left + 1, right - left - 1)
                        End If
                    End If
                Next
            Next

            Return Nothing
        End Function

        Private Shared Function Matches(path As String, pattern As String) As Boolean
            Dim expression As String = "^" & Regex.Escape(pattern).Replace("\*", ".*").Replace("\?", ".") & "$"

            Return Regex.IsMatch(path, expression, RegexOptions.IgnoreCase)
        End Function

        Private Shared Function VerifyDownload(path As String, expected As String, useLfs As Boolean) As Boolean
            If useLfs Then
                Return String.Equals(FileHashCheckSum.ComputeHash(path, FileHashCheckSum.HashType.SHA256),
                                     expected, StringComparison.OrdinalIgnoreCase)
            End If

            Return VerifyGitBlobHash(path, expected)
        End Function

        ''' <summary>
        ''' Hub 对普通文件给出的 oid 是 git blob SHA1，即 SHA1("blob " + 字节数 + NUL + 文件内容)，
        ''' 而不是裸文件的 SHA1，这里按 git 规范计算。
        ''' </summary>
        Private Shared Function VerifyGitBlobHash(path As String, expected As String) As Boolean
            Dim length As Long = New FileInfo(path).Length
            Dim header As Byte() = Encoding.ASCII.GetBytes(
                "blob " & length.ToString(CultureInfo.InvariantCulture) & ChrW(0))

            Using hash As IncrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1)
                Call hash.AppendData(header)

                Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920)
                    Dim buffer As Byte() = New Byte(81919) {}

                    While True
                        Dim read As Integer = stream.Read(buffer, 0, buffer.Length)

                        If read <= 0 Then
                            Exit While
                        End If

                        Call hash.AppendData(buffer, 0, read)
                    End While
                End Using

                Dim actual As String = BitConverter.ToString(hash.GetHashAndReset()).Replace("-", "")

                Return String.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)
            End Using
        End Function

        Private Shared Sub TryDelete(path As String)
            Try
                If File.Exists(path) Then
                    Call File.Delete(path)
                End If
            Catch
                ' 清理临时文件失败不应掩盖原始异常
            End Try
        End Sub

        Private Shared Sub ValidateRepoId(repoId As String)
            If String.IsNullOrWhiteSpace(repoId) OrElse Not repoId.Contains("/"c) OrElse repoId.Contains("..") Then
                Throw New ArgumentException($"非法的仓库 ID：'{repoId}'（应为 owner/name）", NameOf(repoId))
            End If
        End Sub

    End Class

End Namespace
