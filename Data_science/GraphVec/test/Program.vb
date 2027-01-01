' =============================================================================
' GraphVec 图嵌入算法测试程序
'
' 使用 DebugAudit 模块记录测试审计结果:
'   1. AliasMethod 离散概率分布采样正确性
'   2. node2vec Graph 构图 + 随机游走 (simulateWalks/walk)
'   3. node2vec CreateEmbedding 节点向量嵌入
'   4. Graph2Vec 整图嵌入为向量
'
' 运行结束后输出审计报告: GraphVecTest-report.json
' =============================================================================

Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Data.GraphTheory
Imports Microsoft.VisualBasic.Linq
Imports Microsoft.VisualBasic.Math.LinearAlgebra

Module Program

    ReadOnly reportFile As String =
        App.CurrentDirectory & "/GraphVecTest-report.json"

    Sub Main()
        Dim cmd As String() = Environment.GetCommandLineArgs

        If cmd.Contains("bench") Then
            Call Bench.Run(cmd)
            Return
        End If

        If cmd.Contains("embedtest") Then
            Call EmbeddingTest.Run()
            Return
        End If

        If cmd.Contains("embedbench") Then
            Call EmbeddingTest.RunBenchmark()
            Return
        End If

        Dim failure0 As Integer = DebugAudit.FailureCount

        Call TestAliasMethod()
        Call TestNode2VecWalk()
        Call TestNode2VecEmbedding()
        Call TestGraph2Vec()
        Call TestGraph2VecDuplicateTerms()

        Dim failures As Integer = DebugAudit.FailureCount - failure0

        Console.WriteLine()
        Console.WriteLine($"total assertion failures: {failures}")
        Console.WriteLine(DebugAudit.Dump())
        Call DebugAudit.SaveReport(reportFile)
        Console.WriteLine($"audit report saved: {reportFile}")

        Environment.ExitCode = If(failures = 0, 0, 1)
    End Sub

    ''' <summary>
    ''' Test 1: AliasMethod 采样频率应该与输入的概率分布一致
    ''' </summary>
    Sub TestAliasMethod()
        Console.WriteLine("==> TestAliasMethod")
        Dim probs As Double() = {0.1, 0.2, 0.3, 0.4}
        Dim sampler As New node2vec.AliasMethod(probs.ToList)
        Const N As Integer = 200000
        Dim freq(3) As Integer

        For i As Integer = 1 To N
            freq(sampler.next()) += 1
        Next

        For j As Integer = 0 To 3
            Dim p As Double = freq(j) / CDbl(N)
            Dim err As Double = System.Math.Abs(p - probs(j))

            DebugAudit.Check(err < 0.01,
                $"AliasMethod freq[{j}] = {p.ToString("F4")} vs expected {probs(j)}, err = {err.ToString("F4")}")
        Next
    End Sub

    ''' <summary>
    ''' 构建一个 5 节点的测试图: A-B-C-D-E 环 + A-C 弦
    ''' </summary>
    Function BuildTestGraph() As Graph
        Dim g As New Graph
        Dim edges As String()() = {
            New String() {"A", "B"},
            New String() {"B", "C"},
            New String() {"C", "D"},
            New String() {"D", "E"},
            New String() {"E", "A"},
            New String() {"A", "C"}
        }

        Dim labels As String() = {"A", "B", "C", "D", "E"}

        For Each label As String In labels
            Call g.AddVertex(label)
        Next

        For Each e As String() In edges
            ' GraphTheory 的基类图是有向图, 构建无向测试图需要添加双向边
            Call g.AddEdge(e(0), e(1), weight:=1)
            Call g.AddEdge(e(1), e(0), weight:=1)
        Next

        Return g
    End Function

    ''' <summary>
    ''' Test 2: node2vec 随机游走
    ''' 每一条路径都应该起始于图中的一个节点，并且路径上相邻的两个节点
    ''' 在图中都存在一条边
    ''' </summary>
    Sub TestNode2VecWalk()
        Console.WriteLine("==> TestNode2VecWalk")
        Dim g As Graph = BuildTestGraph()
        Dim nodeGraph As New node2vec.Graph(g)
        Dim labels As New HashSet(Of String)(g.vertex.Select(Function(v) v.label))
        Const numWalks As Integer = 5
        Const walkLength As Integer = 10
        Dim nPaths As Integer = 0

        For Each path As IList(Of Vertex) In nodeGraph.simulateWalks(numWalks, walkLength)
            nPaths += 1

            DebugAudit.Check(path.Count > 0 AndAlso path.Count <= walkLength,
                $"walk length {path.Count} should be in (0, {walkLength}]")
            DebugAudit.Check(labels.Contains(path(0).label),
                $"walk start node '{path(0).label}' should be a graph vertex")

            For i As Integer = 0 To path.Count - 2
                DebugAudit.Check(g.ExistEdge(path(i).label, path(i + 1).label),
                    $"walk step '{path(i).label}' -> '{path(i + 1).label}' should be an edge in graph")
            Next
        Next

        ' 5 个节点 * 5 次游走 = 25 条路径
        DebugAudit.Check(nPaths = 5 * numWalks,
            $"walks count {nPaths} should be {5 * numWalks}")
    End Sub

    ''' <summary>
    ''' Test 3: node2vec 节点向量嵌入
    ''' 图中的每一个节点都应该有对应的一个向量，并且向量中不含有 NaN/Infinity
    ''' </summary>
    Sub TestNode2VecEmbedding()
        Console.WriteLine("==> TestNode2VecEmbedding")
        Dim g As Graph = BuildTestGraph()
        Dim nodeGraph As New node2vec.Graph(g)
        Dim dims As Integer = 8
        Dim model = node2vec.CreateEmbedding(
            nodeGraph,
            numWalks:=4,
            walkLength:=20,
            dimensions:=dims,
            windowSize:=5)

        Dim tokens As New HashSet(Of String)(model.tokens)

        DebugAudit.Check(model.tokens.Length > 0, "embedding output should not be empty")

        For Each v As Vertex In g.vertex
            DebugAudit.Check(tokens.Contains(v.label),
                $"node '{v.label}' should have an embedding vector")
        Next

        For Each pair In model.wordMap
            Dim data As Single() = pair.Value

            DebugAudit.Check(data.Length = dims,
                $"vector '{pair.Key}' dims {data.Length} should be {dims}")

            For Each x As Single In data
                DebugAudit.Check(Not Single.IsNaN(x) AndAlso Not Single.IsInfinity(x),
                    $"vector '{pair.Key}' contains NaN/Infinity value: {x}")
            Next
        Next
    End Sub

    ''' <summary>
    ''' Test 4: Graph2Vec 将整个图对象嵌入为一个向量
    ''' </summary>
    Sub TestGraph2Vec()
        Console.WriteLine("==> TestGraph2Vec")
        Dim g As Graph = BuildTestGraph()
        Dim g2v As New Graph2Vec(
            getVocabulary:=Function(v) v.label,
            other:="*")
        Dim labels As String() = g.vertex _
            .Select(Function(v) v.label) _
            .ToArray

        Call g2v.Setup(labels)

        Dim vector As Double() = g2v.GraphVector(g, numWalks:=30, walkLength:=15)

        DebugAudit.Check(vector IsNot Nothing, "Graph2Vec vector should not be Nothing")
        DebugAudit.Check(vector.Length > 0, "Graph2Vec vector should not be empty")

        If vector IsNot Nothing Then
            Dim nonzero As Integer = vector.Count(Function(x) System.Math.Abs(x) > 0.000001)

            DebugAudit.Capture("graph2vec_dim", vector.Length)
            DebugAudit.Capture("graph2vec_nonzero_features", nonzero)
            DebugAudit.Capture("graph2vec_vector", vector.Select(Function(x) x.ToString("G4")).ToArray)

            ' 测试图共有 6 条无向边 = 12 个有向转移:
            ' 图向量中非零的 SGT 特征应该来自图中真实存在的边转移,
            ' 而不是任意节点对(修复前只有 4 个非零特征, 且包含图中不存在的转移)
            DebugAudit.Check(nonzero >= 10,
                $"Graph2Vec vector should contains SGT features for graph edges, " &
                $"but only {nonzero} non-zero features found (dim = {vector.Length})")

            For Each x As Double In vector
                DebugAudit.Check(Not Double.IsNaN(x) AndAlso Not Double.IsInfinity(x),
                    $"Graph2Vec vector contains NaN/Infinity value: {x}")
            Next

            DebugAudit.Check(Not vector.All(Function(x) x = 0.0),
                "Graph2Vec vector should not be all zeros")
        End If
    End Sub

    ''' <summary>
    ''' Test 5: Graph2Vec Setup 收到重复词条的时候不应该抛出异常，
    ''' 并且重复调用 Setup 之后依然可以正常产出图向量
    ''' </summary>
    Sub TestGraph2VecDuplicateTerms()
        Console.WriteLine("==> TestGraph2VecDuplicateTerms")
        Dim g As Graph = BuildTestGraph()
        Dim g2v As New Graph2Vec(
            getVocabulary:=Function(v) v.label,
            other:="*")
        Dim labels As String() = g.vertex _
            .Select(Function(v) v.label) _
            .ToArray

        ' labels 数组中包含了重复的词条(每个词条出现两次)以及 other 词条
        Call g2v.Setup(labels.JoinIterates(labels).ToArray)

        Dim vector As Double() = g2v.GraphVector(g)

        DebugAudit.Check(vector IsNot Nothing AndAlso vector.Length > 0,
            "Graph2Vec should still produce a vector after Setup with duplicate terms")

        If vector IsNot Nothing Then
            For Each x As Double In vector
                DebugAudit.Check(Not Double.IsNaN(x) AndAlso Not Double.IsInfinity(x),
                    $"Graph2Vec vector contains NaN/Infinity value: {x}")
            Next
        End If
    End Sub

End Module
