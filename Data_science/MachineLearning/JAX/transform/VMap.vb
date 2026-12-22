' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  transform/VMap.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Ops

Namespace Jax.Transform

    ''' <summary>
    ''' 前导轴自动向量化。in_axes 支持对 pytree 每个叶子指定 0 或 Nothing。
    ''' </summary>
    Public Module VMapTransform

        Public Function Apply(f As JaxFunction,
                              Optional inAxes As Object() = Nothing,
                              Optional outAxis As Integer = 0) As JaxFunction
            If f Is Nothing Then Throw New ArgumentNullException(NameOf(f))
            If outAxis <> 0 Then
                Throw New NotSupportedException("首期 VMap 只支持 out_axes=0")
            End If

            Return Function(args As Object()) ApplyCore(f, args, inAxes)
        End Function

        Private Function ApplyCore(f As JaxFunction, args As Object(), inAxes As Object()) As Object
            Dim outerTracer As Tracer = Tracer.First(args)

            If outerTracer IsNot Nothing Then
                Return ApplyAbstract(f, args, inAxes, outerTracer.Context)
            End If

            Return ApplyConcrete(f, args, inAxes)
        End Function

        Private Function SpecsForArg(inAxes As Object(), argIndex As Integer,
                                     leafCount As Integer) As Integer?()
            Dim result(leafCount - 1) As Integer?

            If inAxes Is Nothing OrElse argIndex >= inAxes.Length Then
                For i As Integer = 0 To result.Length - 1
                    result(i) = 0
                Next

                Return result
            End If

            Dim spec As Object = inAxes(argIndex)

            If spec Is Nothing Then
                Return result
            End If

            If TypeOf spec Is Integer Then
                Dim value As Integer = Convert.ToInt32(spec)

                For i As Integer = 0 To result.Length - 1
                    result(i) = value
                Next

                Return result
            End If

            If TypeOf spec Is Array Then
                Dim values As Array = DirectCast(spec, Array)

                If values.Length <> leafCount Then
                    Throw New ArgumentException(
                        $"in_axes 的叶子数 {values.Length} 与参数 pytree 叶子数 {leafCount} 不一致")
                End If

                For i As Integer = 0 To result.Length - 1
                    Dim value As Object = values.GetValue(i)

                    If value IsNot Nothing Then
                        result(i) = Convert.ToInt32(value)
                    End If
                Next

                Return result
            End If

            Throw New ArgumentException("in_axes 的每个参数必须是 Integer、Nothing 或逐叶子的 Integer/Nothing 数组")
        End Function

        Private Function ApplyConcrete(f As JaxFunction, args As Object(), inAxes As Object()) As Object
            Dim batchSize As Integer = -1
            Dim axisSpecs(args.Length - 1)() As Integer?

            For i As Integer = 0 To args.Length - 1
                Dim flat As TraceFlatten = TraceTree.Flatten(args(i))
                axisSpecs(i) = SpecsForArg(inAxes, i, flat.Leaves.Length)

                For j As Integer = 0 To axisSpecs(i).Length - 1
                    If Not axisSpecs(i)(j).HasValue Then Continue For

                    If axisSpecs(i)(j).Value <> 0 Then
                        Throw New NotSupportedException("首期 VMap 只支持映射前导轴 0")
                    End If

                    Dim arrayValue As JaxArray = DirectCast(flat.Leaves(j), JaxArray)

                    If arrayValue.Shape.Length = 0 Then
                        Throw New ArgumentException("不能对零维标量做 VMap")
                    End If

                    If batchSize < 0 Then
                        batchSize = arrayValue.Shape(0)
                    ElseIf batchSize <> arrayValue.Shape(0) Then
                        Throw New ArgumentException("所有被映射叶子的 batch 大小必须一致")
                    End If
                Next
            Next

            If batchSize < 0 Then
                Throw New ArgumentException("VMap 至少需要一个 in_axes=0 的输入")
            End If

            Dim results(batchSize - 1)() As JaxArray
            Dim outputDef As PyTreeDef = Nothing

            Call System.Threading.Tasks.Parallel.For(0, batchSize,
                Sub(index)
                    Dim sliced(args.Length - 1) As Object

                    For i As Integer = 0 To args.Length - 1
                        sliced(i) = SliceArgument(args(i), axisSpecs(i), index)
                    Next

                    Dim outputFlat As PyTreeFlatten = PyTree.Flatten(f(sliced))
                    results(index) = outputFlat.Leaves

                    If index = 0 Then
                        outputDef = outputFlat.TreeDef
                    End If
                End Sub)

            Dim stacked(results(0).Length - 1) As JaxArray

            For outputIndex As Integer = 0 To stacked.Length - 1
                Dim items(batchSize - 1) As JaxArray

                For i As Integer = 0 To batchSize - 1
                    items(i) = results(i)(outputIndex)
                Next

                stacked(outputIndex) = Ops.StackLeading(items)
            Next

            Return TraceTree.Unflatten(stacked, outputDef)
        End Function

        Private Function SliceArgument(arg As Object, axes As Integer?(), index As Integer) As Object
            Dim flat As TraceFlatten = TraceTree.Flatten(arg)

            If flat.Leaves.Length <> axes.Length Then
                Throw New ArgumentException("in_axes 与参数 pytree 的叶子数不一致")
            End If

            Dim leaves(flat.Leaves.Length - 1) As Object

            For i As Integer = 0 To leaves.Length - 1
                If axes(i).HasValue Then
                    leaves(i) = Ops.SliceLeading(DirectCast(flat.Leaves(i), JaxArray), index)
                Else
                    leaves(i) = flat.Leaves(i)
                End If
            Next

            Return TraceTree.Unflatten(leaves, flat.TreeDef)
        End Function

        Private Function ApplyAbstract(f As JaxFunction, args As Object(), inAxes As Object(),
                                        outer As TraceContext) As Object
            Dim nested As New TraceContext("vmap", Nothing)
            Dim outerFlat As New List(Of Var)()
            Dim mapped As New List(Of Boolean)()
            Dim nestedArgs(args.Length - 1) As Object
            Dim batchSize As Integer = -1

            For i As Integer = 0 To args.Length - 1
                Dim flat As TraceFlatten = TraceTree.Flatten(args(i))
                Dim leafAxes As Integer?() = SpecsForArg(inAxes, i, flat.Leaves.Length)
                Dim nestedLeaves(flat.Leaves.Length - 1) As Object

                For j As Integer = 0 To flat.Leaves.Length - 1
                    Dim leaf As Object = flat.Leaves(j)
                    Dim aval As Aval = Ops.AvalOf(leaf)
                    Dim outerVar As Var

                    If TypeOf leaf Is Tracer Then
                        outerVar = DirectCast(leaf, Tracer).Var
                    Else
                        outerVar = outer.Builder.AddLiteral(DirectCast(leaf, JaxArray))
                    End If

                    Call outerFlat.Add(outerVar)

                    Dim isMapped As Boolean = leafAxes(j).HasValue

                    If isMapped Then
                        If leafAxes(j).Value <> 0 Then
                            Throw New NotSupportedException("首期 VMap 只支持映射前导轴 0")
                        End If

                        If aval.Shape.Length = 0 Then
                            Throw New ArgumentException("不能对零维标量做 VMap")
                        End If

                        If batchSize < 0 Then
                            batchSize = aval.Shape(0)
                        ElseIf batchSize <> aval.Shape(0) Then
                            Throw New ArgumentException("所有被映射叶子的 batch 大小必须一致")
                        End If
                    End If

                    Call mapped.Add(isMapped)

                    Dim nestedShape As Integer()

                    If isMapped Then
                        nestedShape = aval.Shape.Skip(1).ToArray()
                    Else
                        nestedShape = aval.Shape
                    End If

                    Dim nestedVar As Var = nested.Builder.NewInput(
                        New Aval(nestedShape, aval.DType, aval.DeviceId))

                    nestedLeaves(j) = New Tracer(nested, nestedVar)
                Next

                nestedArgs(i) = TraceTree.Replace(args(i), nestedLeaves)
            Next

            If batchSize < 0 Then
                Throw New ArgumentException("VMap 至少需要一个 in_axes=0 的输入")
            End If

            Dim output As Object = f(nestedArgs)
            Dim outputFlat As TraceFlatten = TraceTree.Flatten(output)
            Dim outVars(outputFlat.Leaves.Length - 1) As Var
            Dim outputAvals(outVars.Length - 1) As Aval

            For i As Integer = 0 To outVars.Length - 1
                Dim tracer As Tracer = DirectCast(outputFlat.Leaves(i), Tracer)
                outVars(i) = tracer.Var

                Dim outputShape(tracer.Aval.Shape.Length) As Integer
                outputShape(0) = batchSize
                Call System.Array.Copy(tracer.Aval.Shape, 0, outputShape, 1, tracer.Aval.Shape.Length)

                outputAvals(i) = New Aval(outputShape, tracer.Aval.DType, tracer.Aval.DeviceId)
            Next

            Dim nestedJaxpr As Jaxpr = nested.Builder.Finish("vmap", outVars)
            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("jaxpr", nestedJaxpr)
            attrs = attrs.WithValue("mapped", mapped.ToArray())
            attrs = attrs.WithValue("batchSize", batchSize)

            Dim outputVars As Var() = outer.Builder.AddEquation(
                "vmap_call", outerFlat.ToArray(), attrs, outputAvals)

            Dim outputTracers(outputVars.Length - 1) As Tracer

            For i As Integer = 0 To outputTracers.Length - 1
                outputTracers(i) = New Tracer(outer, outputVars(i))
            Next

            Return TraceTree.Unflatten(outputTracers, outputFlat.TreeDef)
        End Function

    End Module

End Namespace
