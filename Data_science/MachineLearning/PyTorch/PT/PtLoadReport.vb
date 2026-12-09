' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.PyTorch
'  Data_science\MachineLearning\PyTorch\PT\PtLoadReport.vb
' /********************************************************************************/

Imports System.Text

Namespace PT

    ''' <summary>
    ''' <c>load_state_dict</c> 的结果报告：缺失键、多余键，以及是否完全匹配。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' 语义与 PyTorch 的 <c>load_state_dict(strict=...)</c> 一致：
    ''' </para>
    ''' <list type="bullet">
    ''' <item><c>strict = True</c>：出现缺失键或多余键时直接抛异常，本报告仅用于诊断；</item>
    ''' <item><c>strict = False</c>：能匹配的项照常装载，缺失 / 多余的键记录在这里。</item>
    ''' </list>
    ''' <para>
    ''' 形状不匹配**永远**是错误（无论 strict 取何值），因为那意味着权重与模型不是同一个。
    ''' </para>
    ''' </remarks>
    Public Class PtLoadReport

        ''' <summary>模型需要但归档中没有的键。</summary>
        Public Property MissingKeys As String() = Array.Empty(Of String)()

        ''' <summary>归档中存在但模型没有的键。</summary>
        Public Property UnexpectedKeys As String() = Array.Empty(Of String)()

        ''' <summary>实际装载成功的项数。</summary>
        Public Property LoadedCount As Integer

        ''' <summary>模型期望的键总数。</summary>
        Public Property ExpectedCount As Integer

        ''' <summary>是否为本次装载使用的 strict 模式。</summary>
        Public Property IsStrict As Boolean

        ''' <summary>缺失键与多余键都为空。</summary>
        Public ReadOnly Property IsPerfectMatch As Boolean
            Get
                Return MissingKeys.Length = 0 AndAlso UnexpectedKeys.Length = 0
            End Get
        End Property

        Public Overrides Function ToString() As String
            Dim sb As New StringBuilder()

            Call sb.Append($"loaded {LoadedCount}/{ExpectedCount} tensors")

            If MissingKeys.Length > 0 Then
                Call sb.Append($", missing [{String.Join(", ", MissingKeys)}]")
            End If

            If UnexpectedKeys.Length > 0 Then
                Call sb.Append($", unexpected [{String.Join(", ", UnexpectedKeys)}]")
            End If

            Return sb.ToString()
        End Function

    End Class

End Namespace
