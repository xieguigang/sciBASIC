#Region "Microsoft.VisualBasic::087e981ea681840e2c27bccafd0381e9, Data_science\MachineLearning\Bootstrapping\Node2Vec\Graph.vb"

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

    '   Total Lines: 244
    '    Code Lines: 164 (67.21%)
    ' Comment Lines: 58 (23.77%)
    '    - Xml Docs: 91.38%
    ' 
    '   Blank Lines: 22 (9.02%)
    '     File Size: 10.27 KB


    '     Class Graph
    ' 
    '         Constructor: (+2 Overloads) Sub New
    ' 
    '         Function: addNode, computeAliasEdge, getEdge, hasEdge, simulateWalks
    '                   sortedNeighborList, walk
    ' 
    '         Sub: addEdge, preprocess
    ' 
    ' 
    ' /********************************************************************************/

#End Region

Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.ApplicationServices.Terminal.ProgressBar
Imports Microsoft.VisualBasic.Data
Imports Microsoft.VisualBasic.Data.GraphTheory
Imports Microsoft.VisualBasic.Language
Imports Microsoft.VisualBasic.Math
Imports Edge = Microsoft.VisualBasic.Data.GraphTheory.VertexEdge
Imports Node = Microsoft.VisualBasic.Data.GraphTheory.Vertex

Namespace node2vec

    ''' <summary>
    ''' Created by freemso on 17-3-14.
    ''' </summary>
    Public Class Graph

        ReadOnly nodeSet As New HashSet(Of Node)()
        ReadOnly edgeSet As New HashSet(Of Edge)()
        ReadOnly directed As Boolean
        ReadOnly p, q As Double
        ReadOnly aliasNodes As New Dictionary(Of Node, AliasMethod)()
        ReadOnly aliasEdges As New Dictionary(Of Edge, AliasMethod)()

        ' 20261231 performance optimization for the large scale graph embedding:
        '
        ' 1. the sorted neighbors list cache for each node, keyed by node id
        ' 2. the edge hash map index, keyed by (src.id, dst.id), for replace
        '    the original O(|E|) linear scan of hasEdge/getEdge
        ReadOnly neighbors As New Dictionary(Of Integer, List(Of Node))()
        ReadOnly edgeMap As New Dictionary(Of Long, Edge)()
        ' the node hash map index, keyed by node id, for replace the original
        ' O(|V|) linear scan in addNode
        ReadOnly nodeMapId As New Dictionary(Of Integer, Node)()

        Sub New(Optional directed As Boolean = False, Optional p As Double = 1, Optional q As Double = 1)
            Me.directed = directed
            Me.p = p
            Me.q = q
        End Sub

        Sub New(graph As GraphTheory.Graph, Optional directed As Boolean = False, Optional p As Double = 1, Optional q As Double = 1)
            Call Me.New(directed, p, q)

            For Each edge As Edge In graph.graphEdges
                Call addEdge(
                    src:=addNode(edge.U.ID, edge.U.label),
                    dst:=addNode(edge.V.ID, edge.V.label),
                    weight:=If(edge.weight <= 0, 1, edge.weight)
                )
            Next

            Call preprocess()
        End Sub

        ''' <summary>
        ''' pre-processing of transition probabilities for guiding the random walks
        ''' </summary>
        ''' <remarks>
        ''' 20261231 performance optimization: build the adjacency list cache and the
        ''' edge hash map in O(|E|) time, instead of the original O(|V| * |E|) scans
        ''' over the node set and the edge set.
        ''' </remarks>
        Friend Sub preprocess()
            neighbors.Clear()
            edgeMap.Clear()

            For Each node As Vertex In nodeSet
                Call neighbors.Add(node.ID, New List(Of Node)())
            Next
            For Each edge As Edge In edgeSet
                edgeMap(edgeKey(edge.U, edge.V)) = edge
                Call neighbors(edge.U.ID).Add(edge.V)
            Next
            For Each pair As KeyValuePair(Of Integer, List(Of Node)) In neighbors
                Call pair.Value.Sort(Function(n) n.ID)
            Next

            For Each node As Vertex In nodeSet
                Dim neighborsList As List(Of Node) = neighbors(node.ID)

                ' isolated nodes has no neighbor, and then no transition probability data
                If neighborsList.Count > 0 Then
                    Dim probs As New List(Of Double)(neighborsList.Count)
                    Dim weightSum As Double = 0
                    For Each neighbor In neighborsList
                        ' assert has an edge
                        Dim weight = getEdge(node, neighbor).weight
                        probs.Add(weight)
                        weightSum += weight
                    Next
                    For i As Integer = 0 To probs.Count - 1
                        probs(i) = probs(i) / weightSum
                    Next
                    aliasNodes(node) = New AliasMethod(probs)
                End If
            Next
            For Each edge As Edge In edgeSet
                aliasEdges(edge) = computeAliasEdge(edge)
            Next
        End Sub

        <MethodImpl(MethodImplOptions.AggressiveInlining)>
        Private Shared Function edgeKey(src As Node, dst As Node) As Long
            Return (CLng(src.ID) << 32) Or CLng(CUInt(dst.ID))
        End Function

        ''' <summary>
        ''' to compute the alias method for an edge </summary>
        ''' <param name="edge"> the edge to compute </param>
        ''' <returns> the node2vec.AliasMethod object that store distribution information </returns>
        Private Function computeAliasEdge(edge As Edge) As AliasMethod
            Dim neighbors = sortedNeighborList(edge.V)
            Dim probs As List(Of Double) = New List(Of Double)()
            Dim weightSum As Double = 0
            For Each neighbor In neighbors
                Dim weight As Double
                If neighbor Is edge.U Then
                    weight = edge.weight / p
                ElseIf hasEdge(neighbor, edge.U) Then
                    weight = edge.weight
                Else
                    weight = edge.weight / q
                End If
                weightSum += weight
                probs.Add(weight)
            Next
            Dim norm = weightSum
            probs = probs.[Select](Function(aDouble, i) aDouble / norm).AsList()
            Return New AliasMethod(probs)
        End Function

        ''' <summary>
        ''' random walk in the graph starting from a node </summary>
        ''' <param name="walkLength"> the steps of this walk </param>
        ''' <param name="startNode"> the start node of this walk </param>
        ''' <returns> the path that we pass, expressed as a Node List </returns>
        Private Function walk(walkLength As Integer, startNode As Node) As IList(Of Node)
            Dim path As New List(Of Node)() From {startNode}

            While path.Count < walkLength
                Dim current = path(path.Count - 1) ' the last node on the path
                Dim neighbors = sortedNeighborList(current)
                If neighbors.Count > 0 Then
                    If path.Count = 1 Then
                        Dim nextIndex As Integer = aliasNodes(current).next()
                        path.Add(neighbors(nextIndex))
                    Else
                        Dim prev = path(path.Count - 2)
                        Dim nextIndex As Integer = aliasEdges(getEdge(prev, current)).next()
                        path.Add(neighbors(nextIndex))
                    End If
                Else
                    Exit While
                End If
            End While
            Return path
        End Function

        ''' <summary>
        ''' simulation of a bunch of walks </summary>
        ''' <param name="numWalks"> iteration times </param>
        ''' <param name="walkLength"> steps of every walk </param>
        ''' <returns> the list of paths that we've walked </returns>
        Public Overridable Iterator Function simulateWalks(numWalks As Integer, walkLength As Integer) As IEnumerable(Of IList(Of Node))
            Dim nodeList As New List(Of Node)(nodeSet)

            For Each i As Integer In Tqdm.Range(0, numWalks, wrap_console:=App.EnableTqdm)
                Call nodeList.Shuffle()

                For Each node As Node In nodeList
                    Yield walk(walkLength, node)
                Next
            Next
        End Function

        ''' <summary>
        ''' simulation of a bunch of walks in parallel threads for the large scale
        ''' graph embedding. 
        ''' </summary>
        ''' <param name="numWalks"> iteration times </param>
        ''' <param name="walkLength"> steps of every walk </param>
        ''' <returns>
        ''' the list of paths that we've walked. (the order of the walk results
        ''' is not deterministic)
        ''' </returns>
        ''' <remarks>
        ''' all of the graph topology data(<see cref="aliasNodes"/>, <see cref="aliasEdges"/>,
        ''' <see cref="edgeMap"/>, <see cref="neighbors"/>) are read-only after the
        ''' <see cref="preprocess"/> was called, and the random number generator is
        ''' thread-local, and then the walk steps could be running in parallel safely.
        ''' </remarks>
        Public Function SimulateWalksParallel(numWalks As Integer, walkLength As Integer) As IList(Of IList(Of Node))
            Dim nodeList As New List(Of Node)(nodeSet)
            Dim result As New List(Of IList(Of Node))(numWalks * nodeList.Count)

            For i As Integer = 0 To numWalks - 1
                Call nodeList.Shuffle()

                Dim walks As IList(Of Node)() = nodeList _
                    .AsParallel() _
                    .Select(Function(node) walk(walkLength, node)) _
                    .ToArray()

                Call result.AddRange(walks)
            Next

            Return result
        End Function

        ''' <summary>
        ''' get a node's neighbors in a sorted list
        ''' the set of the neighbors of node is defined as {x|node-->x}
        ''' sort the nodes according to its ids </summary>
        ''' <param name="node"> the node </param>
        ''' <returns> a sorted list of nodes </returns>
        ''' <remarks>
        ''' 20261231 performance optimization: the sorted neighbors list of each node
        ''' is cached after the <see cref="preprocess"/> was called, and then the
        ''' random walk steps can access this list in O(1) instead of re-scan the
        ''' whole graph node set and edge set in O(|V| * |E|).
        ''' </remarks>
        Private Function sortedNeighborList(node As Node) As IList(Of Node)
            If neighbors.ContainsKey(node.ID) Then
                Return neighbors(node.ID)
            End If

            Dim neighborList As New List(Of Node)()
            For Each n In nodeSet
                If hasEdge(node, n) Then
                    neighborList.Add(n) ' only node-->n
                End If
            Next
            Call neighborList.Sort(Function(n) n.ID)

            ' cache the result
            neighbors(node.ID) = neighborList
            Return neighborList
        End Function

        ''' <summary>
        ''' check whether there is an edge between two nodes
        ''' note that all the edges in the graph are directive </summary>
        ''' <param name="src"> node1 </param>
        ''' <param name="dst"> node2 </param>
        ''' <returns> true is there is an edge </returns>
        ''' <remarks>
        ''' 20261231 performance optimization: query the edge hash map index
        ''' in O(1) instead of the linear scan of the whole edge set in O(|E|).
        ''' </remarks>
        Private Function hasEdge(src As Node, dst As Node) As Boolean
            Return edgeMap.ContainsKey(edgeKey(src, dst))
        End Function

        ''' <summary>
        ''' get the edge between two nodes </summary>
        ''' <param name="src"> node1 </param>
        ''' <param name="dst"> node2 </param>
        ''' <returns> the edge, null is not exist such an edge </returns>
        Private Function getEdge(src As Node, dst As Node) As Edge
            Dim edge As Edge = Nothing

            If edgeMap.TryGetValue(edgeKey(src, dst), edge) Then
                Return edge
            Else
                Throw New MissingMemberException($"[{src.ID}]{src.label} -> [{dst.ID}]{dst.label}")
            End If
        End Function

        ''' <summary>
        ''' add a new edge to the graph
        ''' if such an edge already exists, update the weight
        ''' note that all the edges in the graph are directed
        ''' if the graph is not directed,
        ''' we just simply add two directed edges with the opposite directions
        ''' that connect two nodes </summary>
        ''' <param name="src"> first node of the edge </param>
        ''' <param name="dst"> second node of the edge </param>
        ''' <param name="weight"> of the edge </param>
        Friend Sub addEdge(src As Node, dst As Node, weight As Double)
            If directed Then
                If hasEdge(src, dst) Then
                    ' update the weight of the edge
                    getEdge(src, dst).weight = weight
                Else
                    Dim edge As New Edge(src, dst, weight)

                    ' add it to edge set
                    Call edgeSet.Add(edge)
                    ' update the edge index
                    edgeMap(edgeKey(src, dst)) = edge
                    ' invalidate the sorted neighbors list cache
                    Call neighbors.Clear()
                End If
            Else
                If hasEdge(src, dst) Then
                    ' update the weight of the edges
                    getEdge(src, dst).weight = weight
                    getEdge(dst, src).weight = weight
                Else
                    Dim edge1 As New Edge(src, dst, weight)
                    Dim edge2 As New Edge(dst, src, weight)

                    ' add it to edge set
                    Call edgeSet.Add(edge1)
                    Call edgeSet.Add(edge2)
                    ' update the edge index
                    edgeMap(edgeKey(src, dst)) = edge1
                    edgeMap(edgeKey(dst, src)) = edge2
                    ' invalidate the sorted neighbors list cache
                    Call neighbors.Clear()
                End If
            End If
        End Sub

        ''' <summary>
        ''' add a node with the id to the graph
        ''' if such a node already exists, return it and do nothing
        ''' if not, create a new node, add it to the graph and return it </summary>
        ''' <param name="id"> the id of the node </param>
        ''' <returns> the node found </returns>
        ''' <remarks>
        ''' 20261231 performance optimization: query the node id hash map index
        ''' in O(1) instead of the linear scan of the whole node set in O(|V|).
        ''' </remarks>
        Friend Function addNode(id As Integer, Optional label As String = Nothing) As Node
            Dim node As Node = Nothing

            If nodeMapId.TryGetValue(id, node) Then
                Return node
            End If

            ' not exists, create a new node with the id
            node = New Node(id) With {.label = If(label, id.ToString)}
            ' add it to the nodeSet
            Call nodeSet.Add(node)
            Call nodeMapId.Add(id, node)
            Return node
        End Function
    End Class

End Namespace
