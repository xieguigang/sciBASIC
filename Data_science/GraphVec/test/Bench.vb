' =============================================================================
' GraphVec 大型网络图嵌入性能基准测试
'
'   用法: dotnet run -- bench [nodes] [edges] [numWalks] [walkLength]
'
' 生成随机网络图, 分别测量:
'   1. node2vec 构图 + 预处理 (preprocess)
'   2. 随机游走 (simulateWalks)
'   3. CreateEmbedding (word2vec 训练)
'   4. Graph2Vec 整图嵌入 (SGT)
' =============================================================================

Imports System.Diagnostics
Imports Microsoft.VisualBasic.Data.GraphTheory
Imports Microsoft.VisualBasic.Math.LinearAlgebra

Module Bench

    ReadOnly sw As New Stopwatch

    ''' <summary>
    ''' 生成一个随机连通图
    ''' </summary>
    Function BuildRandomGraph(n As Integer, m As Integer) As Graph
        Dim g As New Graph
        Dim rnd As New Random(12345)
        Dim labels As String() = Enumerable.Range(0, n).Select(Function(i) "n" & i).ToArray

        For Each label As String In labels
            Call g.AddVertex(label)
        Next

        ' 生成 m 条随机边(双向), 保证简单图
        Dim added As Integer = 0

        While added < m
            Dim a As Integer = rnd.Next(n)
            Dim b As Integer = rnd.Next(n)

            If a <> b AndAlso Not g.ExistEdge(labels(a), labels(b)) Then
                Call g.AddEdge(labels(a), labels(b), weight:=1)
                Call g.AddEdge(labels(b), labels(a), weight:=1)
                added += 1
            End If
        End While

        Return g
    End Function

    Sub Run(args As String())
        Dim p As String() = args.Where(Function(s) Integer.TryParse(s, Nothing)).ToArray
        Dim n As Integer = If(p.Length > 0, Integer.Parse(p(0)), 200)
        Dim m As Integer = If(p.Length > 1, Integer.Parse(p(1)), 400)
        Dim numWalks As Integer = If(p.Length > 2, Integer.Parse(p(2)), 1)
        Dim walkLength As Integer = If(p.Length > 3, Integer.Parse(p(3)), 8)
        Dim dims As Integer = 16

        Console.WriteLine($"benchmark: |V|={n}, |E|={m}(undirected), numWalks={numWalks}, walkLength={walkLength}, dims={dims}")

        Dim g As Graph = BuildRandomGraph(n, m)

        ' --- 1. node2vec 构图 + 预处理 ---
        sw.Restart()
        Dim nodeGraph As New node2vec.Graph(g)
        sw.Stop()
        Console.WriteLine($"node2vec.Graph build + preprocess : {sw.ElapsedMilliseconds} ms")

        ' --- 2. 随机游走 ---
        sw.Restart()
        Dim walks As IList(Of IList(Of Vertex)) = nodeGraph _
            .simulateWalks(numWalks, walkLength) _
            .ToArray
        sw.Stop()
        Console.WriteLine($"simulateWalks ({walks.Count} walks)   : {sw.ElapsedMilliseconds} ms")

        ' --- 3. CreateEmbedding (word2vec) ---
        sw.Restart()
        Dim model = node2vec.Solver.CreateEmbedding(
            nodeGraph, numWalks:=numWalks, walkLength:=walkLength,
            dimensions:=dims, windowSize:=5)
        sw.Stop()
        Console.WriteLine($"CreateEmbedding (word2vec)        : {sw.ElapsedMilliseconds} ms")

        ' --- 4. Graph2Vec 整图嵌入 ---
        Dim g2v As New Graph2Vec(
            getVocabulary:=Function(v) v.label,
            other:="*")

        Call g2v.Setup(g.vertex.Select(Function(v) v.label).ToArray)

        sw.Restart()
        Dim vec As Double() = g2v.GraphVector(g, numWalks:=numWalks, walkLength:=walkLength)
        sw.Stop()
        Console.WriteLine($"Graph2Vec.GraphVector (SGT)       : {sw.ElapsedMilliseconds} ms (dim={vec.Length})")
    End Sub

End Module
