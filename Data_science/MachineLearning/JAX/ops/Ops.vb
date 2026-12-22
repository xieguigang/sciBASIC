' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.Jax
'  ops/Ops.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.Jax.Core
Imports Microsoft.VisualBasic.MachineLearning.Jax.IR
Imports Microsoft.VisualBasic.MachineLearning.Jax.Backend

Namespace Jax.Ops

    ''' <summary>
    ''' 首期核心算子。参数可以是 JaxArray 或 Tracer。
    ''' </summary>
    Public Module Ops

        Public Function Scalar(value As Double, Optional dtype As DType = DType.Float64) As JaxArray
            Return JaxArray.Scalar(value, dtype)
        End Function

        Public Function Zeros(shape As Integer(), dtype As DType) As JaxArray
            Return JaxArray.Zeros(shape, dtype)
        End Function

        Public Function Ones(shape As Integer(), dtype As DType) As JaxArray
            Return JaxArray.Ones(shape, dtype)
        End Function

        Public Function Add(a As Object, b As Object) As Object
            Return TraceBinary("add", a, b)
        End Function

        Public Function Subtract(a As Object, b As Object) As Object
            Return TraceBinary("subtract", a, b)
        End Function

        Public Function Multiply(a As Object, b As Object) As Object
            Return TraceBinary("multiply", a, b)
        End Function

        Public Function Divide(a As Object, b As Object) As Object
            Return TraceBinary("divide", a, b)
        End Function

        Public Function Negate(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("negate", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Exp(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("exp", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Log(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("log", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Sqrt(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("sqrt", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Abs(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("abs", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Relu(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("relu", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Tanh(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("tanh", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Sigmoid(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("sigmoid", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Heaviside(a As Object) As Object
            Dim aval As Aval = AvalOf(a)
            Return TraceUnary("heaviside", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        Public Function Power(a As Object, exponent As Double) As Object
            Dim aval As Aval = AvalOf(a)
            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("exponent", exponent)

            Return TraceUnary("power", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), attrs)
        End Function

        Public Function MatMul(a As Object, b As Object) As Object
            Dim left As Aval = AvalOf(a)
            Dim right As Aval = AvalOf(b)

            If left.Shape.Length <> 2 OrElse right.Shape.Length <> 2 Then
                Throw New ArgumentException("首期 matmul 只支持二维矩阵")
            End If

            If left.Shape(1) <> right.Shape(0) Then
                Throw New ArgumentException($"matmul 维度不匹配：{left.Shape(1)} != {right.Shape(0)}")
            End If

            Dim output As New Aval({left.Shape(0), right.Shape(1)}, left.DType, left.DeviceId)
            Return TraceNary("matmul", {a, b}, {output}, New OpAttrs())
        End Function

        Public Function Transpose(a As Object) As Object
            Dim aval As Aval = AvalOf(a)

            If aval.Shape.Length <> 2 Then
                Throw New ArgumentException("首期 transpose 只支持二维矩阵")
            End If

            Dim output As New Aval({aval.Shape(1), aval.Shape(0)}, aval.DType, aval.DeviceId)
            Return TraceUnary("transpose", a, output, New OpAttrs())
        End Function

        Public Function Reshape(a As Object, shape As Integer()) As Object
            Dim aval As Aval = AvalOf(a)
            Call ShapeUtil.SizeOf(shape)

            If ShapeUtil.SizeOf(shape) <> aval.Length Then
                Throw New ArgumentException($"无法把 {aval.Length} 个元素 reshape 成 [{ShapeUtil.ShapeText(shape)}]")
            End If

            Dim output As New Aval(shape, aval.DType, aval.DeviceId)
            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("shape", CType(shape.Clone(), Integer()))

            Return TraceUnary("reshape", a, output, attrs)
        End Function

        Public Function BroadcastInDim(a As Object, shape As Integer()) As Object
            Dim aval As Aval = AvalOf(a)
            Call ShapeUtil.SizeOf(shape)

            Dim output As New Aval(shape, aval.DType, aval.DeviceId)
            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("shape", CType(shape.Clone(), Integer()))

            Return TraceUnary("broadcast_in_dim", a, output, attrs)
        End Function

        ''' <summary>把广播后的梯度沿被广播维度归约回目标形状。</summary>
        Public Function ReduceToShape(a As Object, shape As Integer()) As Object
            Dim aval As Aval = AvalOf(a)
            Call ShapeUtil.SizeOf(shape)

            Dim output As New Aval(shape, aval.DType, aval.DeviceId)
            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("shape", CType(shape.Clone(), Integer()))

            Return TraceUnary("sum_to_shape", a, output, attrs)
        End Function

        Public Function ReducedShape(shape As Integer(), axis As Integer?, keepdims As Boolean) As Integer()
            Return ReduceShape(shape, axis, keepdims)
        End Function

        Public Function ReduceSum(a As Object, axis As Integer?, keepdims As Boolean) As Object
            Return Reduce("reduce_sum", a, axis, keepdims)
        End Function

        Public Function ReduceMean(a As Object, axis As Integer?, keepdims As Boolean) As Object
            Return Reduce("reduce_mean", a, axis, keepdims)
        End Function

        Private Function Reduce(op As String, a As Object, axis As Integer?, keepdims As Boolean) As Object
            Dim aval As Aval = AvalOf(a)
            Dim outputShape As Integer() = ReduceShape(aval.Shape, axis, keepdims)
            Dim attrs As New OpAttrs()

            If axis.HasValue Then
                attrs = attrs.WithValue("axis", ShapeUtil.NormalizeAxis(axis.Value, aval.Shape.Length))
            End If

            attrs = attrs.WithValue("keepdims", keepdims)

            Return TraceUnary(op, a, New Aval(outputShape, aval.DType, aval.DeviceId), attrs)
        End Function

        Public Function Softmax(a As Object, Optional axis As Integer = -1) As Object
            Dim aval As Aval = AvalOf(a)
            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("axis", ShapeUtil.NormalizeAxis(axis, aval.Shape.Length))

            Return TraceUnary("softmax", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), attrs)
        End Function

        Public Function LogSoftmax(a As Object, Optional axis As Integer = -1) As Object
            Dim aval As Aval = AvalOf(a)
            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("axis", ShapeUtil.NormalizeAxis(axis, aval.Shape.Length))

            Return TraceUnary("log_softmax", a, New Aval(aval.Shape, aval.DType, aval.DeviceId), attrs)
        End Function

        Public Function ConvertElementType(a As Object, target As DType) As Object
            Dim aval As Aval = AvalOf(a)
            Dim output As New Aval(aval.Shape, target, aval.DeviceId)
            Dim attrs As OpAttrs = (New OpAttrs()).WithValue("dtype", target)

            Return TraceUnary("convert_element_type", a, output, attrs)
        End Function

        Public Function StopGradient(a As Object) As Object
            Dim aval As Aval = AvalOf(a)

            Return TraceUnary("stop_gradient", a,
                              New Aval(aval.Shape, aval.DType, aval.DeviceId), New OpAttrs())
        End Function

        ''' <summary>把多个同形数组沿新的第 0 轴堆叠。</summary>
        Public Function StackLeading(items As JaxArray()) As JaxArray
            If items Is Nothing OrElse items.Length = 0 Then
                Throw New ArgumentException("StackLeading 至少需要一个数组", NameOf(items))
            End If

            If items.Length = 1 Then
                Return items(0)
            End If

            Dim dtype As DType = items(0).DType
            Dim shape As Integer() = items(0).Shape

            For i As Integer = 1 To items.Length - 1
                If items(i).DType <> dtype Then
                    Throw New ArgumentException("StackLeading 要求所有数组 dtype 相同")
                End If

                If Not items(i).Shape.SequenceEqual(shape) Then
                    Throw New ArgumentException("StackLeading 要求所有数组形状相同")
                End If
            Next

            Dim outShape(shape.Length) As Integer
            outShape(0) = items.Length
            Call System.Array.Copy(shape, 0, outShape, 1, shape.Length)

            If dtype = DType.Float32 Then
                Dim result(items.Length * items(0).Length - 1) As Single

                For i As Integer = 0 To items.Length - 1
                    Call System.Array.Copy(items(i).AsSingleArray(), 0, result, i * items(i).Length, items(i).Length)
                Next

                Return JaxArray.Array(result, outShape, DType.Float32, items(0).DeviceId)
            Else
                Dim result(items.Length * items(0).Length - 1) As Double

                For i As Integer = 0 To items.Length - 1
                    Call System.Array.Copy(items(i).AsDoubleArray(), 0, result, i * items(i).Length, items(i).Length)
                Next

                Return JaxArray.Array(result, outShape, DType.Float64, items(0).DeviceId)
            End If
        End Function

        ''' <summary>取前导轴上的一个切片。</summary>
        Public Function SliceLeading(value As JaxArray, index As Integer) As JaxArray
            If value.Shape.Length = 0 Then
                Throw New ArgumentException("标量没有前导轴，不能切片")
            End If

            Dim count As Integer = value.Shape(0)

            If index < 0 OrElse index >= count Then
                Throw New ArgumentOutOfRangeException(NameOf(index))
            End If

            Dim outShape As Integer()

            If value.Shape.Length = 1 Then
                outShape = New Integer() {}
            Else
                ReDim outShape(value.Shape.Length - 2)
                Call System.Array.Copy(value.Shape, 1, outShape, 0, outShape.Length)
            End If

            Dim stride As Integer = ShapeUtil.SizeOf(outShape)

            If value.DType = DType.Float32 Then
                Dim source As Single() = value.AsSingleArray()
                Dim result(stride - 1) As Single
                Call System.Array.Copy(source, index * stride, result, 0, stride)
                Return JaxArray.Array(result, outShape, DType.Float32, value.DeviceId)
            Else
                Dim source As Double() = value.AsDoubleArray()
                Dim result(stride - 1) As Double
                Call System.Array.Copy(source, index * stride, result, 0, stride)
                Return JaxArray.Array(result, outShape, DType.Float64, value.DeviceId)
            End If
        End Function

        Friend Function AvalOf(value As Object) As Aval
            Dim tracer As Tracer = TryCast(value, Tracer)

            If tracer IsNot Nothing Then
                Return tracer.Aval
            End If

            Dim arrayValue As JaxArray = TryCast(value, JaxArray)

            If arrayValue IsNot Nothing Then
                Return arrayValue.Aval
            End If

            Throw New ArgumentException($"需要 JaxArray 或 Tracer，实际为 {If(value Is Nothing, "Nothing", value.GetType().FullName)}")
        End Function

        Friend Function AsJaxArray(value As Object, name As String) As JaxArray
            Dim result As JaxArray = TryCast(value, JaxArray)

            If result Is Nothing Then
                Throw New ArgumentException($"{name} 必须是具体 JaxArray；tracer 不能在此阶段读取数值", name)
            End If

            Return result
        End Function

        Private Function TraceBinary(op As String, a As Object, b As Object) As Object
            Dim left As Aval = AvalOf(a)
            Dim right As Aval = AvalOf(b)

            If left.DType <> right.DType Then
                Throw New ArgumentException(
                    $"二元算子 '{op}' 要求 dtype 相同，实际为 {left.DType.TypeName()} 与 {right.DType.TypeName()}")
            End If

            Dim shape As Integer() = ShapeUtil.BroadcastShape(left.Shape, right.Shape)
            Dim output As New Aval(shape, left.DType, left.DeviceId)

            Return TraceNary(op, {a, b}, {output}, New OpAttrs())
        End Function

        Private Function TraceUnary(op As String, a As Object, output As Aval, attrs As OpAttrs) As Object
            Return TraceNary(op, {a}, {output}, attrs)
        End Function

        Friend Function TraceNary(op As String, args As Object(), outputs As Aval(),
                                  attrs As OpAttrs) As Object
            Dim tracer As Tracer = Tracer.First(args)

            If tracer Is Nothing Then
                Dim concrete(args.Length - 1) As JaxArray

                For i As Integer = 0 To concrete.Length - 1
                    concrete(i) = AsJaxArray(args(i), $"参数 {i}")
                Next

                Dim result As JaxArray = JaxContext.Current.Backend.Execute(op, concrete, attrs, 0)
                Return result
            End If

            Dim context As TraceContext = tracer.Context
            Dim vars(args.Length - 1) As Var

            For i As Integer = 0 To args.Length - 1
                Dim itemTracer As Tracer = TryCast(args(i), Tracer)

                If itemTracer IsNot Nothing Then
                    If Not ReferenceEquals(itemTracer.Context, context) Then
                        Throw New InvalidOperationException("同一算子的 tracer 必须来自同一个 trace 层")
                    End If

                    vars(i) = itemTracer.Var
                Else
                    Dim arrayValue As JaxArray = AsJaxArray(args(i), $"参数 {i}")
                    vars(i) = context.Builder.AddLiteral(arrayValue)
                End If
            Next

            Dim outVars As Var() = context.Builder.AddEquation(op, vars, attrs, outputs)

            If outVars.Length = 1 Then
                Return New Tracer(context, outVars(0))
            End If

            Return outVars
        End Function

        Private Function ReduceShape(shape As Integer(), axis As Integer?, keepdims As Boolean) As Integer()
            If Not axis.HasValue Then
                If keepdims Then
                    Dim all(shape.Length - 1) As Integer

                    For i As Integer = 0 To all.Length - 1
                        all(i) = 1
                    Next

                    Return all
                End If

                Return New Integer() {}
            End If

            Dim resolved As Integer = ShapeUtil.NormalizeAxis(axis.Value, shape.Length)

            If keepdims Then
                Dim result As Integer() = CType(shape.Clone(), Integer())
                result(resolved) = 1
                Return result
            ElseIf shape.Length = 1 Then
                Return New Integer() {}
            Else
                Dim result(shape.Length - 2) As Integer
                Dim cursor As Integer = 0

                For i As Integer = 0 To shape.Length - 1
                    If i = resolved Then Continue For

                    result(cursor) = shape(i)
                    cursor += 1
                Next

                Return result
            End If
        End Function

    End Module

End Namespace
