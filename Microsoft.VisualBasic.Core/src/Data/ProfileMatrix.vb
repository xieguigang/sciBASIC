Imports System.Linq
Imports System.Runtime.CompilerServices

Namespace ComponentModel.DataSourceModel

    ''' <summary>
    ''' 稀疏的「样本 x 术语」计数矩阵。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 内存布局采用「名称池 + CSR（Compressed Sparse Row，压缩稀疏行）」：
    ''' </para>
    ''' <list type="bullet">
    ''' <item>术语名与样本名在整张表之中各自只保存一份字符串实例（<c>termNames</c> / <c>rowNames</c>）；</item>
    ''' <item>全部非零元按行主序扁平存放于 <c>columns</c>（术语索引）与 <c>values</c>（计数）之中；</item>
    ''' <item>第 <c>i</c> 行的非零元区间为 <c>[rowOffsets(i), rowOffsets(i + 1))</c>，
    ''' 行内按术语索引有序，单点查找走二分。</item>
    ''' </list>
    ''' <para>
    ''' 对比原来的 <c>Dictionary(Of String, Dictionary(Of String, Integer))</c>：每个非零元的内存占用
    ''' 从约 70 字节（重复的字符串实例 + 字典条目 + 桶数组）降低到 8 字节，并且彻底消除了
    ''' 同一个术语在每一行各存一份字符串副本的重复浪费。
    ''' </para>
    ''' </remarks>
    Public Class ProfileMatrix

        ' ---- 名称池：每个术语/样本名在整个矩阵之中只保存一份字符串实例 ----

        ReadOnly termIds As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
        ReadOnly termNames As New List(Of String)

        ReadOnly rowIds As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
        ReadOnly rowNames As New List(Of String)

        ' ---- CSR 稀疏存储 ----

        ''' <summary>
        ''' 行起始偏移，长度恒为「行数 + 1」
        ''' </summary>
        ReadOnly rowOffsets As New List(Of Integer) From {0}

        ''' <summary>
        ''' 非零元的术语索引，行内升序
        ''' </summary>
        ReadOnly columns As New List(Of Integer)

        ''' <summary>
        ''' 非零元的计数值，与 <see cref="columns"/> 一一对应
        ''' </summary>
        ReadOnly values As New List(Of Integer)

        ''' <summary>
        ''' 全部样本的名称（按添加顺序）
        ''' </summary>
        Public ReadOnly Property names As IEnumerable(Of String)
            <MethodImpl(MethodImplOptions.AggressiveInlining)>
            Get
                Return rowNames
            End Get
        End Property

        ''' <summary>
        ''' 整张表中出现过的全部术语（每个术语仅出现一次）
        ''' </summary>
        Public ReadOnly Property terms As IEnumerable(Of String)
            <MethodImpl(MethodImplOptions.AggressiveInlining)>
            Get
                Return termNames
            End Get
        End Property

        ''' <summary>
        ''' 样本的数量
        ''' </summary>
        Public ReadOnly Property size As Integer
            Get
                Return rowNames.Count
            End Get
        End Property

        ''' <summary>
        ''' 非零元的总数量
        ''' </summary>
        Public ReadOnly Property nnz As Integer
            Get
                Return values.Count
            End Get
        End Property

        ''' <summary>
        ''' 获取某个样本的计数向量。
        ''' </summary>
        ''' <remarks>
        ''' 兼容旧接口：每次访问都会重新物化一个 <see cref="Dictionary(Of String, Integer)"/>，
        ''' 整表遍历的时候请改用 <see cref="GetRow"/> 或者 <see cref="GetCount"/>，
        ''' 避免为每一行都分配一个字典对象。样本不存在的时候返回 <c>Nothing</c>。
        ''' </remarks>
        Default Public ReadOnly Property Item(name As String) As Dictionary(Of String, Integer)
            Get
                Dim i As Integer

                If Not rowIds.TryGetValue(name, i) Then
                    Return Nothing
                End If

                Dim start As Integer = rowOffsets(i)
                Dim [stop] As Integer = rowOffsets(i + 1)
                Dim row As New Dictionary(Of String, Integer)([stop] - start, StringComparer.Ordinal)

                For j As Integer = start To [stop] - 1
                    ' key 直接复用名称池之中的字符串实例，不会产生新的字符串对象
                    row(termNames(columns(j))) = values(j)
                Next

                Return row
            End Get
        End Property

        ''' <summary>
        ''' 追加一个样本（一行数据）。
        ''' </summary>
        ''' <exception cref="ArgumentNullException"><paramref name="name"/> 为空</exception>
        ''' <exception cref="ArgumentException">样本名重复</exception>
        Public Sub Add(name As String, counts As Dictionary(Of String, Integer))
            If String.IsNullOrEmpty(name) Then
                Throw New ArgumentNullException(NameOf(name))
            End If
            If rowIds.ContainsKey(name) Then
                Throw New ArgumentException($"duplicated profile name: '{name}'", NameOf(name))
            End If

            Dim slots As Integer() = New Integer(counts.Count - 1) {}
            Dim hits As Integer() = New Integer(counts.Count - 1) {}
            Dim n As Integer = 0

            For Each pair As KeyValuePair(Of String, Integer) In counts
                If pair.Value = 0 Then
                    Continue For
                End If

                ' 术语字符串在这里被归并：整张表只保留第一个出现的实例
                slots(n) = getTermId(pair.Key)
                hits(n) = pair.Value
                n += 1
            Next

            ' 行内按术语索引排序，供 GetCount 之中的二分查找使用
            If n > 1 Then
                Call Array.Sort(slots, hits, 0, n)
            End If

            For i As Integer = 0 To n - 1
                Call columns.Add(slots(i))
                Call values.Add(hits(i))
            Next

            Call rowOffsets.Add(values.Count)
            Call rowIds.Add(name, rowNames.Count)
            Call rowNames.Add(name)
        End Sub

        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Function HasKey(name As String) As Boolean
            Return rowIds.ContainsKey(name)
        End Function

        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Public Function TryGetValue(name As String, ByRef val As Dictionary(Of String, Integer)) As Boolean
            val = Me(name)
            Return val IsNot Nothing
        End Function

        ''' <summary>
        ''' 查询某个样本之中某个术语的计数值；样本或者术语不存在的时候返回 0。
        ''' </summary>
        ''' <remarks>这个查询不会产生任何内存分配。</remarks>
        Public Function GetCount(name As String, term As String) As Integer
            Dim i As Integer
            Dim t As Integer

            If Not rowIds.TryGetValue(name, i) Then
                Return 0
            End If
            If Not termIds.TryGetValue(term, t) Then
                Return 0
            End If

            Dim start As Integer = rowOffsets(i)
            Dim [stop] As Integer = rowOffsets(i + 1)
            Dim idx As Integer = columns.BinarySearch(start, [stop] - start, t, Nothing)

            Return If(idx < 0, 0, values(idx))
        End Function

        ''' <summary>
        ''' 以「术语名 -> 计数」的形式只读遍历某个样本；遍历过程不会复制字符串，也不会分配字典。
        ''' </summary>
        ''' <remarks>
        ''' 样本不存在的时候返回一个空序列。这里每一次调用都会分配一个迭代器对象（约 32 字节），
        ''' 但是不会像 <see cref="Item"/> 那样为整行分配字典与桶数组。
        ''' </remarks>
        Public Function GetRow(name As String) As IEnumerable(Of KeyValuePair(Of String, Integer))
            Dim i As Integer

            If Not rowIds.TryGetValue(name, i) Then
                Return Enumerable.Empty(Of KeyValuePair(Of String, Integer))()
            End If

            Return iterateRow(rowOffsets(i), rowOffsets(i + 1))
        End Function

        Private Iterator Function iterateRow(start As Integer, [stop] As Integer) As IEnumerable(Of KeyValuePair(Of String, Integer))
            For i As Integer = start To [stop] - 1
                Yield New KeyValuePair(Of String, Integer)(termNames(columns(i)), values(i))
            Next
        End Function

        ''' <summary>
        ''' 构建完成之后调用：把内部的 <see cref="List(Of T)"/> 收缩到实际长度，
        ''' 释放容量翻倍增长所预留的余量（之后仍然可以继续 <see cref="Add"/>）。
        ''' </summary>
        Public Sub Freeze()
            Call columns.TrimExcess()
            Call values.TrimExcess()
            Call rowOffsets.TrimExcess()
            Call termNames.TrimExcess()
            Call rowNames.TrimExcess()
        End Sub

        Private Function getTermId(term As String) As Integer
            Dim id As Integer

            If termIds.TryGetValue(term, id) Then
                Return id
            End If

            id = termNames.Count
            Call termNames.Add(term)
            Call termIds.Add(term, id)

            Return id
        End Function

        Public Overrides Function ToString() As String
            Return $"{rowNames.Count} profiles with {termNames.Count} terms"
        End Function
    End Class
End Namespace
