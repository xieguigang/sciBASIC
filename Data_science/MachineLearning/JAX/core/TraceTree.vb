' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  core/TraceTree.vb
' /********************************************************************************/

Imports System.Collections
Imports System.Reflection
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR

Namespace Jax.Core

    Public NotInheritable Class TraceFlatten

        Friend Sub New(leaves As Object(), treeDef As PyTreeDef)
            Me.Leaves = leaves
            Me.TreeDef = treeDef
        End Sub

        Public ReadOnly Property Leaves As Object()
        Public ReadOnly Property TreeDef As PyTreeDef

    End Class

    ''' <summary>
    ''' 支持 JaxArray 与 Tracer 叶子的 pytree 遍历；只用于 tracing，不读取数值。
    ''' </summary>
    Public Module TraceTree

        Public Function Flatten(tree As Object) As TraceFlatten
            Dim leaves As New List(Of Object)()
            Dim d As PyTreeDef = FlattenNode(tree, leaves)

            Return New TraceFlatten(leaves.ToArray(), d)
        End Function

        Public Function Replace(tree As Object, replacements As Object()) As Object
            Dim flat As TraceFlatten = Flatten(tree)
            Dim cursor As Integer = 0

            Return Unflatten(replacements, flat.TreeDef, cursor)
        End Function

        Public Function Unflatten(leaves As Object(), d As PyTreeDef) As Object
            Dim cursor As Integer = 0
            Return Unflatten(leaves, d, cursor)
        End Function

        Private Function FlattenNode(value As Object, leaves As List(Of Object)) As PyTreeDef
            If value Is Nothing Then
                Throw New ArgumentNullException(NameOf(value), "pytree 叶子不能为 Nothing")
            End If

            If TypeOf value Is JaxArray OrElse TypeOf value Is Tracer Then
                Call leaves.Add(value)
                Return New PyTreeDef(PyTreeKind.Leaf)
            End If

            Dim valueType As Type = value.GetType()

            If valueType.IsArray Then
                Dim arrayValue As Array = DirectCast(value, Array)
                Dim children(arrayValue.Length - 1) As PyTreeDef

                For i As Integer = 0 To arrayValue.Length - 1
                    children(i) = FlattenNode(arrayValue.GetValue(i), leaves)
                Next

                Return New PyTreeDef(PyTreeKind.Array, elementType:=valueType.GetElementType(),
                                     children:=children)
            End If

            If TypeOf value Is IDictionary Then
                Dim dict As IDictionary = DirectCast(value, IDictionary)
                Dim sorted(dict.Count - 1) As String

                If dict.Count = 0 Then
                    Return New PyTreeDef(PyTreeKind.Dictionary, elementType:=valueType,
                                         keys:=New String() {}, children:=New PyTreeDef() {})
                End If

                Dim i As Integer = 0

                For Each key As Object In dict.Keys
                    If Not TypeOf key Is String Then
                        Throw New NotSupportedException("pytree 字典只支持 String 键")
                    End If

                    sorted(i) = DirectCast(key, String)
                    i += 1
                Next

                Call System.Array.Sort(sorted, StringComparer.Ordinal)

                Dim children(sorted.Length - 1) As PyTreeDef

                For i = 0 To sorted.Length - 1
                    children(i) = FlattenNode(dict(sorted(i)), leaves)
                Next

                Return New PyTreeDef(PyTreeKind.Dictionary, elementType:=valueType,
                                     keys:=sorted, children:=children)
            End If

            If TypeOf value Is IList Then
                Dim list As IList = DirectCast(value, IList)
                Dim children(list.Count - 1) As PyTreeDef

                For i As Integer = 0 To list.Count - 1
                    children(i) = FlattenNode(list(i), leaves)
                Next

                Return New PyTreeDef(PyTreeKind.List, elementType:=valueType,
                                     children:=children)
            End If

            If IsTupleType(valueType) Then
                Dim props As PropertyInfo() = TupleProperties(valueType)
                Dim children(props.Length - 1) As PyTreeDef

                For i As Integer = 0 To props.Length - 1
                    children(i) = FlattenNode(props(i).GetValue(value), leaves)
                Next

                Return New PyTreeDef(PyTreeKind.Tuple, tupleType:=valueType,
                                     children:=children)
            End If

            Throw New NotSupportedException(
                $"不支持的 pytree 节点类型：{valueType.FullName}；叶子必须是 JaxArray 或 Tracer")
        End Function

        Private Function Unflatten(leaves As Object(), d As PyTreeDef,
                                   ByRef cursor As Integer) As Object
            Select Case d.Kind
                Case PyTreeKind.Leaf
                    Dim leaf As Object = leaves(cursor)
                    cursor += 1
                    Return leaf
                Case PyTreeKind.Array
                    Dim allArrays As Boolean = d.ElementType Is GetType(JaxArray)

                    If allArrays Then
                        For i As Integer = 0 To d.Children.Length - 1
                            If Not TypeOf leaves(cursor + i) Is JaxArray Then
                                allArrays = False
                                Exit For
                            End If
                        Next
                    End If

                    If allArrays Then
                        Dim result(d.Children.Length - 1) As JaxArray

                        For i As Integer = 0 To result.Length - 1
                            result(i) = DirectCast(Unflatten(leaves, d.Children(i), cursor), JaxArray)
                        Next

                        Return result
                    Else
                        Dim result(d.Children.Length - 1) As Object

                        For i As Integer = 0 To result.Length - 1
                            result(i) = Unflatten(leaves, d.Children(i), cursor)
                        Next

                        Return result
                    End If
                Case PyTreeKind.List
                    Dim result As New List(Of Object)()

                    For Each child As PyTreeDef In d.Children
                        Call result.Add(Unflatten(leaves, child, cursor))
                    Next

                    Return result
                Case PyTreeKind.Dictionary
                    Dim result As New Dictionary(Of String, Object)(StringComparer.Ordinal)

                    For i As Integer = 0 To d.Keys.Length - 1
                        result(d.Keys(i)) = Unflatten(leaves, d.Children(i), cursor)
                    Next

                    Return result
                Case PyTreeKind.Tuple
                    If d.TupleType Is Nothing Then
                        Throw New InvalidOperationException("tuple pytree 缺少类型信息")
                    End If

                    Dim args(d.Children.Length - 1) As Object

                    For i As Integer = 0 To args.Length - 1
                        args(i) = Unflatten(leaves, d.Children(i), cursor)
                    Next

                    Return Activator.CreateInstance(d.TupleType, args)
                Case Else
                    Throw New InvalidOperationException($"未知 pytree 节点：{d.Kind}")
            End Select
        End Function

        Private Function IsTupleType(t As Type) As Boolean
            If Not t.FullName.StartsWith("System.Tuple") AndAlso
               Not t.FullName.StartsWith("System.ValueTuple") Then
                Return False
            End If

            Return TupleProperties(t).Length > 0
        End Function

        Private Function TupleProperties(t As Type) As PropertyInfo()
            Dim props As New List(Of PropertyInfo)()

            For i As Integer = 1 To 8
                Dim p As PropertyInfo = t.GetProperty($"Item{i}")

                If p Is Nothing Then Exit For

                Call props.Add(p)
            Next

            Return props.ToArray()
        End Function

    End Module

End Namespace
