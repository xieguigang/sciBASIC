' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\Hub\HubFileInfo.vb
' /********************************************************************************/

Namespace Hub

    ''' <summary>Hub 仓库树 API 中 LFS 文件的信息。</summary>
    Public Class HubLfsInfo

        ''' <summary>LFS 对象的 SHA256。</summary>
        Public Property oid As String

        ''' <summary>字节数。</summary>
        Public Property size As Long

        ''' <summary>LFS 指针文件自身的字节数。</summary>
        Public Property pointer_size As Long

    End Class

    ''' <summary>
    ''' Hub 仓库树 API 中一个条目的信息。
    ''' </summary>
    ''' <remarks>JSON 中未列出的字段（如 <c>lastCommit</c>、<c>security</c>）会被忽略。</remarks>
    Public Class HubFileInfo

        ''' <summary>仓库内的相对路径。</summary>
        Public Property path As String

        ''' <summary>条目类型：<c>file</c> 或 <c>directory</c>。</summary>
        Public Property [type] As String

        ''' <summary>字节数。</summary>
        Public Property size As Long

        ''' <summary>普通文件的 git blob SHA1。</summary>
        Public Property oid As String

        ''' <summary>LFS 文件信息；普通文件为 <c>Nothing</c>。</summary>
        Public Property lfs As HubLfsInfo

        ''' <summary>是否为文件条目。</summary>
        Public ReadOnly Property IsFile As Boolean
            Get
                Return String.Equals([type], "file", StringComparison.OrdinalIgnoreCase)
            End Get
        End Property

    End Class

End Namespace
