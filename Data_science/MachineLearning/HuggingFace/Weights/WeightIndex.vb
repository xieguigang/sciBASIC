' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\Weights\WeightIndex.vb
' /********************************************************************************/

Imports System.IO
Imports System.Text
Imports Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace.SafeTensors
Imports Microsoft.VisualBasic.Serialization.JSON
Imports IOPath = System.IO.Path

Namespace Weights

    ''' <summary>
    ''' 模型分片索引（<c>model.safetensors.index.json</c> / <c>pytorch_model.bin.index.json</c>）。
    ''' </summary>
    Public Class WeightIndex

        ''' <summary>索引文件格式（字段与 Hugging Face 官方索引一致）。</summary>
        Public Class FileFormat

            Public Class MetadataSection
                Public Property total_size As Long
            End Class

            Public Property metadata As MetadataSection
            Public Property weight_map As Dictionary(Of String, String)

        End Class

        ''' <summary>所有分片的字节总数。</summary>
        Public Property TotalSize As Long

        ''' <summary>参数名到分片文件名的映射。</summary>
        Public ReadOnly Property WeightMap As New Dictionary(Of String, String)(StringComparer.Ordinal)

        ''' <summary>读取索引文件。</summary>
        Public Shared Function Load(path As String) As WeightIndex
            If String.IsNullOrEmpty(path) Then
                Throw New ArgumentException("索引文件路径不能为空", NameOf(path))
            End If

            If Not File.Exists(path) Then
                Throw New FileNotFoundException($"权重索引文件不存在：'{path}'", path)
            End If

            Dim text As String = File.ReadAllText(path, Encoding.UTF8)
            Dim dto As FileFormat = text.LoadJSON(Of FileFormat)()

            If dto Is Nothing OrElse dto.weight_map Is Nothing Then
                Throw New InvalidDataException($"权重索引文件格式非法：'{path}'")
            End If

            Dim index As New WeightIndex With {
                .TotalSize = If(dto.metadata Is Nothing, 0, dto.metadata.total_size)
            }

            For Each item As KeyValuePair(Of String, String) In dto.weight_map
                Call ValidateRelativePath(item.Value)
                index.WeightMap(item.Key) = item.Value
            Next

            Return index
        End Function

        ''' <summary>写出索引文件。</summary>
        Public Sub Save(path As String)
            If String.IsNullOrEmpty(path) Then
                Throw New ArgumentException("索引文件路径不能为空", NameOf(path))
            End If

            Dim dto As New FileFormat With {
                .metadata = New FileFormat.MetadataSection With {.total_size = TotalSize},
                .weight_map = New Dictionary(Of String, String)(WeightMap, StringComparer.Ordinal)
            }
            Dim folder As String = IOPath.GetDirectoryName(IOPath.GetFullPath(path))

            If Not String.IsNullOrEmpty(folder) AndAlso Not Directory.Exists(folder) Then
                Call Directory.CreateDirectory(folder)
            End If

            Call File.WriteAllText(path, dto.GetJson(indent:=True), New UTF8Encoding(False))
        End Sub

        ''' <summary>解析参数所在的完整文件路径。</summary>
        Public Function Resolve(name As String, root As String) As String
            Dim relative As String = Nothing

            If Not WeightMap.TryGetValue(name, relative) Then
                Throw New KeyNotFoundException($"权重索引中没有参数 '{name}'")
            End If

            Return IOPath.GetFullPath(IOPath.Combine(root, relative))
        End Function

        ''' <summary>索引中出现的全部分片文件名（去重）。</summary>
        Public Function ShardFiles() As String()
            Return WeightMap.Values.Distinct(StringComparer.Ordinal).OrderBy(Function(f) f, StringComparer.Ordinal).ToArray()
        End Function

        ''' <summary>
        ''' 把权重集合切成不超过 <paramref name="maxShardSize"/> 的分片并写出索引。
        ''' </summary>
        ''' <param name="weights">权重集合</param>
        ''' <param name="root">目标目录</param>
        ''' <param name="baseName">文件名前缀（含扩展名，例如 <c>model.safetensors</c>）</param>
        ''' <param name="extension">分片文件扩展名（<c>safetensors</c> 或 <c>bin</c>）</param>
        ''' <param name="maxShardSize">单个分片上限（字节）</param>
        ''' <returns>写出的索引；单分片时返回 <c>Nothing</c>，此时不需要索引文件。</returns>
        Public Shared Function WriteShards(weights As HuggingFaceWeightSet, root As String, baseName As String,
                                           extension As String, maxShardSize As Long) As WeightIndex
            If weights Is Nothing Then
                Throw New ArgumentNullException(NameOf(weights))
            End If

            If maxShardSize <= 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(maxShardSize), "分片大小必须为正数")
            End If

            If Not Directory.Exists(root) Then
                Call Directory.CreateDirectory(root)
            End If

            Dim names As String() = weights.Names
            Dim groups As New List(Of List(Of String))()
            Dim current As New List(Of String)()
            Dim currentSize As Long = 0

            For Each name As String In names
                Dim size As Long = weights.GetEntry(name).ByteLength

                If current.Count > 0 AndAlso currentSize + size > maxShardSize Then
                    Call groups.Add(current)
                    current = New List(Of String)()
                    currentSize = 0
                End If

                Call current.Add(name)
                currentSize += size
            Next

            If current.Count > 0 Then
                Call groups.Add(current)
            End If

            If groups.Count = 0 Then
                Throw New InvalidDataException("权重集合为空，无法写出模型分片")
            End If

            Dim totalSize As Long = names.Sum(Function(n) weights.GetEntry(n).ByteLength)
            Dim index As New WeightIndex With {.TotalSize = totalSize}
            Dim stem As String = IOPath.GetFileNameWithoutExtension(baseName)
            Dim ext As String = IOPath.GetExtension(baseName)
            Dim shardFiles As New List(Of String)()

            For i As Integer = 0 To groups.Count - 1
                Dim file As String = If(groups.Count = 1,
                                        stem & ext,
                                        $"{stem}-{i + 1:D5}-of-{groups.Count:D5}{ext}")
                Call shardFiles.Add(file)
            Next

            For i As Integer = 0 To groups.Count - 1
                Dim shard As New HuggingFaceWeightSet()

                For Each name As String In groups(i)
                    Dim entry As SafeTensorEntry = weights.GetEntry(name)
                    index.WeightMap(name) = shardFiles(i)
                    Call shard.Add(name, entry.RawBytes, entry.DType, entry.Shape)
                Next

                Dim file As String = IOPath.Combine(root, shardFiles(i))

                If extension.Equals("safetensors", StringComparison.OrdinalIgnoreCase) Then
                    Call SafeTensorFile.Save(file, shard, New Dictionary(Of String, String) From {{"format", "pt"}})
                Else
                    Call PytorchWeightAdapter.Save(file, shard)
                End If
            Next

            Dim indexPath As String = IOPath.Combine(root, baseName & ".index.json")

            If groups.Count > 1 Then
                Call index.Save(indexPath)
            ElseIf File.Exists(indexPath) Then
                Call File.Delete(indexPath)
            End If

            Return If(groups.Count > 1, index, Nothing)
        End Function

        Private Shared Sub ValidateRelativePath(path As String)
            If String.IsNullOrWhiteSpace(path) Then
                Throw New InvalidDataException("权重索引中存在空的文件名")
            End If

            If IOPath.IsPathRooted(path) OrElse path.Contains("..") Then
                Throw New InvalidDataException($"权重索引中的文件名必须是相对路径：'{path}'")
            End If
        End Sub

    End Class

End Namespace
