Imports Microsoft.VisualBasic.Language.UnixBash

Namespace FileIO

    Public Class Glob

        Public ReadOnly Property dir As String

        Sub New(dir As String)
            Me.dir = dir
        End Sub

        ''' <summary>
        ''' list of the directory in current folder and then returns the existsed file which match the name pattern
        ''' </summary>
        ''' <param name="filename"></param>
        ''' <returns></returns>
        ''' <example>
        ''' /
        '''  + a/a.txt
        '''  + b/b.txt
        '''  + c/a.txt
        '''  + d/d.txt
        '''  
        ''' Dim dir As New Glob(".")
        ''' Dim files As Dictionary(Of String, String) = dir.GlobFiles("a.txt")
        ''' Dim dump As String = files.GetJson
        ''' 
        ''' The result of the dump string is:
        ''' 
        ''' {
        '''    "a": "/a/a.txt",
        '''    "c": "/c/a.txt"
        ''' }
        ''' </example>
        Public Function GlobFiles(filename As String) As Dictionary(Of String, String)
            Dim dirs As String() = dir.ListDirectory(SearchOption.SearchTopLevelOnly, fullName:=True).ToArray
            Dim glob As New Dictionary(Of String, String)

            For Each dir As String In dirs
                Dim path As String = $"{dir}/{filename}"

                If path.FileExists Then
                    glob(dir.BaseName) = path.GetFullPath
                End If
            Next

            Return glob
        End Function

        ''' <summary>
        ''' list of the files in current folder and then returns the existsed file which match the name pattern
        ''' </summary>
        ''' <param name="pattern">
        ''' wildcard pattern, for example: ``*.txt``, ``*.csv``, ``*.json`` and so on.
        ''' </param>
        ''' <returns></returns>
        ''' <example>
        ''' /
        '''  - a.txt
        '''  - b.csv
        '''  - c.txt
        '''  - d.json
        '''  - e.txt
        '''  
        ''' Dim dir As New Glob(".")
        ''' Dim files As Dictionary(Of String, String) = dir.GlobTopFiles("*.txt")
        ''' Dim dump As String = files.GetJson
        ''' 
        ''' The result of the dump string is:
        ''' 
        ''' {
        '''    "a": "/a.txt",
        '''    "c": "/c.txt",
        '''    "e": "/e.txt"
        ''' }
        ''' </example>
        Public Function GlobTopFiles(pattern As String) As Dictionary(Of String, String)
            Dim files As IEnumerable(Of String) = ls - l - pattern <= dir
            Dim glob As New Dictionary(Of String, String)

            For Each path As String In files
                glob(path.BaseName) = path.GetFullPath
            Next

            Return glob
        End Function

    End Class
End Namespace