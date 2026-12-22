' GptFitOptions —— 一次 Fit 调用的轮数与批次参数。

Imports Microsoft.VisualBasic.Data.NLP.GPT.Corpus

Namespace Global.Microsoft.VisualBasic.Data.NLP.GPT.Training

    ''' <summary>训练循环参数。</summary>
    Public Class GptFitOptions

        ''' <summary>训练轮数；每轮遍历全部批次一次。</summary>
        Public Property Epochs As Integer = 1

        ''' <summary>批次构造参数。</summary>
        Public Property Batch As New GptBatchOptions()

        ''' <summary>校验训练循环参数。</summary>
        Public Sub Validate()
            If Epochs <= 0 Then
                Throw New ArgumentException($"Epochs 必须为正数，实际 {Epochs}")
            End If
            If Batch Is Nothing Then
                Throw New ArgumentException("Batch 批次参数不能为空")
            End If

            Call Batch.Validate()
        End Sub

    End Class

End Namespace
