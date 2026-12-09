' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\Weights\PytorchWeightAdapter.vb
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.MachineLearning.PyTorch.PT

Namespace Weights

    ''' <summary>
    ''' 遗留 <c>pytorch_model.bin</c> 权重与本模块统一权重集合之间的适配器。
    ''' </summary>
    ''' <remarks>
    ''' <para>
    ''' <c>.bin</c> 使用 Python pickle，加载本质上会执行序列化指令；请只加载可信来源的文件。
    ''' 本适配器不执行模型仓库中的任何自定义 Python 代码。
    ''' </para>
    ''' <para>
    ''' 复用 <see cref="PtFile"/> / <see cref="PtDataType"/> 完成实际 IO 与 dtype 编解码；
    ''' 写出时不还原原始 storage 共享关系（数值无损，与原 PyTorch 适配器的限制一致）。
    ''' </para>
    ''' </remarks>
    Public Module PytorchWeightAdapter

        ''' <summary>读取 <c>.bin/.pt</c> 权重文件。</summary>
        Public Function Load(path As String) As HuggingFaceWeightSet
            If String.IsNullOrEmpty(path) Then
                Throw New ArgumentException("权重文件路径不能为空", NameOf(path))
            End If

            If Not File.Exists(path) Then
                Throw New FileNotFoundException($"PyTorch 权重文件不存在：'{path}'", path)
            End If

            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                Return Load(stream)
            End Using
        End Function

        ''' <summary>从流读取 PyTorch 权重。</summary>
        Public Function Load(stream As Stream) As HuggingFaceWeightSet
            Dim state As PtStateDict = PtFile.LoadStateDict(stream)
            Dim weights As New HuggingFaceWeightSet()

            For Each entry As PtTensorEntry In state.Entries
                If entry.Value Is Nothing Then
                    Throw New InvalidDataException($"权重项 '{entry.Name}' 的张量为空")
                End If

                Dim dtype As SafeTensorDType = SafeTensorTypes.FromPtType(entry.ElementType)
                Dim raw As Byte() = PtDataType.Encode(entry.Value.Data, entry.ElementType)
                Call weights.Add(entry.Name, raw, dtype, entry.Value.Shape)
            Next

            Return weights
        End Function

        ''' <summary>把权重集合写为 <c>.bin/.pt</c> 文件。</summary>
        Public Sub Save(path As String, weights As HuggingFaceWeightSet)
            If weights Is Nothing Then
                Throw New ArgumentNullException(NameOf(weights))
            End If

            Dim state As New PtStateDict()

            For Each name As String In weights.Names
                Dim entry As SafeTensorEntry = weights.GetEntry(name)
                Call state.Add(name, entry.GetTensor(), SafeTensorTypes.ToPtType(entry.DType))
            Next

            Call PtFile.Save(path, state)
        End Sub

    End Module

End Namespace
