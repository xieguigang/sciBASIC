' ============================================================
' SparseLinear.vb - 结构化掩码稀疏矩阵乘（推理加速）
' ============================================================
' 代谢模型中的循环权重 W / 输入权重 U 在 ApplyStructuralMasks 之后
' 绝大多数元素为 0（邻接掩码/参与掩码只有少量非零），但稠密 MatMul
' 仍会遍历完整的 m×m 与 (r+nB)×m 矩阵。
'
' 这里按掩码构造 CSC 稀疏结构，并把当前权重值缓存为连续数组：
'   * 结构（行索引）按 mask Tensor 缓存，W/Wf 共用 AdjacencyMask，
'     U/Uf 共用 InputMask；
'   * 数值按 weight Tensor 缓存，模板与克隆共享同一权重 Tensor 时自动命中；
'   * 以 Tensor.Version 做失效检查，训练改写权重后会自动重建。
' 计算本身按输出列分块并行（受 SimdParallel.SerialScope 控制）。
' ============================================================

Imports System.Runtime.CompilerServices
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Microsoft.VisualBasic.Math.SIMD

''' <summary>稀疏掩码的 CSC 结构（列压缩）</summary>
Friend NotInheritable Class SparseMatrixPattern

    Public ReadOnly Rows As Integer
    Public ReadOnly Cols As Integer
    ''' <summary>长度 cols + 1 的列起始偏移</summary>
    Public ReadOnly Starts As Integer()
    ''' <summary>按列连续存放的非零行下标，长度 = NonZeros</summary>
    Public ReadOnly Indices As Integer()
    Public ReadOnly NonZeros As Integer
    Public ReadOnly MaskVersion As Long

    Public Sub New(rows As Integer, cols As Integer, starts As Integer(), indices As Integer(), version As Long)
        Me.Rows = rows
        Me.Cols = cols
        Me.Starts = starts
        Me.Indices = indices
        Me.NonZeros = indices.Length
        Me.MaskVersion = version
    End Sub

End Class

''' <summary>某个权重张量在给定掩码下的稀疏数值矩阵</summary>
Friend NotInheritable Class SparseLinearMatrix

    Public ReadOnly Pattern As SparseMatrixPattern
    ''' <summary>与 Pattern.Indices 对齐的权重值（列主序）</summary>
    Public ReadOnly Values As Double()
    Public ReadOnly WeightVersion As Long
    Public ReadOnly MaskVersion As Long
    Public ReadOnly MaskRef As Tensor

    Public Sub New(pattern As SparseMatrixPattern,
                   values As Double(),
                   weightVersion As Long,
                   maskVersion As Long,
                   maskRef As Tensor)
        Me.Pattern = pattern
        Me.Values = values
        Me.WeightVersion = weightVersion
        Me.MaskVersion = maskVersion
        Me.MaskRef = maskRef
    End Sub

End Class

Friend Module SparseLinear

    Private ReadOnly _patterns As New ConditionalWeakTable(Of Tensor, SparseMatrixPattern)
    Private ReadOnly _matrices As New ConditionalWeakTable(Of Tensor, SparseLinearMatrix)
    Private ReadOnly _sync As New Object()

    ''' <summary>
    ''' 取权重张量在掩码下的稀疏矩阵；形状不匹配或构建失败时返回 False（调用方回退稠密路径）。
    ''' </summary>
    Public Function TryGetMatrix(weight As Tensor,
                                 mask As Tensor,
                                 ByRef matrix As SparseLinearMatrix) As Boolean
        matrix = Nothing

        If weight Is Nothing OrElse mask Is Nothing Then Return False
        If weight.Shape Is Nothing OrElse mask.Shape Is Nothing Then Return False
        If weight.Shape.Length <> 2 OrElse mask.Shape.Length <> 2 Then Return False

        Dim rows As Integer = weight.Shape(0)
        Dim cols As Integer = weight.Shape(1)

        If mask.Shape(0) <> rows OrElse mask.Shape(1) <> cols Then Return False
        If weight.Data Is Nothing OrElse mask.Data Is Nothing Then Return False

        Dim weightVersion As Long = weight.Version
        Dim maskVersion As Long = mask.Version
        Dim entry As SparseLinearMatrix = Nothing

        If _matrices.TryGetValue(weight, entry) AndAlso
           entry.WeightVersion = weightVersion AndAlso
           entry.MaskVersion = maskVersion AndAlso
           ReferenceEquals(entry.MaskRef, mask) Then

            matrix = entry
            Return True
        End If

        SyncLock _sync
            If _matrices.TryGetValue(weight, entry) AndAlso
               entry.WeightVersion = weightVersion AndAlso
               entry.MaskVersion = maskVersion AndAlso
               ReferenceEquals(entry.MaskRef, mask) Then

                matrix = entry
                Return True
            End If

            Dim pattern As SparseMatrixPattern = GetOrBuildPattern(mask, rows, cols, maskVersion)

            If pattern Is Nothing Then Return False

            Dim values(pattern.NonZeros - 1) As Double
            Dim wd As Double() = weight.Data
            Dim indices As Integer() = pattern.Indices
            Dim starts As Integer() = pattern.Starts

            For j As Integer = 0 To cols - 1
                Dim p As Integer = starts(j)
                Dim q As Integer = starts(j + 1)

                While p < q
                    values(p) = wd(indices(p) * cols + j)
                    p += 1
                End While
            Next

            entry = New SparseLinearMatrix(pattern, values, weightVersion, maskVersion, mask)
            Call _matrices.Remove(weight)
            Call _matrices.Add(weight, entry)
            matrix = entry
            Return True
        End SyncLock
    End Function

    Private Function GetOrBuildPattern(mask As Tensor,
                                       rows As Integer,
                                       cols As Integer,
                                       maskVersion As Long) As SparseMatrixPattern

        Dim cached As SparseMatrixPattern = Nothing

        If _patterns.TryGetValue(mask, cached) AndAlso
           cached.Rows = rows AndAlso cached.Cols = cols AndAlso
           cached.MaskVersion = maskVersion Then

            Return cached
        End If

        Dim md As Double() = mask.Data
        Dim counts(cols - 1) As Integer

        For i As Integer = 0 To rows - 1
            Dim off As Integer = i * cols

            For j As Integer = 0 To cols - 1
                If md(off + j) <> 0.0 Then
                    counts(j) += 1
                End If
            Next
        Next

        Dim starts(cols) As Integer
        Dim total As Integer = 0

        For j As Integer = 0 To cols - 1
            starts(j) = total
            total += counts(j)
        Next

        starts(cols) = total

        Dim indices(total - 1) As Integer

        If total > 0 Then
            Dim nextPos(cols - 1) As Integer

            Call Array.Copy(starts, nextPos, cols)

            For i As Integer = 0 To rows - 1
                Dim off As Integer = i * cols

                For j As Integer = 0 To cols - 1
                    If md(off + j) <> 0.0 Then
                        Dim p As Integer = nextPos(j)
                        indices(p) = i
                        nextPos(j) = p + 1
                    End If
                Next
            Next
        End If

        Dim pattern As New SparseMatrixPattern(rows, cols, starts, indices, maskVersion)

        Call _patterns.Remove(mask)
        Call _patterns.Add(mask, pattern)
        Return pattern
    End Function

    ''' <summary>
    ''' 计算 z = bias + recInput · recMatrix + inpInput · inpMatrix，结果写入 output（长度 = cols）。
    ''' 两个矩阵必须共享相同的输出列数。
    ''' </summary>
    Public Function LinearCombined(rec As SparseLinearMatrix,
                                   recInput As Double(),
                                   inp As SparseLinearMatrix,
                                   inpInput As Double(),
                                   bias As Double(),
                                   output As Double()) As Boolean

        If rec Is Nothing OrElse inp Is Nothing Then Return False
        If recInput Is Nothing OrElse inpInput Is Nothing OrElse bias Is Nothing OrElse output Is Nothing Then Return False

        Dim p1 As SparseMatrixPattern = rec.Pattern
        Dim p2 As SparseMatrixPattern = inp.Pattern
        Dim cols As Integer = p1.Cols

        If p2.Cols <> cols Then Return False
        If recInput.Length < p1.Rows OrElse inpInput.Length < p2.Rows Then Return False
        If bias.Length < cols OrElse output.Length < cols Then Return False

        Dim v1 As Double() = rec.Values
        Dim i1 As Integer() = p1.Indices
        Dim s1 As Integer() = p1.Starts
        Dim v2 As Double() = inp.Values
        Dim i2 As Integer() = p2.Indices
        Dim s2 As Integer() = p2.Starts
        Dim totalNnz As Long = CLng(s1(cols)) + CLng(s2(cols))

        Dim runParallel As Boolean =
            SimdParallel.Enable AndAlso Not SimdParallel.IsParallelSuppressed AndAlso
            cols >= 256 AndAlso totalNnz >= 32768L

        If runParallel Then
            Call SimdParallel.ForRange(cols,
                Sub(start As Integer, ends As Integer)
                    For j As Integer = start To ends - 1
                        Dim sum As Double = bias(j)
                        Dim p As Integer = s1(j)
                        Dim q As Integer = s1(j + 1)

                        While p < q
                            sum += recInput(i1(p)) * v1(p)
                            p += 1
                        End While

                        p = s2(j)
                        q = s2(j + 1)

                        While p < q
                            sum += inpInput(i2(p)) * v2(p)
                            p += 1
                        End While

                        output(j) = sum
                    Next
                End Sub,
                minLength:=32)
        Else
            For j As Integer = 0 To cols - 1
                Dim sum As Double = bias(j)
                Dim p As Integer = s1(j)
                Dim q As Integer = s1(j + 1)

                While p < q
                    sum += recInput(i1(p)) * v1(p)
                    p += 1
                End While

                p = s2(j)
                q = s2(j + 1)

                While p < q
                    sum += inpInput(i2(p)) * v2(p)
                    p += 1
                End While

                output(j) = sum
            Next
        End If

        Return True
    End Function

End Module
