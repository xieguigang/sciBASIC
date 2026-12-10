' /********************************************************************************/
'  Microsoft.VisualBasic.DeepLearning
'  Data_science\MachineLearning\DeepLearning\Transformer\T5\T5Gemm.vb
' /********************************************************************************/

Imports Microsoft.VisualBasic.MachineLearning.TensorFlow
Imports Microsoft.VisualBasic.MachineLearning.TensorFlow.Compute

Namespace Transformer.T5

    ''' <summary>
    ''' T5 前向使用的扁平 GEMM 包装：直接操作 <see cref="Tensor.Data"/>，
    ''' 避免 <c>BatchedMatMul</c> 在 CPU 上退化为逐元素/单线程路径。
    ''' </summary>
    ''' <remarks>
    ''' 所有投影都是 <c>y = x @ Wᵀ</c>，W 按 <c>[out, in]</c> 连续存放，
    ''' 因此只需要行点积；反向传播仍走 <see cref="TensorOps"/>（训练路径保持原实现）。
    ''' </remarks>
    Friend Module T5Gemm

        ''' <summary><c>[B, S, K] × [N, K]ᵀ → [B, S, N]</c>。</summary>
        Friend Function Project(x As Tensor, w As Tensor) As Tensor
            Dim B As Integer = x.Shape(0)
            Dim S As Integer = x.Shape(1)
            Dim K As Integer = x.Shape(2)
            Dim N As Integer = w.Shape(0)

            If w.Shape(1) <> K Then
                Throw New ArgumentException($"T5 投影维度不匹配：输入 {K}，权重 {w.Shape(1)}")
            End If

            Dim y As New Tensor(B, S, N)

            Call FlatGemm.MatMulTransposed(x.Data, K, w.Data, K, y.Data, N, B * S, N, K)
            Call y.MarkHostModified()

            Return y
        End Function

        ''' <summary><c>[B, S, K] × [K, N] → [B, S, N]</c>（权重为 <c>[in, out]</c>，用于 Q/K/V）。</summary>
        Friend Function ProjectForward(x As Tensor, w As Tensor) As Tensor
            Dim B As Integer = x.Shape(0)
            Dim S As Integer = x.Shape(1)
            Dim K As Integer = x.Shape(2)
            Dim N As Integer = w.Shape(1)

            If w.Shape(0) <> K Then
                Throw New ArgumentException($"T5 投影维度不匹配：输入 {K}，权重 {w.Shape(0)}")
            End If

            Dim y As New Tensor(B, S, N)

            Call FlatGemm.MatMul(x.Data, K, w.Data, N, y.Data, N, B * S, N, K)
            Call y.MarkHostModified()

            Return y
        End Function

        ''' <summary><c>[B, S, D] × [B, S, D]ᵀ → [B, S, S]</c>（逐头）。</summary>
        Friend Function Scores(q As Tensor, k As Tensor) As Tensor
            Dim B As Integer = q.Shape(0)
            Dim S As Integer = q.Shape(1)
            Dim D As Integer = q.Shape(2)

            Dim result As New Tensor(B, S, S)

            Call FlatGemm.MatMulTransposed(q.Data, D, k.Data, D, result.Data, S, B * S, S, D)
            Call result.MarkHostModified()

            Return result
        End Function

        ''' <summary><c>[B, S, S] × [B, S, D] → [B, S, D]</c>（逐头）。</summary>
        Friend Function Weighted(probs As Tensor, v As Tensor) As Tensor
            Dim B As Integer = probs.Shape(0)
            Dim S As Integer = probs.Shape(1)
            Dim D As Integer = v.Shape(2)

            Dim y As New Tensor(B, S, D)

            If B = 1 Then
                Call FlatGemm.MatMul(probs.Data, S, v.Data, D, y.Data, D, S, D, S)
            Else
                Dim p(S * S - 1) As Double
                Dim vv(S * D - 1) As Double
                Dim yy(S * D - 1) As Double

                For bi As Integer = 0 To B - 1
                    Call Array.Copy(probs.Data, bi * S * S, p, 0, S * S)
                    Call Array.Copy(v.Data, bi * S * D, vv, 0, S * D)

                    Call FlatGemm.MatMul(p, S, vv, D, yy, D, S, D, S)
                    Call Array.Copy(yy, 0, y.Data, bi * S * D, S * D)
                Next
            End If

            Call y.MarkHostModified()

            Return y
        End Function

    End Module

End Namespace
