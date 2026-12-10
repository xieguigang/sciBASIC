# Data_science/MachineVision/RasterGene/RasterGene.vbproj

- RootNamespace : Microsoft.VisualBasic.MachineVision.RasterGenerative
- AssemblyName  : Microsoft.VisualBasic.MachineVision.RasterGene
- TargetFramework: net10.0
- Source files  : 5
- Existing Title: 
- Existing Desc : 
- Existing Tags : 

## Namespaces
- Global.Microsoft.VisualBasic.MachineVision.RasterGenerative  [files: 1]
- Raster  [files: 1]
- Serialization  [files: 3]

## Public types
- Class RgbGenerativeVae (Generative.vb) - 面向 RGB 位图的变分自编码生成模型。 <para> 输入 / 输出统一为 channel-last 的 <c>[N, H, W, 3]</c> 张量，像素值落在 [0, 1]。
- Module RgbImageTensor (Imaging\RgbImageTensor.vb) - 位图 ⇄ RGB 图像张量的转换与拼版预览。
- Class RgbVaeExportOptions (Onnx\RgbVaeOnnxContract.vb)
- Module RgbVaeOnnxContract (Onnx\RgbVaeOnnxContract.vb) - RGB 生成模型的 ONNX 命名、元数据与权重布局换算。
- Module RgbVaeOnnxExport (Onnx\RgbVaeOnnxExport.vb) - 把 RGB 生成模型（卷积 VAE）导出为 ONNX 模型。
- Module RgbVaeOnnxImport (Onnx\RgbVaeOnnxImport.vb) - 从 ONNX 模型还原 <see cref="RgbGenerativeVae"/>。

## Notable public members
- Public Const DefaultLatentDim As Integer = 16
- Public Const DefaultFilter1 As Integer = 8
- Public Const DefaultFilter2 As Integer = 16
- Public Sub New(height As Integer, width As Integer,
- Public ReadOnly Property Height As Integer
- Public ReadOnly Property Width As Integer
- Public ReadOnly Property Channels As Integer
- Public ReadOnly Property LatentDim As Integer
- Public ReadOnly Property Filter1 As Integer
- Public ReadOnly Property Filter2 As Integer
- Public ReadOnly Property InputDim As Integer Implements IGenerativeModel.InputDim
- Public ReadOnly Property IsFitted As Boolean Implements IGenerativeModel.IsFitted
- Public ReadOnly Property Loss As List(Of Double)
- Public ReadOnly Property Model As ConvVAE
- Public ReadOnly Property Parameters As ConvVaeParameters
- Public Function Fit(images As Tensor, Optional options As TrainingOptions = Nothing) As RgbGenerativeVae
- Public Function Fit(images As Tensor,
- Public Shared Function CreateDefaultOptions() As TrainingOptions
- Public Function Reconstruct(images As Tensor) As Tensor Implements IGenerativeModel.Reconstruct
- Public Function Generate(count As Integer, seed As Integer?) As Tensor Implements IGenerativeModel.Generate
- Public Function Generate(count As Integer) As Tensor
- Public Function ReconstructImages(images As Tensor) As Bitmap()
- Public Function GenerateImages(count As Integer, Optional seed As Integer? = Nothing) As Bitmap()
- Public Function Evaluate(images As Tensor) As Tuple(Of Double, Double, Double)
- Public Sub SaveOnnx(path As String, Optional options As RgbVaeExportOptions = Nothing)
- Public Shared Function LoadOnnx(path As String, ByRef errorMessage As String) As RgbGenerativeVae
- Public Shared Function LoadOnnx(path As String) As RgbGenerativeVae
- Public Shared Function FromParameters(parameters As ConvVaeParameters) As RgbGenerativeVae
- Public Overrides Function ToString() As String
- Public Const ColorChannels As Integer = 3
- Public Function FromBitmap(image As Bitmap) As Tensor
- Public Function FromBitmaps(images As IEnumerable(Of Bitmap)) As Tensor
- Public Function ToBitmap(images As Tensor, Optional index As Integer = 0) As Bitmap
- Public Function ToBitmaps(images As Tensor) As Bitmap()
- Public Function Montage(images As Tensor, Optional columns As Integer = 8,
- Public Function Montage(images As Bitmap(), Optional columns As Integer = 8,
- Public Function AssertImageBatch(images As Tensor) As Integer()
- Public Property Opset As Long = 13
- Public Property IrVersion As Long = 7
- Public Property WeightPrecision As TensorDataType = TensorDataType.Float
- Public Property ProducerName As String = "sciBASIC.RasterGene"
- Public Property ProducerVersion As String = "1.0"
- Public Property ModelName As String = "rastergene-rgb-vae"
- Public Property BatchDimension As String = "N"
- Public Const ModelKind As String = "RgbGenerativeVae"
- Public Const SchemaVersion As Integer = 1
- Public Const MetaKind As String = "rastergene.kind"
- Public Const MetaSchema As String = "rastergene.schema"
- Public Const MetaHeight As String = "rastergene.height"
- Public Const MetaWidth As String = "rastergene.width"
- Public Const MetaChannels As String = "rastergene.channels"
- Public Const MetaLatentDim As String = "rastergene.latentDim"
- Public Const MetaFilter1 As String = "rastergene.filter1"
- Public Const MetaFilter2 As String = "rastergene.filter2"
- Public Const MetaLayout As String = "rastergene.layout"
- Public Const MetaOutput As String = "rastergene.output"
- Public Const GraphInputImage As String = "image"
- Public Const GraphInputLatent As String = "latent"
- Public Const GraphOutputMean As String = "mu"
- Public Const GraphOutputLogVar As String = "logvar"
- ... and 47 more

## Imports
- Microsoft.VisualBasic.MachineLearning.DataStorage.ONNX
- Microsoft.VisualBasic.MachineLearning.DataStorage.ONNX.Proto
- Microsoft.VisualBasic.MachineLearning.TensorFlow
- Microsoft.VisualBasic.MachineLearning.VariationalAutoencoder.Core
- Microsoft.VisualBasic.MachineLearning.VariationalAutoencoder.Imaging
- Microsoft.VisualBasic.MachineVision.RasterGenerative.Raster
- Microsoft.VisualBasic.MachineVision.RasterGenerative.Serialization
- std = System.Math
- System.Drawing
- System.Drawing.Drawing2D
- System.Drawing.Imaging
- System.IO
- System.Runtime.InteropServices
- System.Text

## File tree
- Generative.vb
- Imaging\RgbImageTensor.vb
- Onnx\RgbVaeOnnxContract.vb
- Onnx\RgbVaeOnnxExport.vb
- Onnx\RgbVaeOnnxImport.vb

