Imports Microsoft.VisualBasic.MachineLearning.PyTorch.autograd
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports std = System.Math

Namespace Tests

    ''' <summary>测试用的确定性数据与比较工具。</summary>
    Friend Module Fixtures

        ''' <summary>形状的元素总数。</summary>
        Friend Function SizeOf(shape As Integer()) As Integer
            Dim total As Integer = 1

            For Each size As Integer In shape
                total *= size
            Next

            Return total
        End Function

        ''' <summary>
        ''' 生成确定性的伪随机序列（避免每次运行波动）。
        ''' </summary>
        ''' <param name="count">元素个数</param>
        ''' <param name="seedValue">种子</param>
        ''' <param name="scale">缩放（默认 1，取值范围 [-1, 1]）</param>
        ''' <param name="offset">平移</param>
        Friend Function Pattern(count As Integer, seedValue As Integer,
                                Optional scale As Double = 1.0, Optional offset As Double = 0.0) As Double()
            Dim result(count - 1) As Double
            Dim state As Long = (seedValue * 1103515245L + 12345L) And &H7FFFFFFFL

            For i As Integer = 0 To count - 1
                state = (state * 1103515245L + 12345L) And &H7FFFFFFFL
                result(i) = ((state Mod 20000L) / 10000.0 - 1.0) * scale + offset
            Next

            Return result
        End Function

        ''' <summary>构造数据在 [-1, 1] 的变量。</summary>
        Friend Function MakeVariable(shape As Integer(), seedValue As Integer,
                                     Optional requiresGrad As Boolean = True) As Variable
            Return New Variable(New Tensor(Pattern(SizeOf(shape), seedValue), shape), requiresGrad)
        End Function

        ''' <summary>构造数据在 [0.5, 1.5] 的变量（供 log / sqrt / 除法使用）。</summary>
        Friend Function MakePositiveVariable(shape As Integer(), seedValue As Integer,
                                             Optional requiresGrad As Boolean = True) As Variable
            Return New Variable(New Tensor(Pattern(SizeOf(shape), seedValue, 0.5, 1.0), shape), requiresGrad)
        End Function

        ''' <summary>构造不需要梯度的常量变量。</summary>
        Friend Function MakeConstant(shape As Integer(), seedValue As Integer) As Variable
            Return MakeVariable(shape, seedValue, requiresGrad:=False)
        End Function

        Friend Function MaxAbsDifference(a As Double(), b As Double()) As Double
            If a Is Nothing OrElse b Is Nothing OrElse a.Length <> b.Length Then
                Return Double.PositiveInfinity
            End If

            Dim max As Double = 0.0

            For i As Integer = 0 To a.Length - 1
                Dim delta As Double = std.Abs(a(i) - b(i))

                If delta > max Then
                    max = delta
                End If
            Next

            Return max
        End Function

        ''' <summary>形状的文本形式，例如 <c>5,2</c>。</summary>
        Friend Function ShapeText(shape As Integer()) As String
            Return String.Join(",", shape)
        End Function

    End Module

End Namespace
