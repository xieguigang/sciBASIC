' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\Weights\ModelWeightStore.vb
' /********************************************************************************/

Imports System.IO
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports IOPath = System.IO.Path

Namespace Weights

    ''' <summary>模型目录支持的权重格式。</summary>
    Public Enum WeightFormat
        SafeTensors
        PyTorch
        ONNX
    End Enum

    ''' <summary>
    ''' 一个本地 Hugging Face 模型目录的权重视图：负责发现权重文件、按索引分片读取以及统一写出。
    ''' </summary>
    Public Class ModelWeightStore

        ''' <summary>默认分片上限：5 GB。</summary>
        Public Const DefaultMaxShardSize As Long = 5L * 1024 * 1024 * 1024

        Private ReadOnly m_root As String
        Private ReadOnly m_format As WeightFormat
        Private ReadOnly m_files As String()
        Private ReadOnly m_index As WeightIndex

        Private Sub New(root As String, format As WeightFormat, files As String(), index As WeightIndex)
            m_root = root
            m_format = format
            m_files = files
            m_index = index
        End Sub

        ''' <summary>模型目录。</summary>
        Public ReadOnly Property Root As String
            Get
                Return m_root
            End Get
        End Property

        ''' <summary>发现的权重格式。</summary>
        Public ReadOnly Property Format As WeightFormat
            Get
                Return m_format
            End Get
        End Property

        ''' <summary>权重文件列表（完整路径）。</summary>
        Public ReadOnly Property ShardFiles As String()
            Get
                Return CType(m_files.Clone(), String())
            End Get
        End Property

        ''' <summary>是否是通过索引文件发现的多个分片。</summary>
        Public ReadOnly Property HasIndex As Boolean
            Get
                Return m_index IsNot Nothing
            End Get
        End Property

        ''' <summary>打开本地模型目录，自动发现权重文件。</summary>
        Public Shared Function Open(root As String) As ModelWeightStore
            If String.IsNullOrEmpty(root) Then
                Throw New ArgumentException("模型目录不能为空", NameOf(root))
            End If

            If Not Directory.Exists(root) Then
                Throw New DirectoryNotFoundException($"模型目录不存在：'{root}'")
            End If

            Dim safetensorsIndex As String = IOPath.Combine(root, "model.safetensors.index.json")

            If File.Exists(safetensorsIndex) Then
                Dim index As WeightIndex = WeightIndex.Load(safetensorsIndex)
                Return New ModelWeightStore(root, WeightFormat.SafeTensors, FullPaths(root, index.ShardFiles()), index)
            End If

            Dim singleFile As String = IOPath.Combine(root, "model.safetensors")

            If File.Exists(singleFile) Then
                Return New ModelWeightStore(root, WeightFormat.SafeTensors, New String() {singleFile}, Nothing)
            End If

            Dim safetensorsFiles As String() = Directory.GetFiles(root, "*.safetensors")
            Array.Sort(safetensorsFiles, StringComparer.Ordinal)

            If safetensorsFiles.Length > 0 Then
                Return New ModelWeightStore(root, WeightFormat.SafeTensors, safetensorsFiles, Nothing)
            End If

            Dim pytorchIndex As String = IOPath.Combine(root, "pytorch_model.bin.index.json")

            If File.Exists(pytorchIndex) Then
                Dim index As WeightIndex = WeightIndex.Load(pytorchIndex)
                Return New ModelWeightStore(root, WeightFormat.PyTorch, FullPaths(root, index.ShardFiles()), index)
            End If

            Dim binFile As String = IOPath.Combine(root, "pytorch_model.bin")

            If File.Exists(binFile) Then
                Return New ModelWeightStore(root, WeightFormat.PyTorch, New String() {binFile}, Nothing)
            End If

            Dim binFiles As String() = Directory.GetFiles(root, "*.bin")
            Array.Sort(binFiles, StringComparer.Ordinal)

            If binFiles.Length > 0 Then
                Return New ModelWeightStore(root, WeightFormat.PyTorch, binFiles, Nothing)
            End If

            Dim onnxFile As String = IOPath.Combine(root, "model.onnx")

            If File.Exists(onnxFile) Then
                Return New ModelWeightStore(root, WeightFormat.ONNX, New String() {onnxFile}, Nothing)
            End If

            Dim onnxFiles As String() = Directory.GetFiles(root, "*.onnx")
            Array.Sort(onnxFiles, StringComparer.Ordinal)

            If onnxFiles.Length > 0 Then
                Return New ModelWeightStore(root, WeightFormat.ONNX, onnxFiles, Nothing)
            End If

            Throw New FileNotFoundException(
                $"模型目录 '{root}' 中没有找到 safetensors / pytorch_model.bin / model.onnx 权重文件")
        End Function

        ''' <summary>列出全部权重名称。</summary>
        Public Function WeightNames() As String()
            Dim names As String()

            If m_index IsNot Nothing Then
                names = m_index.WeightMap.Keys.ToArray()
            Else
                Select Case m_format
                    Case WeightFormat.SafeTensors
                        names = SafeTensorFile.LoadHeader(m_files(0)).Tensors.Keys.ToArray()
                    Case WeightFormat.PyTorch
                        names = PytorchWeightAdapter.Load(m_files(0)).Names
                    Case Else
                        names = OnnxWeightAdapter.Load(m_files(0)).Names
                End Select
            End If

            Call Array.Sort(names, StringComparer.Ordinal)

            Return names
        End Function

        ''' <summary>
        ''' 读取权重；<paramref name="names"/> 为空时读取全部参数。
        ''' </summary>
        Public Function LoadWeights(Optional names As IEnumerable(Of String) = Nothing) As HuggingFaceWeightSet
            Dim wanted As New HashSet(Of String)(StringComparer.Ordinal)

            If names Is Nothing Then
                For Each name As String In WeightNames()
                    Call wanted.Add(name)
                Next
            Else
                For Each name As String In names
                    Call wanted.Add(name)
                Next
            End If

            Dim result As New HuggingFaceWeightSet()

            If wanted.Count = 0 Then
                Return result
            End If

            Select Case m_format
                Case WeightFormat.SafeTensors
                    Call LoadSafeTensors(wanted, result)
                Case WeightFormat.PyTorch
                    Call LoadPyTorch(wanted, result)
                Case Else
                    Call LoadOnnx(wanted, result)
            End Select

            Return result
        End Function

        ''' <summary>把权重写出到当前模型目录，可指定分片上限。</summary>
        Public Sub SaveWeights(weights As HuggingFaceWeightSet,
                               Optional format As WeightFormat = WeightFormat.SafeTensors,
                               Optional maxShardSize As Long = DefaultMaxShardSize)
            Call SaveWeights(weights, m_root, format, maxShardSize)
        End Sub

        ''' <summary>把权重写出到指定目录。</summary>
        Public Shared Sub SaveWeights(weights As HuggingFaceWeightSet, root As String,
                                      Optional format As WeightFormat = WeightFormat.SafeTensors,
                                      Optional maxShardSize As Long = DefaultMaxShardSize)
            If weights Is Nothing Then
                Throw New ArgumentNullException(NameOf(weights))
            End If

            If String.IsNullOrEmpty(root) Then
                Throw New ArgumentException("模型目录不能为空", NameOf(root))
            End If

            If Not Directory.Exists(root) Then
                Call Directory.CreateDirectory(root)
            End If

            Select Case format
                Case WeightFormat.SafeTensors
                    Call WeightIndex.WriteShards(weights, root, "model.safetensors", "safetensors", maxShardSize)
                Case WeightFormat.PyTorch
                    Call WeightIndex.WriteShards(weights, root, "pytorch_model.bin", "bin", maxShardSize)
                Case WeightFormat.ONNX
                    Call OnnxWeightAdapter.Save(IOPath.Combine(root, "model.onnx"), weights)
            End Select
        End Sub

        Private Sub LoadSafeTensors(wanted As HashSet(Of String), result As HuggingFaceWeightSet)
            If m_index Is Nothing Then
                Call result.Merge(SafeTensorFile.Load(m_files(0), wanted.ToArray()))
                Return
            End If

            Dim groups = wanted.GroupBy(Function(n) m_index.WeightMap(n), StringComparer.Ordinal)

            For Each group In groups
                Dim file As String = IOPath.Combine(m_root, group.Key)
                Call result.Merge(SafeTensorFile.Load(file, group.ToArray()))
            Next
        End Sub

        Private Sub LoadPyTorch(wanted As HashSet(Of String), result As HuggingFaceWeightSet)
            For Each file As String In m_files
                Dim part As HuggingFaceWeightSet = PytorchWeightAdapter.Load(file)

                For Each name As String In part.Names
                    If wanted.Contains(name) Then
                        Dim entry As SafeTensorEntry = part.GetEntry(name)
                        Call result.Add(name, entry.RawBytes, entry.DType, entry.Shape)
                    End If
                Next
            Next
        End Sub

        Private Sub LoadOnnx(wanted As HashSet(Of String), result As HuggingFaceWeightSet)
            For Each file As String In m_files
                Dim part As HuggingFaceWeightSet = OnnxWeightAdapter.Load(file)

                For Each name As String In part.Names
                    If wanted.Contains(name) Then
                        Dim entry As SafeTensorEntry = part.GetEntry(name)
                        Call result.Add(name, entry.RawBytes, entry.DType, entry.Shape)
                    End If
                Next
            Next
        End Sub

        Private Shared Function FullPaths(root As String, files As String()) As String()
            Return files.Select(Function(f) IOPath.GetFullPath(IOPath.Combine(root, f))).ToArray()
        End Function

    End Class

End Namespace
