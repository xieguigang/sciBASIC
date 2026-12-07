Imports System.Text

Namespace IO.CSVFile

    ' =========================================================================
    ' CsvTokenizer — RFC 4180 单行分词器
    ' =========================================================================
    Public Module RFC4180CsvTokenizer

        ''' <summary>
        ''' 把一行 CSV 文本切成字段，追加到 <paramref name="fields"/>（先清空）。
        '''
        ''' 规则：双引号包裹的字段内部，逗号与换行都视为普通字符；引号内两个连续
        ''' 双引号（""）表示一个字面双引号。
        '''
        ''' 性能取舍：无引号字段走 <c>Substring</c> 切片，只有确实含引号
        ''' （或引号转义）的字段才落到 <see cref="StringBuilder"/>。单个菌株文件
        ''' 有 2652 行 × 13 列 ≈ 3.4 万字段，33 个文件约 114 万字段，
        ''' 逐字段分配 StringBuilder 会把常数因子放大一个数量级。
        ''' </summary>
        Public Sub Tokenize(line As String, fields As List(Of String), buffer As StringBuilder)
            Call fields.Clear()

            If line Is Nothing Then
                Call fields.Add("")
            Else
                Call ParseInternal(line, fields, buffer)
            End If
        End Sub

        Private Sub ParseInternal(line As String, fields As List(Of String), buffer As StringBuilder)
            Dim n As Integer = line.Length
            Dim start As Integer = 0
            Dim i As Integer = 0
            Dim inQuotes As Boolean = False
            Dim escaped As Boolean = False
            Dim quoted As Boolean = False

            Do
                ' ---- 行尾收尾 ----
                If i >= n Then
                    If inQuotes Then
                        ' 引号未闭合：剩余内容整体收尾，剩余部分由调用方
                        ' （IsUnterminated + 续行）负责
                        If Not quoted AndAlso n > start Then buffer.Append(line, start, n - start)
                    Else
                        If n > start Then
                            fields.Add(If(quoted, buffer.ToString(), line.Substring(start, n - start)))
                        Else
                            fields.Add("")
                        End If
                    End If

                    Exit Do
                End If

                Dim ch As Char = line(i)

                If inQuotes Then
                    If escaped Then
                        ' "" → 字面双引号
                        buffer.Append(ch)
                        escaped = False
                    ElseIf ch = """"c Then
                        If i + 1 < n AndAlso line(i + 1) = """"c Then
                            escaped = True
                        Else
                            inQuotes = False
                        End If
                    Else
                        ' 引号内的逗号、换行都是普通字符
                        buffer.Append(ch)
                    End If
                ElseIf ch = """"c Then
                    ' 字段中途出现引号：视为引号包裹的起点，
                    ' 引号之前的片段先落进 buffer
                    If Not quoted Then
                        buffer.Clear()

                        If i > start Then buffer.Append(line, start, i - start)

                        quoted = True
                    End If

                    inQuotes = True
                ElseIf ch = ","c Then
                    If i > start Then
                        fields.Add(If(quoted, buffer.ToString(), line.Substring(start, i - start)))
                    Else
                        fields.Add("")
                    End If

                    buffer.Clear()
                    quoted = False
                    start = i + 1
                End If

                i += 1
            Loop
        End Sub

        ''' <summary>该行是否以未闭合的引号结束（说明记录被折行）。</summary>
        Public Function IsUnterminated(line As String) As Boolean
            If String.IsNullOrEmpty(line) Then Return False

            Dim inQuotes As Boolean = False

            For i As Integer = 0 To line.Length - 1
                If line(i) <> """"c Then Continue For

                If inQuotes AndAlso i + 1 < line.Length AndAlso line(i + 1) = """"c Then
                    i += 1
                Else
                    inQuotes = Not inQuotes
                End If
            Next

            Return inQuotes
        End Function
    End Module

End Namespace