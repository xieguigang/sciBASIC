' /********************************************************************************/
'  Microsoft.VisualBasic.MachineLearning.DataStorage.HuggingFace
'  Data_science\MachineLearning\HuggingFace\NamespaceDoc.vb
' /********************************************************************************/

''' <summary>
''' Hugging Face 模型仓库的本地文件 IO 与 Hub 获取模块。
''' </summary>
''' <remarks>
''' <para>
''' 模块覆盖四类文件：safetensors 权重（含分片索引）、遗留的 <c>pytorch_model.bin</c>、ONNX 模型权重，
''' 以及 <c>config.json</c> / <c>tokenizer.json</c> 等模型目录元数据。
''' </para>
''' <para>
''' 权重统一以 <see cref="SafeTensors.HuggingFaceWeightSet"/> 表示：既保留原始字节（写回无损），
''' 也提供 <c>Microsoft.VisualBasic.MachineLearning.TensorFlow.Tensor</c> 视图（统一为双精度）。
''' </para>
''' <para>
''' Hub 访问只负责下载与缓存，不执行模型仓库内的任何自定义代码；加载 pickle 格式的
''' <c>.bin</c> 权重时请只使用可信来源。
''' </para>
''' </remarks>
Module NamespaceDoc
End Module
