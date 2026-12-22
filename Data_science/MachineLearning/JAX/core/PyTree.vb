' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  core/PyTree.vb
' /********************************************************************************/

Imports System.Collections
Imports System.Reflection
Imports System.Text

Namespace Jax.Core

    Public Enum PyTreeKind
        Leaf
        Array
        List
        Dictionary
        Tuple
    End Enum

    ''' <summary>
    ''' pytree 结构描述。只保存结构，不保存叶子值。
    ''' </summary>
    Public NotInheritable Class PyTreeDef

        Friend Sub New(kind As PyTreeKind,
                       Optional elementType As Type = Nothing,
                       Optional keys As String() = Nothing,
                       Optional children As PyTreeDef() = Nothing,
                       Optional tupleType As Type = Nothing)
            Me.Kind = kind
            Me.ElementType = elementType
            Me.Keys = If(keys, New String() {})
            Me.Children = If(children, New PyTreeDef() {})
            Me.TupleType = tupleType
        End Sub

        Public ReadOnly Property Kind As PyTreeKind
        Public ReadOnly Property ElementType As Type
        Public ReadOnly Property Keys As String()
        Public ReadOnly Property Children As PyTreeDef()
        Public ReadOnly Property TupleType As Type

        Public Function StructuralHash() As String
            Dim sb As New StringBuilder()

            Call AppendHash(sb)

            Return sb.ToString()
        End Function

        Friend Sub AppendHash(sb As StringBuilder)
            Call sb.Append(Me.Kind.ToString())

            If Me.ElementType IsNot Nothing Then
                Call sb.Append(":").Append(Me.ElementType.FullName)
            End If

            If Me.TupleType IsNot Nothing Then
                Call sb.Append(":").Append(Me.TupleType.FullName)
            End If

            If Me.Keys.Length > 0 Then
                Call sb.Append(":keys{").Append(String.Join(",", Me.Keys)).Append("}")
            End If

            Call sb.Append("[")

            For Each child As PyTreeDef In Me.Children
                Call child.AppendHash(sb)
                Call sb.Append(";")
            Next

            Call sb.Append("]")
        End Sub

    End Class

    Public NotInheritable Class PyTreeFlatten

        Friend Sub New(leaves As JaxArray(), treeDef As PyTreeDef)
            Me.Leaves = leaves
            Me.TreeDef = treeDef
        End Sub

        Public ReadOnly Property Leaves As JaxArray()
        Public ReadOnly Property TreeDef As PyTreeDef

    End Class

    ''' <summary>
    ''' 数组、列表、字符串键字典和元组的 flatten/unflatten。
    ''' </summary>
    Public Module PyTree

        Public Function Flatten(tree As Object) As PyTreeFlatten
            Dim leaves As New List(Of JaxArray)()
            Dim d As PyTreeDef = FlattenNode(tree, leaves)

            Return New PyTreeFlatten(leaves.ToArray(), d)
        End Function

        Public Function Unflatten(leaves As JaxArray(), treeDef As PyTreeDef) As Object
            Dim cursor As Integer = 0
            Return UnflattenNode(leaves, treeDef, cursor)
        End Function

        Public Function TreeLeaves(tree As Object) As JaxArray()
            Return Flatten(tree).Leaves
        End Function

        Public Function TreeMap(fn As Func(Of JaxArray, JaxArray), tree As Object) As Object
            Dim flat As PyTreeFlatten = Flatten(tree)
            Dim mapped(flat.Leaves.Length - 1) As JaxArray

            For i As Integer = 0 To mapped.Length - 1
                mapped(i) = fn(flat.Leaves(i))
            Next

            Return Unflatten(mapped, flat.TreeDef)
        End Function

        Private Function FlattenNode(value As Object, leaves As List(Of JaxArray)) As PyTreeDef
            If value Is Nothing Then
                Throw New ArgumentNullException(NameOf(value), "pytree 叶子不能为 Nothing")
            End If

            If TypeOf value Is JaxArray Then
                Call leaves.Add(DirectCast(value, JaxArray))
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
                Dim keys(dict.Count - 1) As String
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
                    keys(i) = sorted(i)
                    children(i) = FlattenNode(dict(sorted(i)), leaves)
                Next

                Return New PyTreeDef(PyTreeKind.Dictionary, elementType:=valueType,
                                     keys:=keys, children:=children)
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
                $"不支持的 pytree 节点类型：{valueType.FullName}；叶子必须是 JaxArray")
        End Function

        Private Function UnflattenNode(leaves As JaxArray(), d As PyTreeDef,
                                       ByRef cursor As Integer) As Object
            Select Case d.Kind
                Case PyTreeKind.Leaf
                    Dim leaf As JaxArray = leaves(cursor)
                    cursor += 1
                    Return leaf
                Case PyTreeKind.Array
                    If d.ElementType Is GetType(JaxArray) Then
                        Dim result(d.Children.Length - 1) As JaxArray

                        For i As Integer = 0 To result.Length - 1
                            result(i) = DirectCast(UnflattenNode(leaves, d.Children(i), cursor), JaxArray)
                        Next

                        Return result
                    Else
                        Dim result(d.Children.Length - 1) As Object

                        For i As Integer = 0 To result.Length - 1
                            result(i) = UnflattenNode(leaves, d.Children(i), cursor)
                        Next

                        Return result
                    End If
                Case PyTreeKind.List
                    Dim result As New List(Of Object)()

                    For Each child As PyTreeDef In d.Children
                        Call result.Add(UnflattenNode(leaves, child, cursor))
                    Next

                    Return result
                Case PyTreeKind.Dictionary
                    Dim result As New Dictionary(Of String, Object)(StringComparer.Ordinal)

                    For i As Integer = 0 To d.Keys.Length - 1
                        result(d.Keys(i)) = UnflattenNode(leaves, d.Children(i), cursor)
                    Next

                    Return result
                Case PyTreeKind.Tuple
                    If d.TupleType Is Nothing Then
                        Throw New InvalidOperationException("tuple pytree 缺少类型信息")
                    End If

                    Dim args(d.Children.Length - 1) As Object

                    For i As Integer = 0 To args.Length - 1
                        args(i) = UnflattenNode(leaves, d.Children(i), cursor)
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
