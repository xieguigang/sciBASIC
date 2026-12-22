Imports Microsoft.VisualBasic.Linq

Namespace ApplicationServices.Report

    ''' <summary>
    ''' 增量式报告构建器。
    ''' </summary>
    Public Class ReportBuilder : Implements Enumeration(Of Block)

        ''' <summary>文档标题（二元文档格式写入封面/标题，html 写入 &lt;title&gt;）。</summary>
        Public Property title As String
        ''' <summary>文档作者。</summary>
        Public Property author As String
        ''' <summary>是否插入目录（docx / pdf / rtf / xps 支持）。</summary>
        Public Property tableOfContents As Boolean = False

        ReadOnly _blocks As New List(Of Block)

        ''' <summary>追加一个内容块。</summary>
        Public Function add(block As Block) As ReportBuilder
            If block IsNot Nothing Then
                Call _blocks.Add(block)
            End If

            Return Me
        End Function

        ''' <summary>批量追加内容块。</summary>
        Public Function addAll(blocks As Block()) As ReportBuilder
            If blocks IsNot Nothing Then
                Call _blocks.AddRange(blocks)
            End If

            Return Me
        End Function

        ''' <summary>当前已追加的内容块数量。</summary>
        Public Function count() As Integer
            Return _blocks.Count
        End Function

        ''' <summary>以内容块数组的形式取出全部内容。</summary>
        Public Function blocks() As Block()
            Return _blocks.ToArray
        End Function

        ''' <summary>渲染为 markdown 文本。</summary>
        Public Function toMarkdown() As String
            Return _blocks.ToArray.ToMarkdown
        End Function

        Public Iterator Function GenericEnumerator() As IEnumerator(Of Block) Implements Enumeration(Of Block).GenericEnumerator
            For Each item As Block In _blocks
                Yield item
            Next
        End Function
    End Class
End Namespace