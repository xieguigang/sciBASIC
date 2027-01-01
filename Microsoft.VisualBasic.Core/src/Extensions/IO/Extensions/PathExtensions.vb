#Region "Microsoft.VisualBasic::e0d4226fe2338f05cca999581a2156c0, Microsoft.VisualBasic.Core\src\Extensions\IO\Extensions\PathExtensions.vb"

    ' Author:
    ' 
    '       asuka (amethyst.asuka@gcmodeller.org)
    '       xie (genetics@smrucc.org)
    '       xieguigang (xie.guigang@live.com)
    ' 
    ' Copyright (c) 2018 GPL3 Licensed
    ' 
    ' 
    ' GNU GENERAL PUBLIC LICENSE (GPL3)
    ' 
    ' 
    ' This program is free software: you can redistribute it and/or modify
    ' it under the terms of the GNU General Public License as published by
    ' the Free Software Foundation, either version 3 of the License, or
    ' (at your option) any later version.
    ' 
    ' This program is distributed in the hope that it will be useful,
    ' but WITHOUT ANY WARRANTY; without even the implied warranty of
    ' MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    ' GNU General Public License for more details.
    ' 
    ' You should have received a copy of the GNU General Public License
    ' along with this program. If not, see <http://www.gnu.org/licenses/>.



    ' /********************************************************************************/

    ' Summaries:


    ' Code Statistics:

    '   Total Lines: 1134
    '    Code Lines: 642 (56.61%)
    ' Comment Lines: 373 (32.89%)
    '    - Xml Docs: 83.91%
    ' 
    '   Blank Lines: 119 (10.49%)
    '     File Size: 44.51 KB


    ' Module PathExtensions
    ' 
    '     Function: (+2 Overloads) BaseName, ChangeSuffix, CheckUNCNetworkPath, DeleteFile, DIR
    '               DirectoryExists, DirectoryName, EnumerateFiles, (+2 Overloads) ExtensionSuffix, FileCopy
    '               FileExists, FileLength, FileMove, FileName, FileOpened
    '               GetDirectoryFullPath, GetFullPath, ListDirectory, ListFiles, Long2Short
    '               MakeDir, (+2 Overloads) NormalizePathString, ParentDirName, ParentPath, ParentPathInternal
    '               PathCombine, PathIllegal, ReadDirectory, (+2 Overloads) RelativePath, SafeCopyTo
    '               SplitPath, TheFile, ToDIR_URL, ToFileURL, TrimDIR
    '               TrimSuffix, UnixPath
    ' 
    '     Private Function: AvoidReservedName, BuildInvalidChars, BuildReservedDeviceNames
    '                       CollapseNiceName, SanitizeCore, TruncateFileName, TrimInvalidTail
    ' 
    ' /********************************************************************************/

#End Region

Imports System.IO
Imports System.Math
Imports System.Reflection
Imports System.Runtime.CompilerServices
Imports System.Text
Imports Microsoft.VisualBasic.CommandLine.Reflection
Imports Microsoft.VisualBasic.FileIO
Imports Microsoft.VisualBasic.Language.Default
Imports Microsoft.VisualBasic.Language.UnixBash
Imports Microsoft.VisualBasic.Linq
Imports Microsoft.VisualBasic.Linq.Extensions
Imports Microsoft.VisualBasic.Scripting.MetaData
Imports ASCII = Microsoft.VisualBasic.Text.ASCII

''' <summary>
''' Search the path from a specific keyword.(通过关键词来推测路径)
''' </summary>
''' <remarks></remarks>
<Package("Program.Path.Search", Description:="A utility tools for searching a specific file of its path on the file system more easily.")>
Public Module PathExtensions

    ''' <summary>
    ''' 修改路径字符串之中的文件名后缀拓展名为<paramref name="newSuffix"/>指定的值。<paramref name="newSuffix"/>不需要添加小数点
    ''' </summary>
    ''' <param name="path$"></param>
    ''' <param name="newSuffix$">新的文件拓展名，这个拓展名不带有小数点，例如需要修改为*.csv，则直接赋值csv即可</param>
    ''' <returns></returns>
    ''' 
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function ChangeSuffix(path$, newSuffix$) As String
        Return path.TrimSuffix & "." & newSuffix.Trim("."c, "*"c)
    End Function

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function SplitPath(path As String) As String()
        Return path.Replace("/"c, "\"c) _
                   .StringReplace("\\{2,}", "\") _
                   .Trim("\"c) _
                   .Split("\"c)
    End Function

    ''' <summary>
    ''' Execute file delete
    ''' </summary>
    ''' <param name="path">The file path or the directory path.</param>
    ''' <param name="throwEx"></param>
    ''' <param name="strictFile">
    ''' this function is not allowed for delete a directory by default.
    ''' </param>
    ''' <returns></returns>
    <Extension>
    Public Function DeleteFile(path$,
                               Optional throwEx As Boolean = False,
                               Optional strictFile As Boolean = True,
                               Optional verbose As Action(Of Object) = Nothing) As Boolean
        Try
            If verbose Is Nothing Then
                verbose = AddressOf App.DoNothing
            End If

            ' 20250505
            ' fix error of the windows UI on linux platform
            ' 
            ' System.PlatformNotSupportedException: UI not available for copy or move
            '   at Microsoft.VisualBasic.FileIO.FileSystem.ShellDelete(String FullPath, UIOptionInternal ShowUI, RecycleOption recycle, UICancelOption OnUserCancel, FileOrDirectory FileOrDirectory)
            '   at Microsoft.VisualBasic.FileIO.FileSystem.DeleteFileInternal(String file, UIOptionInternal showUI, RecycleOption recycle, UICancelOption onUserCancel)
            '   at Microsoft.VisualBasic.PathExtensions.DeleteFile(String path, Boolean throwEx, Boolean strictFile, Action`1 verbose)
            '   --- End of inner exception stack trace ---
            '
            '   file.R#_clr_interop:.unlink\ [DeleteFile] [file.R#_clr_interop:.unlink at [REnv, Version = 2.33.856.6961, Culture = neutral, PublicKeyToken = null]: line &Hx056042375]
            '
            ' 18. System.Exception: DeleteFile()
            ' 

            If path.FileExists Then
                Call verbose($"removes file '{path}'.")
                Call System.IO.File.Delete(path)
            ElseIf path.DirectoryExists Then
                Call verbose($"removes directory '{path}'.")

                If strictFile Then
                    Throw New InvalidOperationException($"the given target is a directory, which the option of this operation is not allowed by default, you could set `strictFile` parameter to FALSE for removes this restriction!")
                Else
                    Dim msg As String = $"All content files in directory '{path}' is removed."

                    Call msg.Warning
                    Call verbose(msg)
                    Call System.IO.Directory.Delete(path, recursive:=True)
                End If
            End If

            Return True
        Catch ex As Exception
            If throwEx Then
                Throw New Exception(path, ex)
            Else
                Call App.LogException(ex, path)
                Call ex.PrintException
            End If

            Return False
        Finally
        End Try
    End Function

    ''' <summary>
    ''' returns a file extension suffix name in lower case.
    ''' </summary>
    ''' <param name="path">the file path string</param>
    ''' <returns>
    ''' returns a file extension suffix name in lower case, if there is 
    ''' no extension name or path string is empty, then empty string 
    ''' value will be returned.
    ''' </returns>
    ''' <remarks>
    ''' this is a safe function, which mean the value Nothing will never 
    ''' be returns from this function.
    ''' 
    ''' (函数返回文件的拓展名后缀，请注意，这里的返回值是不会带有小数点的)
    ''' </remarks>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function ExtensionSuffix(path As String, Optional dotPrefix As Boolean = False) As String
        If path.StringEmpty Then
            Return ""
        Else
            Dim fileName = path.Split("\"c).Last.Split("/"c).Last
            Dim suffix As String = fileName.Split("."c).Last

            If fileName = suffix Then
                Return ""
            ElseIf dotPrefix Then
                Return "." & suffix.ToLower
            Else
                Return suffix.ToLower
            End If
        End If
    End Function

    ''' <summary>
    ''' Test if is there any given extension name is equals 
    ''' to the extension name of the specific file 
    ''' <paramref name="path"/>.
    ''' </summary>
    ''' <param name="path"></param>
    ''' <param name="isAny">不带小数点的文件拓展名列表</param>
    ''' <returns></returns>
    ''' <remarks>
    ''' case ignored
    ''' </remarks>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function ExtensionSuffix(path$, ParamArray isAny As String()) As Boolean
        Return path.ExtensionSuffix.DoCall(Function(ext) isAny.Any(Function(s) s.TextEquals(ext)))
    End Function

    ''' <summary>
    ''' Combine directory path.(这个主要是用于生成文件夹名称)
    ''' 
    ''' ###### Example usage
    ''' 
    ''' ```vbnet
    ''' Dim images As Dictionary(Of String, String) =
    '''     (ls - l - {"*.png", "*.jpg", "*.gif"} &lt;= PlatformEngine.wwwroot.DIR("images")) _
    '''     .ToDictionary(Function(file) file.StripAsId,
    '''                   AddressOf FileName)
    ''' ```
    ''' </summary>
    ''' <param name="d"></param>
    ''' <param name="name"></param>
    ''' <returns></returns>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function DIR(d As DirectoryInfo, name$) As String
        Return $"{d.FullName}/{name}"
    End Function

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function UnixPath(path As String) As String
        Return FileIO.FileSystem.GetFileInfo(path).FullName.Replace("\", "/")
    End Function

    ''' <summary>
    ''' Make directory
    ''' </summary>
    ''' <param name="dir"></param>
    <Extension>
    Public Function MakeDir(dir$, Optional throwEx As Boolean = True) As Boolean
        If dir.StringEmpty OrElse dir = "./" OrElse dir = ".\" Then
            ' 2017-12-25
            ' 当前文件夹
            ' 因为假若能够切换到当前文件夹的话，说明当前的文件夹已经存在了
            ' 则在这里是否应该跳过这个创建过程
            ' 还是不跳过吧
            dir = App.CurrentDirectory
        End If

        dir = dir.Replace("\", "/")

        Try
            Call FileIO.FileSystem.CreateDirectory(dir)
            Return True
        Catch ex As Exception
            ex = New Exception("DIR value is: " & dir, ex)

            If throwEx Then
                Throw ex
            Else
                Call App.LogException(ex)
            End If
        End Try

        Return False
    End Function

    <Extension>
    Public Function PathCombine(path As String, addTag As String) As String
        If path.DirectoryExists Then
            Return path.ParentPath & "/" & path.BaseName & addTag
        Else
            Return path.TrimSuffix & addTag
        End If
    End Function

    ReadOnly allKinds As New [Default](Of String())({"*.*"}, Function(o) TryCast(o, String()).IsNullOrEmpty)

    ''' <summary>
    ''' 使用<see cref="FileIO.FileSystem.GetFiles"/>函数枚举
    ''' **当前的**(不是递归的搜索所有的子文件夹)文件夹之中的
    ''' 所有的符合条件的文件路径
    ''' </summary>
    ''' <param name="dir">文件夹路径</param>
    ''' <param name="keyword">
    ''' Default is ``*.*`` for match any kind of files.
    ''' (文件名进行匹配的关键词)
    ''' </param>
    ''' <returns>
    ''' a collection of file full paths
    ''' </returns>
    <Extension>
    Public Function EnumerateFiles(dir$, ParamArray keyword$()) As IEnumerable(Of String)
        Const top = FileIO.SearchOption.SearchTopLevelOnly

        If Not dir.DirectoryExists Then
            Call $"Directory {dir} is not valid on your file system!".Warning
            Return New String() {}
        Else
            For i As Integer = 0 To keyword.Length - 1
                If keyword(i) = "*" Then
                    keyword(i) = "*.*"
                End If
            Next

            Return FileIO.FileSystem.GetFiles(dir, top, keyword Or allKinds)
        End If
    End Function

    ''' <summary>
    ''' ```
    ''' ls - l - r - pattern &lt;= DIR
    ''' ```
    ''' 
    ''' 的简化拓展函数模式
    ''' </summary>
    ''' <param name="directory"></param>
    ''' <param name="pattern">
    ''' default filter is ``*.*``, which means select all files. 
    ''' 如果匹配的模式字符串是带有文件后缀名的，那么文件夹之中所有没有后缀名的文件都可能会被忽略掉
    ''' </param>
    ''' <returns>
    ''' scan for all sub-folder in recursive mode.
    ''' </returns>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function ListFiles(directory$, ParamArray pattern$()) As IEnumerable(Of String)
        If pattern.IsNullOrEmpty Then
            pattern = {"*.*"}
        End If

        Return ls - l - r - pattern <= directory
    End Function

    ''' <summary>
    ''' 这个函数是会直接枚举出所有的文件路径的
    ''' </summary>
    ''' <param name="dir">目标文件夹路径</param>
    ''' <param name="option">
    ''' directory search level options, search the top level directory by default
    ''' </param>
    ''' <returns>
    ''' this function may returns empty collection if the given directory is missing or have no access right
    ''' </returns>
    <Extension>
    Public Iterator Function ReadDirectory(dir$, Optional [option] As FileIO.SearchOption = FileIO.SearchOption.SearchTopLevelOnly) As IEnumerable(Of String)
        Dim current As New DirectoryInfo(dir)

        ' 20200924 skip invalid directory which have no
        ' access 
        If current.FullName.Trim("\"c, "/"c).IsPattern("[A-Z][:][/\\]System Volume Information") Then
            Call $"Can not access to the {current}, skip enumerate files".warning
            Return
        ElseIf Not current.Exists Then
            Call $"Target directory '{dir}' could not be resolved on your filesystem!".warning
            Return
        End If

        For Each file In current.EnumerateFiles
            Yield file.FullName
        Next

        If [option] = FileIO.SearchOption.SearchAllSubDirectories Then
            For Each folder In current.EnumerateDirectories
                For Each path In folder.FullName.ReadDirectory([option])
                    Yield path
                Next
            Next
        End If
    End Function

    ''' <summary>
    ''' Yield subfolders' FullName
    ''' </summary>
    ''' <param name="DIR">文件夹不存在，则返回空的列表</param>
    ''' <param name="[option]"></param>
    ''' <returns></returns>
    <Extension>
    Public Iterator Function ListDirectory(DIR$,
                                           Optional [option] As FileIO.SearchOption = FileIO.SearchOption.SearchTopLevelOnly,
                                           Optional fullName As Boolean = True) As IEnumerable(Of String)

        Dim current As New DirectoryInfo(DIR)

        If Not current.Exists Then
            ' 文件夹不存在，则返回空的列表
            Return
        End If

        For Each folder In current.EnumerateDirectories
            If fullName Then
                Yield folder.FullName
            Else
                Yield folder.Name
            End If

            If [option] = FileIO.SearchOption.SearchAllSubDirectories Then
                For Each path In folder.FullName.ListDirectory([option], fullName)
                    Yield path
                Next
            End If
        Next
    End Function

    ''' <summary>
    ''' 这个函数只会返回文件列表之中的第一个文件，故而需要提取某一个文件夹之中的某一个特定的文件，推荐使用这个函数（这个函数默认只查找第一级文件夹，不会进行递归搜索）
    ''' </summary>
    ''' <param name="DIR$"></param>
    ''' <param name="keyword$"></param>
    ''' <param name="opt"></param>
    ''' <param name="wildcard">The <paramref name="keyword"/> parameter value is a wildcard.</param>
    ''' <returns>当查找不到目标文件或者文件夹不存在的时候会返回空值</returns>
    <Extension>
    Public Function TheFile(DIR$, keyword$,
                            Optional opt As FileIO.SearchOption = FileIO.SearchOption.SearchTopLevelOnly,
                            Optional wildcard As Boolean = True) As String

        If Not DIR.DirectoryExists Then
            Return Nothing
        Else
            Dim check As Func(Of String, Boolean) = Nothing

            If Not wildcard Then
                check = Function(path)
                            Return path.FileName.TextEquals(keyword)
                        End Function
            End If

            If opt = FileIO.SearchOption.SearchAllSubDirectories Then
                If wildcard Then
                    Return (ls - l - r - keyword <= DIR).FirstOrDefault
                Else
                    Return (ls - l - r <= DIR).FirstOrDefault(check)
                End If
            Else
                If wildcard Then
                    Return (ls - l - keyword <= DIR).FirstOrDefault
                Else
                    Return (ls - l <= DIR).FirstOrDefault(check)
                End If
            End If
        End If
    End Function

    ''' <summary>
    ''' Gets the URL type file path.
    ''' </summary>
    ''' <param name="Path"></param>
    ''' <returns></returns>
    ''' <remarks>(获取URL类型的文件路径)</remarks>
    '''
    <ExportAPI("Path2Url")>
    <Extension> Public Function ToFileURL(path As String) As String
        If String.IsNullOrEmpty(path) Then
            Return ""
        ElseIf path.EndsWith("/"c) OrElse path.EndsWith("\"c) Then
            ' is a directory?
            ' ArgumentException: The given file path ends with a directory separator character. (Parameter 'file')
            Dim dir = path.GetDirectoryFullPath
            Call VBDebugger.EchoLine($"The given file path ends with a directory separator character. ({path})")
            Return String.Format("file:///{0}", dir.Replace("\", "/"))
        Else
            path = FileIO.FileSystem.GetFileInfo(path).FullName
            Return String.Format("file:///{0}", path.Replace("\", "/"))
        End If
    End Function

    <ExportAPI("DIR2URL"), ExtensionAttribute>
    Public Function ToDIR_URL(DIR As String) As String
        If String.IsNullOrEmpty(DIR) Then
            Return ""
        Else
            DIR = FileIO.FileSystem.GetDirectoryInfo(DIR).FullName
            Return String.Format("file:///{0}", DIR.Replace("\", "/"))
        End If
    End Function

    ''' <summary>
    ''' 枚举所有非法的路径字符
    ''' </summary>
    ''' <remarks></remarks>
    Public Const ILLEGAL_PATH_CHARACTERS As String = ":*?""<>|&"
    Public Const ILLEGAL_FILENAME_CHARACTERS As String = "\/" & ILLEGAL_PATH_CHARACTERS

    ''' <summary>
    ''' 当<c>alphabetOnly</c>参数为真的时候，额外需要被替换掉的标点符号
    ''' </summary>
    Private Const ALPHABET_ONLY_PUNCTUATIONS As String = "()[]+-~!@#$%^&=;',"

    ''' <summary>
    ''' Windows 系统所允许的单个文件名组件的最大长度
    ''' </summary>
    Private Const MAX_FILENAME_LENGTH As Integer = 255

    ''' <summary>
    ''' Windows 系统之中被保留的设备名称，这些名称以及带有扩展名的形式都不能作为文件名使用
    ''' </summary>
    Private ReadOnly RESERVED_DEVICE_NAMES As String() = BuildReservedDeviceNames()

    ''' <summary>
    ''' 非法的文件名字符表：0x00-0x1F 控制字符 + <see cref="ILLEGAL_FILENAME_CHARACTERS"/>。
    ''' 所有的非法字符都是 ASCII 字符，所以这里使用 128 个元素的查表数组来完成 O(1) 的判定
    ''' </summary>
    Private ReadOnly INVALID_FILENAME_CHARS As Boolean() = BuildInvalidChars(alphabetOnly:=False)

    ''' <summary>
    ''' 在<see cref="INVALID_FILENAME_CHARS"/>的基础之上再追加<see cref="ALPHABET_ONLY_PUNCTUATIONS"/>标点符号
    ''' </summary>
    Private ReadOnly INVALID_FILENAME_CHARS_ALPHA As Boolean() = BuildInvalidChars(alphabetOnly:=True)

    ''' <summary>
    ''' 将目标字符串之中的非法的字符替换为<paramref name="replacement"/>符号以成为正确的文件名字符串。
    ''' </summary>
    ''' <param name="str">任意来源的字符串，例如文件的标题或者URL</param>
    ''' <param name="alphabetOnly">
    ''' 当本参数为真的时候，会额外将常见的标点符号替换为下划线；中文等非 ASCII 字符会被保留下来，默认为真
    ''' </param>
    ''' <param name="replacement">非法字符的替换符号，默认为下划线</param>
    ''' <param name="niceName">是否将连续的空白字符压缩为一个空格字符，默认为否</param>
    ''' <returns>合法的 Windows 文件名字符串</returns>
    ''' <remarks></remarks>
    <ExportAPI("NormalizePathString")>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function SanitizeFileName(str$,
                                     Optional alphabetOnly As Boolean = True,
                                     Optional replacement As String = "_",
                                     Optional niceName As Boolean = False) As String

        Return SanitizeFileName(str, replacement, alphabetOnly, niceName:=niceName)
    End Function

    ''' <summary>
    ''' 将目标字符串之中的非法的字符替换为<paramref name="normAs"/>符号以成为正确的文件名字符串。
    ''' </summary>
    ''' <param name="str">任意来源的字符串，例如文件的标题或者URL</param>
    ''' <param name="normAs">非法字符的替换符号，当本参数为空的时候会回退为下划线</param>
    ''' <param name="alphabetOnly">当本参数为真的时候，会额外将常见的标点符号替换掉；中文等非 ASCII 字符会被保留下来</param>
    ''' <param name="niceName">是否将连续的空白字符压缩为一个空格字符</param>
    ''' <returns>合法的 Windows 文件名字符串</returns>
    <ExportAPI("NormalizePathString")>
    <Extension>
    Public Function SanitizeFileName(str$, normAs As String, Optional alphabetOnly As Boolean = True, Optional niceName As Boolean = True) As String
        Return SanitizeCore(str, normAs, alphabetOnly, niceName)
    End Function

    ''' <summary>
    ''' <see cref="SanitizeFileName(String, String, Boolean, Boolean)"/>的核心实现流程：
    ''' 单次扫描替换非法字符 -> 空白字符折叠 -> 清理结尾的空格与小数点 -> 规避保留设备名称 -> 超长截断
    ''' </summary>
    Private Function SanitizeCore(str As String, normAs As String, alphabetOnly As Boolean, niceName As Boolean) As String
        If String.IsNullOrEmpty(str) Then
            Return ""
        End If

        If String.IsNullOrEmpty(normAs) Then
            normAs = "_"
        End If

        Dim invalid As Boolean() = If(alphabetOnly, INVALID_FILENAME_CHARS_ALPHA, INVALID_FILENAME_CHARS)
        Dim buffer As StringBuilder = Nothing
        Dim start As Integer = 0

        ' 单次扫描：只有确实存在非法字符的时候才会分配 StringBuilder
        For i As Integer = 0 To str.Length - 1
            Dim code As Integer = AscW(str(i))

            If code < 128 AndAlso invalid(code) Then
                If buffer Is Nothing Then
                    buffer = New StringBuilder(str.Length + 16)
                End If

                If i > start Then
                    Call buffer.Append(str, start, i - start)
                End If

                Call buffer.Append(normAs)
                start = i + 1
            End If
        Next

        Dim name As String

        If buffer Is Nothing Then
            ' 快路径：没有任何非法字符，直接返回原始字符串的引用
            name = str
        Else
            If start < str.Length Then
                Call buffer.Append(str, start, str.Length - start)
            End If

            name = buffer.ToString
        End If

        If niceName Then
            name = CollapseNiceName(name, normAs)
        End If

        name = TrimInvalidTail(name)

        If name.Length = 0 Then
            Return normAs
        End If

        name = AvoidReservedName(name, normAs)

        If name.Length > MAX_FILENAME_LENGTH Then
            name = TruncateFileName(name, MAX_FILENAME_LENGTH)
        End If

        Return name
    End Function

    ''' <summary>
    ''' 将字符串之中的连续空白字符压缩为一个空格字符，并且清理占位符号两侧多余的空格
    ''' </summary>
    Private Function CollapseNiceName(name As String, normAs As String) As String
        Dim buffer As New StringBuilder(name.Length)
        Dim whiteSpace As Boolean = False

        For Each ch As Char In name
            If Char.IsWhiteSpace(ch) Then
                whiteSpace = True
            Else
                If whiteSpace Then
                    Call buffer.Append(" "c)
                End If

                whiteSpace = False
                Call buffer.Append(ch)
            End If
        Next

        Dim result As String = buffer.ToString

        ' 占位符号本身是空白字符的时候，跳过这一步，否则会产生自我吞噬的替换
        If Not Char.IsWhiteSpace(normAs(0)) Then
            If result.Contains(" " & normAs) Then
                result = result.Replace(" " & normAs, normAs)
            End If

            If result.Contains(normAs & " ") Then
                result = result.Replace(normAs & " ", normAs)
            End If
        End If

        Return result
    End Function

    ''' <summary>
    ''' 去除文件名结尾的空格字符以及小数点：Windows 系统会静默地将这些字符丢弃掉
    ''' </summary>
    Private Function TrimInvalidTail(name As String) As String
        Dim i As Integer = name.Length - 1

        While i >= 0 AndAlso (name(i) = " "c OrElse name(i) = "."c)
            i -= 1
        End While

        If i = name.Length - 1 Then
            Return name
        ElseIf i < 0 Then
            Return ""
        Else
            Return name.Substring(0, i + 1)
        End If
    End Function

    ''' <summary>
    ''' 当文件名的主干部分为 Windows 系统的保留设备名称的时候，在文件名之前添加占位符号以规避冲突。
    ''' 这里不产生任何字符串分配，以保证快路径的性能
    ''' </summary>
    Private Function AvoidReservedName(name As String, normAs As String) As String
        Dim dot As Integer = name.IndexOf("."c)
        Dim len As Integer = If(dot < 0, name.Length, dot)

        ' 主干部分结尾的空格在 Windows 系统之中会被忽略掉
        While len > 0 AndAlso name(len - 1) = " "c
            len -= 1
        End While

        ' 保留的设备名称的长度介于3到8个字符之间，长度不符合的时候可以直接跳过
        If len < 3 OrElse len > 8 Then
            Return name
        End If

        For Each reserved As String In RESERVED_DEVICE_NAMES
            If reserved.Length = len AndAlso String.Compare(name, 0, reserved, 0, len, StringComparison.OrdinalIgnoreCase) = 0 Then
                Return normAs & name
            End If
        Next

        Return name
    End Function

    ''' <summary>
    ''' 将超长的文件名截断，并且在可能的情况之下保留文件拓展名
    ''' </summary>
    Private Function TruncateFileName(name As String, maxLength As Integer) As String
        Dim ext As String = ""
        Dim dot As Integer = name.LastIndexOf("."c)

        If dot > 0 Then
            ext = name.Substring(dot)
        End If

        ' 过长的“拓展名”没有保留的意义
        If ext.Length > 32 Then
            ext = ""
        End If

        Dim len As Integer = maxLength - ext.Length

        If len < 1 Then
            ext = ""
            len = maxLength
        End If

        If len >= name.Length Then
            Return name
        End If

        Dim head As String = TrimInvalidTail(name.Substring(0, len))

        ' 不要在代理对(增补平面字符)的中间截断
        If head.Length > 0 AndAlso Char.IsHighSurrogate(head(head.Length - 1)) Then
            head = head.Substring(0, head.Length - 1)
        End If

        Return head & ext
    End Function

    ''' <summary>
    ''' 构建非法的文件名字符表
    ''' </summary>
    Private Function BuildInvalidChars(alphabetOnly As Boolean) As Boolean()
        Dim table As Boolean() = New Boolean(127) {}

        For i As Integer = 0 To &H1F
            table(i) = True
        Next

        For Each ch As Char In ILLEGAL_FILENAME_CHARACTERS
            table(AscW(ch)) = True
        Next

        If alphabetOnly Then
            For Each ch As Char In ALPHABET_ONLY_PUNCTUATIONS
                table(AscW(ch)) = True
            Next
        End If

        Return table
    End Function

    ''' <summary>
    ''' 构建 Windows 系统的保留设备名称集合
    ''' </summary>
    Private Function BuildReservedDeviceNames() As String()
        Dim names As New System.Collections.Generic.List(Of String) From {
            "CON", "PRN", "AUX", "NUL", "CLOCK$", "CONIN$", "CONOUT$"
        }

        For i As Integer = 1 To 9
            Call names.Add("COM" & i)
            Call names.Add("LPT" & i)
        Next

        Return names.ToArray()
    End Function

    Const PathTooLongException =
        "System.IO.PathTooLongException: The specified path, file name, or both are too long. The fully qualified file name must be less than 260 characters, and the directory name must be less than 248 characters."

    ''' <summary>
    ''' 假设文件名过长发生在文件名和最后一个文件夹的路径之上
    ''' </summary>
    ''' <param name="path"></param>
    ''' <returns></returns>
    ''' <remarks>
    ''' System.IO.PathTooLongException: The specified path, file name, or both are too long.
    ''' The fully qualified file name must be less than 260 characters, and the directory name must be less than 248 characters.
    ''' </remarks>
    <Extension>
    Public Function Long2Short(path As String, <CallerMemberName> Optional caller As String = "") As String
        Dim parent As String = path.ParentPath
        Dim DIRTokens As String() = parent.Replace("\", "/").Split("/"c)
        ' 请注意，由于path参数可能是相对路径，所以在这里DIRname和name要分开讨论
        Dim DIRname As String = DIRTokens.Last
        ' 因为相对路径最终会出现文件夹名称，但在path里面可能是使用小数点来表示的
        Dim name As String = path.Replace("\", "/").Split("/"c).Last

        If parent.Length + name.Length >= 259 Then
            DIRname = Mid(DIRname, 1, 20) & "~"
            Dim ext As String = name.Split("."c).Last
            name = Mid(name, 1, 20) & "~." & ext
            parent = String.Join("/", DIRTokens.Take(DIRTokens.Length - 1).ToArray)
            parent &= "/" & DIRname
            parent &= "/" & name

            Dim ex As Exception = New PathTooLongException(PathTooLongException)
            ex = New Exception(path, ex)
            ex = New Exception("But the path was corrected as:   " & parent & "  to avoid the crashed problem.", ex)
            Call ex.PrintException
            Call App.LogException(ex, caller & " -> " & MethodBase.GetCurrentMethod.GetFullName)

            Return parent.Replace("\", "/")
        Else
            Return FileIO.FileSystem.GetFileInfo(path).FullName
        End If
    End Function

    ''' <summary>
    ''' + C:\
    ''' + AB:\
    ''' + AB2:\
    ''' + etc...
    ''' </summary>
    Const DriveLabel$ = "[a-zA-Z]([a-zA-Z0-9])*"

    ''' <summary>
    ''' File path illegal?
    ''' </summary>
    ''' <param name="path"></param>
    ''' <returns></returns>
    <ExportAPI("Path.Illegal?")>
    <Extension> Public Function PathIllegal(path As String) As Boolean
        Dim tokens$() = Strings.Split(path.Replace("\", "/"), ":/")

        If tokens.Length > 2 Then  ' 有多余一个的驱动器符，则肯定是非法的路径格式
            Return False
        ElseIf tokens.Length = 2 Then
            ' 完整路径
            ' 当有很多个驱动器的时候，这里会不止一个字母
            If Not tokens(0).IsPattern(DriveLabel, RegexICSng) Then
                ' 开头的驱动器的符号不正确
                Return False
            Else
                ' 驱动器的符号也正确
            End If
        Else
            ' 只有一个，则是相对路径
        End If

        Dim fileName As String = tokens.Last

        ' 由于这里是判断文件是否合法，所以之判断文件名就行了，即token列表的最后一个元素
        For Each ch As Char In ILLEGAL_PATH_CHARACTERS
            If fileName.IndexOf(ch) > -1 Then
                Return True
            End If
        Next

        Return False
    End Function

    ''' <summary>
    ''' Gets the file length, if the path is not exists, then returns -1.
    ''' </summary>
    ''' <param name="path"></param>
    ''' <returns></returns>
    ''' <remarks>
    ''' (安全的获取文件的大小，如果目标文件不存在的话会返回-1)
    ''' </remarks>
    <Extension>
    Public Function FileLength(path As String) As Long
        If path.StringEmpty Then
            Return -1
        ElseIf Not path.FileExists Then
            Call $"missing data file({path}, fullpath={path.GetFullPath(False)}) to measure file length, -1 will returns!".Warning
            Return -1&
        ElseIf path.DirectoryExists Then
            Return -1&
        Else
            Return FileIO.FileSystem.GetFileInfo(path).Length
        End If
    End Function

    ''' <summary>
    ''' Safe file copy operation.
    ''' (请注意，<paramref name="copyTo"/>参数的字符串最末尾必须是``/``或者``\``才会被认作为目录路径)
    ''' </summary>
    ''' <param name="source$"></param>
    ''' <param name="copyTo$">
    ''' Can be file name or directory name.
    ''' 
    ''' + If this paramter is a file path, then you can copy the 
    '''   source file to another location with renamed.
    ''' + If this parameter is a directory location, then you can 
    '''   copy the source file to another location with the 
    '''   identical file name.
    ''' 
    ''' Please notice that, the directory path should end with 
    ''' path seperator symbol: ``\`` or ``/``.
    ''' </param>
    ''' <returns></returns>
    <Extension>
    Public Function FileCopy(source$, copyTo$) As Boolean
        Try
            If copyTo.Last = "/"c OrElse copyTo.Last = "\"c Then
                copyTo = copyTo & source.FileName
            End If

            If copyTo.FileExists Then
                Call FileIO.FileSystem.DeleteFile(copyTo)
            Else
                Call copyTo.ParentPath.MakeDir
            End If

            Call FileIO.FileSystem.CopyFile(source, copyTo)
        Catch ex As Exception
            ex = New Exception($"copy '{source}' -> '{copyTo}'; {ex.Message}", ex)
            App.LogException(ex)

            Return False
        End Try

        Return True
    End Function

    <Extension>
    Public Function FileMove(source$, target$) As Boolean
        If Not source.FileExists Then
            Call $"missing file({source}, fullpath={source.GetFullPath(False)}) to move to new file location.".Warning
            Return False
        End If
        Try
            Call File.Move(source, target)
            Return True
        Catch ex As Exception
            ex = New Exception("source: " & source, ex)
            ex = New Exception("target: " & target, ex)

            Call App.LogException(ex)

            Return False
        End Try
    End Function

    ''' <summary>
    ''' Check if the target file object is exists on your file system or not.
    ''' (这个函数也会自动检查目标<paramref name="path"/>参数是否为空)
    ''' </summary>
    ''' <param name="path"></param>
    ''' <param name="ZERO_Nonexists">将0长度的文件也作为不存在</param>
    ''' <returns>
    ''' returns the file path check result:
    ''' 
    ''' 1. <paramref name="path"/> string is null or empty string: false
    ''' 2. file not exists: false
    ''' 3. file is zero length andalso <paramref name="ZERO_Nonexists"/> is config as true: false
    ''' </returns>
    ''' <remarks></remarks>
    <Extension>
    Public Function FileExists(path$, Optional ZERO_Nonexists As Boolean = False) As Boolean
        If path.StringEmpty Then
            Return False
        End If
        If path.IndexOf(ASCII.CR) > -1 OrElse path.IndexOf(ASCII.LF) > -1 Then
            ' 包含有回车符或者换行符，则肯定不是文件路径了
            Return False
        End If

        If Not String.IsNullOrEmpty(path) Then
            Try
                ' 文件存在
                If FileIO.FileSystem.FileExists(path) Then
                    If ZERO_Nonexists Then
                        Return FileSystem.FileLen(path) > 0
                    Else
                        Return True
                    End If
                End If
            Catch ex As Exception
                Return False
            End Try
        End If

        Return False
    End Function

    ''' <summary>
    ''' Determine that the target directory is exists on the file system or not?
    ''' </summary>
    ''' <param name="DIR"></param>
    ''' <returns>
    ''' 1. for directory parameter <paramref name="DIR"/> is nothing or empty string: return false
    ''' 2. for directory not exists: return false
    ''' </returns>
    ''' <remarks>
    ''' (判断文件夹是否存在)
    ''' </remarks>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function DirectoryExists(DIR As String) As Boolean
        Return (Not String.IsNullOrEmpty(DIR)) AndAlso FileIO.FileSystem.DirectoryExists(DIR)
    End Function

    ''' <summary>
    ''' Get the directory its name of the target <paramref name="dir"/> directory
    ''' </summary>
    ''' <param name="dir$"></param>
    ''' <returns></returns>
    ''' 
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension> Public Function DirectoryName(dir$) As String
        Return dir.TrimDirSep _
            .Split("\"c).Last _
            .Split("/"c).Last
    End Function

    ''' <summary>
    ''' Check if the file is opened by other code?(检测文件是否已经被其他程序打开使用之中)
    ''' </summary>
    ''' <param name="FileName">目标文件</param>
    ''' <returns></returns>
    ''' 
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <ExportAPI("File.IsOpened")>
    <Extension>
    Public Function FileOpened(FileName As String) As Boolean
        Try
            Using FileOpenDetect As New FileStream(
                path:=FileName,
                mode:=FileMode.Open,
                access:=FileAccess.Read,
                share:=FileShare.None
            )
                ' Just detects this file is occupied, no more things needs to do....
            End Using

            Return True
        Catch ex As Exception
            Return False
        End Try
    End Function

    <Extension>
    Public Function BaseName(fsObj As IEnumerable(Of String), Optional allowEmpty As Boolean = False) As IEnumerable(Of String)
        Return From path As String
               In fsObj.SafeQuery
               Select path.BaseName(allowEmpty)
    End Function

    ''' <summary>
    ''' Gets the name of the target file or directory, if the target is a file, then the name without 
    ''' the extension suffix name.
    ''' </summary>
    ''' <returns>获取目标文件夹的名称或者文件的不包含拓展名的名称</returns>
    ''' <remarks>
    ''' ###### 2017-2-14 
    ''' 
    ''' 原先的函数是依靠系统的API来工作的，故而只能够工作于已经存在的文件之上，
    ''' 所以在这里为了更加方便的兼容文件夹或者文件路径，在这使用字符串的方法来
    ''' 进行截取
    ''' </remarks>
    <ExportAPI(NameOf(BaseName))>
    <Extension>
    Public Function BaseName(fsObj$, Optional allowEmpty As Boolean = False) As String
        If fsObj.StringEmpty Then
            If allowEmpty Then
                Return ""
            Else
                Throw New NullReferenceException(NameOf(fsObj) & " file system object handle is null!")
            End If
        End If

        ' 前面的代码已经处理好了空字符串的情况了，在这里不会出现空字符串的错误
        Dim t$() = fsObj.Trim("\"c, "/"c) _
                        .Replace("\", "/") _
                        .Split("/"c) _
                        .Last _
                        .Split("."c)

        If t.Length = 2 AndAlso t(Scan0) = "" Then
            ' 处理.vs之类的隐藏文件夹
            Return t.JoinBy(".")
        ElseIf t.Length > 1 Then
            ' 文件名之中并没有包含有拓展名后缀，则数组长度为1，则不跳过了
            ' 有后缀拓展名，则split之后肯定会长度大于1的
            t = t.Take(t.Length - 1) _
                 .ToArray
        End If

        Dim name = String.Join(".", t)
        Return name
    End Function

    ''' <summary>
    ''' Gets the name of the file's parent directory, returns value is a name, not path.
    ''' (获取目标文件的父文件夹的文件夹名称，是名称而非路径)
    ''' </summary>
    ''' <param name="file"></param>
    ''' <returns></returns>
    <Extension> Public Function ParentDirName(file As String) As String
        Dim parentDir As String = FileIO.FileSystem.GetParentPath(file)
        Dim parDirInfo = FileIO.FileSystem.GetDirectoryInfo(parentDir)
        Return parDirInfo.Name
    End Function

    ''' <summary>
    ''' Returns the directory path value of the parent directory.
    ''' (这个函数是返回文件夹的路径而非名称，这个函数不依赖于系统的底层API，
    ''' 因为系统的底层API对于过长的文件名会出错)
    ''' </summary>
    ''' <param name="file"></param>
    ''' <param name="full">
    ''' http url should turn this parameter to false?
    ''' </param>
    ''' <returns>
    ''' this function returns empty string if the given <paramref name="file"/> is empty.
    ''' </returns>
    ''' <remarks>this function also could be used for handling of the http url location.
    ''' 这个函数不依赖于系统的底层API，因为系统的底层API对于过长的文件名会出错</remarks>
    <ExportAPI(NameOf(ParentPath))>
    <Extension>
    Public Function ParentPath(file$, Optional full As Boolean = True) As String
        If file.StringEmpty Then
            Return ""
        Else
            Return ParentPathInternal(file, full)
        End If
    End Function

    Private Function ParentPathInternal(file$, full As Boolean) As String
        Dim isUNCpath As Boolean = file.CheckUNCNetworkPath
        Dim isHttpUrl As Boolean = file.IsURLPattern

        ' Console.WriteLine(UNCprefix)

        file = file.Replace("\", "/")

        If Not isHttpUrl Then
            ' keeps the http url 
            file = file.StringReplace("/{2,}", "/")
        End If

        Dim parent As String = ""
        Dim t As String() = file.TrimEnd("/"c).Split("/"c)

        If full Then
            ' generates the full path
            If InStr(file, "../") = 1 Then
                parent = FileIO.FileSystem.GetParentPath(App.CurrentDirectory)
                t = t.Skip(1).ToArray
                parent &= "/"
            ElseIf InStr(file, "./") = 1 Then
                parent = App.CurrentDirectory
                t = t.Skip(1).ToArray
                parent &= "/"
            Else

            End If

            parent &= String.Join("/", t.Take(t.Length - 1).ToArray)

            If parent.StringEmpty Then
                ' 用户直接输入了一个文件名，没有包含文件夹部分，则默认是当前的文件夹
                parent = App.CurrentDirectory
            End If
        Else
            parent = String.Join("/", t.Take(t.Length - 1).ToArray)
        End If

        If isUNCpath Then
            ' the windows UNC path needs append a \ prefix symbol
            Return "\" & parent.Replace("/", "\")
        ElseIf parent = "" Then
            ' the parent path of the dir /dir is /
            Return "/"
        Else
            Return parent
        End If
    End Function

    ''' <summary>
    ''' Get the specific file system object its relative path to the application base directory.
    ''' </summary>
    ''' <param name="path"></param>
    ''' <returns></returns>
    ''' <remarks>
    ''' (获取相对于本应用程序的目标文件的相对路径(请注意，所生成的相对路径之中的字符串最后是没有文件夹的分隔符\或者/的))
    ''' </remarks>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <ExportAPI(NameOf(RelativePath))>
    Public Function RelativePath(path As String) As String
        Return RelativePath(App.HOME, path)
    End Function

    ''' <summary>
    ''' Gets the relative path of file system object <paramref name="pcTo"/> reference to the directory path <paramref name="pcFrom"/>.
    ''' </summary>
    ''' <param name="pcFrom">生成相对路径的参考文件夹</param>
    ''' <param name="pcTo">所需要生成相对路径的目标文件系统对象的绝对路径或者相对路径</param>
    ''' <param name="appendParent">是否将父目录的路径也添加进入相对路径之中？默认是</param>
    ''' <returns>
    ''' The relative path string of pcTo file object reference to directory pcFrom
    ''' </returns>
    ''' <remarks>
    ''' (请注意，所生成的相对路径之中的字符串最后是没有文件夹的分隔符\或者/的)
    ''' </remarks>
    <ExportAPI(NameOf(RelativePath))>
    Public Function RelativePath(pcFrom$, pcTo$,
                                 Optional appendParent As Boolean = True,
                                 Optional fixZipPath As Boolean = False) As String

        Dim lcRelativePath As String = Nothing
        Dim lcFrom As String = (If(pcFrom Is Nothing, "", pcFrom.Trim().Replace("\", "/")))
        Dim lcTo As String = (If(pcTo Is Nothing, "", pcTo.Trim().Replace("\", "/")))

        If lcFrom.Length = 0 OrElse lcTo.Length = 0 Then
            Throw New InvalidDataException("One of the path string value is null!")
        End If
        If Not IO.Path.GetPathRoot(lcFrom.ToUpper()) _
            .Equals(IO.Path.GetPathRoot(lcTo.ToUpper())) Then
            Return pcTo
        End If

        ' 两个路径都有值并且都在相同的驱动器下才会进行计算

        Dim laDirSep As Char() = {"\"c}
        Dim lcPathFrom As String = (If(IO.Path.GetDirectoryName(lcFrom) Is Nothing, IO.Path.GetPathRoot(lcFrom.ToUpper()), IO.Path.GetDirectoryName(lcFrom)))
        Dim lcPathTo As String = (If(IO.Path.GetDirectoryName(lcTo) Is Nothing, IO.Path.GetPathRoot(lcTo.ToUpper()), IO.Path.GetDirectoryName(lcTo)))
        Dim lcFileTo As String = (If(IO.Path.GetFileName(lcTo) Is Nothing, "", IO.Path.GetFileName(lcTo)))
        Dim laFrom As String() = lcPathFrom.Split(laDirSep)
        Dim laTo As String() = lcPathTo.Split(laDirSep)
        Dim lnFromCnt As Integer = laFrom.Length
        Dim lnToCnt As Integer = laTo.Length
        Dim lnSame As Integer = 0
        Dim lnCount As Integer = 0

        While lnToCnt > 0 AndAlso lnSame < lnToCnt
            If lnCount < lnFromCnt Then
                If laFrom(lnCount).ToUpper().Equals(laTo(lnCount).ToUpper()) Then
                    lnSame += 1
                Else
                    Exit While
                End If
            Else
                Exit While
            End If
            lnCount += 1
        End While

        Dim lcEndPart As String = ""
        For lnEnd As Integer = lnSame To lnToCnt - 1
            If laTo(lnEnd).Length > 0 Then
                lcEndPart += laTo(lnEnd) & "\"
            Else
                Exit For
            End If
        Next

        Dim lnDiff As Integer = Abs(lnFromCnt - lnSame)
        If lnDiff > 0 AndAlso laFrom(lnFromCnt - 1).Length > 0 Then
            While lnDiff > 0
                lnDiff -= 1
                lcEndPart = "..\" & lcEndPart
            End While
        End If

        lcRelativePath = lcEndPart & lcFileTo

        If appendParent Then
            Return "..\" & lcRelativePath
        Else
            If fixZipPath Then
                ' 2017-8-26
                ' 为Xlsx打包模块进行的修复
                Return lcRelativePath _
                    .Split("\"c) _
                    .Skip(1) _
                    .JoinBy("\")
            Else
                Return lcRelativePath
            End If
        End If
    End Function

    ''' <summary>
    ''' Gets the full path of the specific file.
    ''' </summary>
    ''' <param name="file"></param>
    ''' <returns></returns>
    ''' <remarks>
    ''' (为了兼容Linux，这个函数会自动替换路径之中的\为/符号)
    ''' </remarks>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <ExportAPI("File.FullPath")>
    <Extension>
    Public Function GetFullPath(file As String, Optional throwEx As Boolean = True) As String
        Dim fullName As String

        Try
            fullName = FileIO.FileSystem.GetFileInfo(file).FullName
        Catch ex As Exception When throwEx
            Throw
        Catch ex As Exception
            Call $"invalid file path [{file}]!".Warning
            Return ""
        End Try

        If fullName.CheckUNCNetworkPath Then
            ' is a network location on NAS server
            Return fullName
        Else
            Return fullName.Replace("\", "/")
        End If
    End Function

    ''' <summary>
    ''' regexp pattern for matches the UNC path prefix string.
    ''' </summary>
    Const UNCprefixRegexp As String = "\\\\\d+(\.\d+)+"

    ''' <summary>
    ''' Check of this given windows file path is in UNC full path style?
    ''' </summary>
    ''' <param name="path">
    ''' check of this given path is a UNC path or not? UNC full path is a kind of network path 
    ''' for smb network drive, example as \\192.168.3.1\XXX, the UNC path is prefixed with a 
    ''' server ip address.
    ''' </param>
    ''' <returns></returns>
    <Extension>
    Public Function CheckUNCNetworkPath(path As String) As Boolean
        Dim UNCprefix As String = path.Match(UNCprefixRegexp)
        Dim hasPrefix As Boolean = Not UNCprefix.StringEmpty
        Dim startWithPrefix As Boolean = path.StartsWith(UNCprefix)

        Return hasPrefix AndAlso startWithPrefix
    End Function

    ''' <summary>
    ''' Gets the full path of the specific directory. 
    ''' </summary>
    ''' <param name="dir"></param>
    ''' <param name="stack">当程序出错误的时候记录进入日志的一个追踪目标参数，调试用</param>
    ''' <returns></returns>
    ''' <remarks>
    ''' (这个函数为了兼容linux的文件系统，也会自动的将所有的``\``替换为``/``)
    ''' </remarks>
    <ExportAPI("Dir.FullPath")>
    <Extension>
    Public Function GetDirectoryFullPath(dir$, <CallerMemberName> Optional stack$ = Nothing) As String
        Try
            Dim dirInfo As New DirectoryInfo(dir)
            Dim UNCprefix As String = dirInfo.FullName.Match("\\\\\d+(\.\d+)+")
            Dim fullName As String = dirInfo.FullName.Replace("\", "/")

            If (Not UNCprefix.StringEmpty) AndAlso dirInfo.FullName.StartsWith(UNCprefix) Then
                Return dirInfo.FullName
            Else
                Return fullName
            End If
        Catch ex As Exception
            stack = stack & " --> " & NameOf(GetDirectoryFullPath)

            If dir = "/" AndAlso Not App.IsMicrosoftPlatform Then
                Return "/"  ' Linux上面已经是全路径了，root
            Else
                ex = New Exception(stack & ": " & dir, ex)
                Call App.LogException(ex)
                Call ex.PrintException
                Return dir
            End If
        End Try
    End Function

    ''' <summary>
    ''' Removes the file extension name from the file path.
    ''' </summary>
    ''' <param name="file"></param>
    ''' <returns></returns>
    ''' <remarks>
    ''' (去除掉文件的拓展名)
    ''' </remarks>
    <ExportAPI("File.Ext.Trim")>
    <Extension> Public Function TrimSuffix(file As String) As String
        Dim tokens$() = file.Replace("\"c, "/"c).Split("/"c)
        Dim fileNameTokens = tokens.Last.Split("."c)
        Dim directory = tokens.Take(tokens.Length - 1).JoinBy("/")
        Dim fileName$ = fileNameTokens.Take(fileNameTokens.Length - 1).JoinBy(".")

        Return $"{directory}/{fileName}"
    End Function

    ''' <summary>
    ''' Removes the last \ and / character in a directory path string.
    ''' </summary>
    ''' <param name="DIR"></param>
    ''' <returns></returns>
    ''' <remarks>
    ''' (使用这个函数修剪文件夹路径之中的最后一个分隔符，以方便生成文件名)
    ''' </remarks>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <Extension>
    Public Function TrimDirSep(DIR As String) As String
        Return DIR.TrimEnd("/"c, "\"c)
    End Function

    ''' <summary>
    ''' 返回``文件名称.拓展名``，对于文件夹路径而言，则是返回文件夹名称
    ''' </summary>
    ''' <param name="path"></param>
    ''' <returns></returns>
    ''' <remarks>
    ''' 这个函数为单纯的字符串解析函数，不依赖于文件系统的API
    ''' </remarks>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    <ExportAPI("File.Name")>
    <Extension>
    Public Function FileName(path As String) As String
        If path.StringEmpty Then
            Return ""
        Else
            Return path _
                .Trim("/"c, "\"c) _
                .StringSplit("(\\|/)") _
                .Last
        End If
    End Function

    ''' <summary>
    ''' 进行安全的复制，出现错误不会导致应用程序崩溃，大文件不推荐使用这个函数进行复制
    ''' </summary>
    ''' <param name="source"></param>
    ''' <param name="copyTo"></param>
    ''' <returns></returns>
    <ExportAPI("SafeCopyTo")>
    Public Function SafeCopyTo(source As String, copyTo As String) As Boolean
        Try
            Dim buf As Byte() = IO.File.ReadAllBytes(source)
            Call buf.FlushStream(copyTo)
        Catch ex As Exception
            Dim pt As String = $"{source.ToFileURL} ===> {copyTo.ToFileURL}"
            Call App.LogException(New Exception(pt, ex))
            Return False
        End Try

        Return True
    End Function
End Module
