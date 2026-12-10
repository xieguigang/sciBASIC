# mime/application%vnd.openxmlformats-officedocument.presentationml.presentation/PPTX/PPTX.vbproj

- RootNamespace : Microsoft.VisualBasic.MIME.Office.PPTX
- AssemblyName  : Microsoft.VisualBasic.MIME.Office.PPTX
- TargetFramework: net10.0
- Source files  : 4
- Existing Title: 
- Existing Desc : 
- Existing Tags : 

## Namespaces
- (no explicit Namespace statement; every type lives directly under the RootNamespace Microsoft.VisualBasic.MIME.Office.PPTX)

## Public types
- Module PptxDrawing (PptElements.vb) - DrawingML 生成时使用的单位换算、颜色与样式转换工具。 画布内部坐标单位为 100 dpi 像素，写出时统一换算为 EMU（1 inch = 914400 EMU）。
- Class PptImagePart (PptElements.vb)
- Class PptWriteContext (PptElements.vb) - 单张幻灯片的写出上下文：分配形状 id、注册图片关系并携带画布 dpi。
- Enum PptShapeGeometry (PptElements.vb)
- Class PptShapeElement (PptElements.vb) - 形状元素：矩形、圆角矩形、椭圆、直线或采样后的自由形状。
- Enum PptTextAlign (PptElements.vb)
- Class PptTextElement (PptElements.vb)
- Class PptImageElement (PptElements.vb)
- Class PptTableStyle (PptElements.vb)
- Class PptTableElement (PptElements.vb)
- Class PptxPackager (PptxPackager.vb) - .pptx 文件打包器：将 PresentationDocument 的页面与元素序列化为 符合 OOXML/PresentationML 规范的 OPC/ZIP 包。 生成的部件：
- Class PresentationDocument (PresentationDocument.vb) - PPT 文档对象：管理多张幻灯片页面，并将其导出为 .pptx 文件。 典型用法： <code>
- Class PresentationPageGraphic (PresentationPageGraphic.vb) - 类似 GDI+ Graphics 的 PPT 页面生成对象。每个实例对应一张幻灯片。 绘图调用不会立即光栅化，而是累积为 <see cref="PptElement"/> 列表， 在文档保存时由 PptxPackager 统一序列化为 DrawingML。

## Notable public members
- Public Const EmusPerInch As Long = 914400
- Public Const SlideXmlns As String = "http://schemas.openxmlformats.org/presentationml/2006/main"
- Public Const DrawingXmlns As String = "http://schemas.openxmlformats.org/drawingml/2006/main"
- Public Const OfficeRelXmlns As String = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
- Public Function ToEmu(pixels As Single, dpi As Single) As Long
- Public Function ToEmu(pixels As Integer, dpi As Single) As Long
- Public Function Hex(color As Drawing.Color) As String
- Public Function SolidColor(brush As Brush, Optional fallback As Drawing.Color = Nothing) As Drawing.Color
- Public Function FontSize(font As Font) As Integer
- Public Function LineWidth(pen As Pen, dpi As Single) As Long
- Public Function DashPreset(pen As Pen) As String
- Public Function RotationValue(degrees As Single) As Integer
- Public Function ImageBytes(image As Image) As Byte()
- Public Property PartName As String
- Public Property RelationshipId As String
- Public Property Data As Byte()
- Public Sub New(dpi As Single)
- Public ReadOnly Property Dpi As Single
- Public Function NextShapeId() As Integer
- Public Function RegisterImage(image As Image) As String
- Public ReadOnly Property Images As IReadOnlyList(Of PptImagePart)
- Public MustOverride Sub WriteTo(spTree As XElement, context As PptWriteContext)
- Public Property Geometry As PptShapeGeometry
- Public Property Position As Drawing.PointF
- Public Property Extent As Drawing.SizeF
- Public Property Rotation As Single
- Public Property Fill As Drawing.Color?
- Public Property Stroke As Pen
- Public Property Points As List(Of Drawing.PointF)
- Public Property IsClosed As Boolean
- Public Overrides Sub WriteTo(spTree As XElement, context As PptWriteContext)
- Public Property Position As Drawing.PointF
- Public Property Extent As Drawing.SizeF
- Public Property Rotation As Single
- Public Property Text As String
- Public Property Font As Font
- Public Property Color As Drawing.Color
- Public Property Alignment As PptTextAlign
- Public Overrides Sub WriteTo(spTree As XElement, context As PptWriteContext)
- Public Property Position As Drawing.PointF
- Public Property Extent As Drawing.SizeF
- Public Property Rotation As Single
- Public Property Image As Image
- Public Overrides Sub WriteTo(spTree As XElement, context As PptWriteContext)
- Public Property ShowHeader As Boolean = True
- Public Property HeaderFill As Drawing.Color = Drawing.Color.FromArgb(45, 90, 135)
- Public Property BodyFill As Drawing.Color = Drawing.Color.White
- Public Property AlternateFill As Drawing.Color = Drawing.Color.FromArgb(240, 244, 248)
- Public Property BorderColor As Drawing.Color = Drawing.Color.FromArgb(210, 215, 220)
- Public Property HeaderFont As Font = New Font("Calibri", 14, FontStyle.Bold)
- Public Property BodyFont As Font = New Font("Calibri", 12)
- Public Property HeaderColor As Drawing.Color = Drawing.Color.White
- Public Property BodyColor As Drawing.Color = Drawing.Color.FromArgb(40, 40, 40)
- Public Property Position As Drawing.PointF
- Public Property Extent As Drawing.SizeF
- Public Property Rotation As Single
- Public Property Data As String(,)
- Public Property Style As PptTableStyle
- Public Overrides Sub WriteTo(spTree As XElement, context As PptWriteContext)
- Public Sub Save(doc As PresentationDocument, filePath As String)
- ... and 125 more

## Imports
- Microsoft.VisualBasic.Imaging
- Microsoft.VisualBasic.Imaging.Driver
- std = System.Math
- System.IO
- System.IO.Compression
- System.Linq
- System.Text
- System.Xml.Linq

## File tree
- PptElements.vb
- PptxPackager.vb
- PresentationDocument.vb
- PresentationPageGraphic.vb

