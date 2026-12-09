' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning
'  Data_science\MachineLearning\MachineLearning\Features\FeatureProvider.vb
' /********************************************************************************/

Namespace Features

    ''' <summary>
    ''' 把一条原始记录（蛋白序列、SMILES、文本等）编码为定长向量的可插拔提供器。
    ''' </summary>
    ''' <typeparam name="T">原始记录类型</typeparam>
    Public Interface IFeatureProvider(Of T)

        ''' <summary>每条记录输出的维度。</summary>
        ReadOnly Property Dimension As Integer

        ''' <summary>批量编码，返回形状为 <c>[记录数, Dimension]</c> 的矩阵。</summary>
        Function EncodeBatch(values As IEnumerable(Of T)) As Double(,)

        ''' <summary>编码单条记录。</summary>
        Function Encode(value As T) As Double()

    End Interface

    ''' <summary>二维特征矩阵的行提取工具。</summary>
    Public Module FeatureMatrix

        ''' <summary>取矩阵的第一行；空矩阵返回空数组。</summary>
        Public Function firstRow(matrix As Double(,)) As Double()
            If matrix Is Nothing OrElse matrix.GetLength(0) = 0 Then
                Return New Double(-1) {}
            End If

            Dim row As Double() = New Double(matrix.GetLength(1) - 1) {}

            For j As Integer = 0 To row.Length - 1
                row(j) = matrix(0, j)
            Next

            Return row
        End Function

    End Module

End Namespace
