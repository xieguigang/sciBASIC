# gr/MathDraw/MathDraw.vbproj

- RootNamespace : Microsoft.VisualBasic.Drawing.MathDraw
- AssemblyName  : Microsoft.VisualBasic.Drawing.MathDraw
- TargetFramework: net10.0
- Source files  : 6
- Existing Title: 
- Existing Desc : 
- Existing Tags : 

## Namespaces
- Global.Microsoft.VisualBasic.Drawing.MathDraw  [files: 6]

## Public types
- Class Canvas (Canvas.vb) - A small facade around an <see cref="IGraphics"/> device for formula drawing.
- Module FormulaLayoutMath (ComplexFormulaLayout.vb)
- Module MathFormulaRenderer (MathFormulaRenderer.vb) - Renders MathML expression objects through the abstract <see cref="IGraphics"/> device.

## Notable public members
- Public Sub New(device As IGraphics, Optional style As FormulaRenderStyle = Nothing)
- Public ReadOnly Property Device As IGraphics
- Public ReadOnly Property Style As FormulaRenderStyle
- Public Function MeasureMathML(xmlText As String) As SizeF
- Public Function DrawMathML(xmlText As String, origin As PointF) As SizeF
- Public Function Measure(lambda As LambdaExpression) As SizeF
- Public Function Draw(lambda As LambdaExpression, origin As PointF) As SizeF
- Public Function Measure(expression As MathExpression) As SizeF
- Public Function Draw(expression As MathExpression, origin As PointF) As SizeF
- Public Sub Flush()
- Friend Function Max3(a As Single, b As Single, c As Single) As Single
- Friend Sub New(symbol As FormulaBox, upper As FormulaBox, lower As FormulaBox, side As Boolean, style As FormulaRenderStyle)
- Friend Overrides Sub Render(device As IGraphics, style As FormulaRenderStyle, x As Single, y As Single)
- Friend Sub New(rows As FormulaBox()(), style As FormulaRenderStyle)
- Friend Overrides Sub Render(device As IGraphics, style As FormulaRenderStyle, x As Single, y As Single)
- Friend Function LayoutBoundedOperator(expression As BoundedOperatorExpression) As FormulaBox
- Friend Function LayoutMatrix(expression As MatrixExpression) As FormulaBox
- Friend Property Width As Single
- Friend Property Height As Single
- Friend Property Ascent As Single
- Friend Property Descent As Single
- Friend MustOverride Sub Render(device As IGraphics, style As FormulaRenderStyle, x As Single, y As Single)
- Friend Sub SetMetrics(width As Single, height As Single, ascent As Single)
- Friend Function GetSize() As SizeF
- Friend Sub New(value As String, font As FormulaFont, size As SizeF)
- Friend Overrides Sub Render(device As IGraphics, style As FormulaRenderStyle, x As Single, y As Single)
- Friend Sub New(items As IEnumerable(Of FormulaBox), gap As Single)
- Friend Overrides Sub Render(device As IGraphics, style As FormulaRenderStyle, x As Single, y As Single)
- Friend Sub New(numerator As FormulaBox, denominator As FormulaBox, style As FormulaRenderStyle)
- Friend Overrides Sub Render(device As IGraphics, style As FormulaRenderStyle, x As Single, y As Single)
- Friend Sub New(baseBox As FormulaBox, scriptBox As FormulaBox, isSubscript As Boolean, style As FormulaRenderStyle)
- Friend Overrides Sub Render(device As IGraphics, style As FormulaRenderStyle, x As Single, y As Single)
- Friend Sub New(content As FormulaBox, context As FormulaLayoutContext)
- Friend Overrides Sub Render(device As IGraphics, style As FormulaRenderStyle, x As Single, y As Single)
- Friend ReadOnly Property Style As FormulaRenderStyle
- Friend Sub New(device As IGraphics, style As FormulaRenderStyle)
- Friend Function CreateText(value As String, Optional font As FormulaFont = Nothing) As TextFormulaBox
- Friend Function Layout(lambda As LambdaExpression) As FormulaBox
- Friend Function Layout(expression As MathExpression) As FormulaBox
- Public Property Font As Font
- Public Property Foreground As Brush
- Public Property FractionRule As Pen
- Public Property ScriptScale As Single = 0.68F
- Public Property BigOperatorScale As Single = 1.45F
- Public Property OperatorGap As Single = 4F
- Public Property ScriptGap As Single = 2F
- Public Property FractionGap As Single = 5F
- Public Property FractionPadding As Single = 6F
- Public Property BracketGap As Single = 2F
- Public Property MatrixCellGap As Single = 8F
- Public Property MatrixBracketGap As Single = 6F
- Public Property MatrixBracketWidth As Single = 8F
- Public Sub New()
- Public Sub New(font As Font, foreground As Brush, Optional fractionRule As Pen = Nothing)
- Friend Function CreateScriptFont(base As Font) As Font
- Friend Function CreateBigOperatorFont() As Font
- Friend Function CreateScriptStyle() As FormulaRenderStyle
- Public ReadOnly Property Name As String Implements IFormulaRenderer.Name
- Public Function RenderFormula(latex As String, displayMode As Boolean) As String Implements IFormulaRenderer.RenderFormula
- Public Function MeasureMathML(device As IGraphics, xmlText As String, Optional style As FormulaRenderStyle = Nothing) As SizeF
- ... and 5 more

## Imports
- Brush = Microsoft.VisualBasic.Imaging.Brush
- Font = Microsoft.VisualBasic.Imaging.Font
- FontStyle = Microsoft.VisualBasic.Imaging.FontStyle
- FormulaFont = Microsoft.VisualBasic.Imaging.Font
- GraphicsUnit = Microsoft.VisualBasic.Imaging.GraphicsUnit
- IGraphics = Microsoft.VisualBasic.Imaging.IGraphics
- MathImage = Microsoft.VisualBasic.Imaging.Image
- Microsoft.VisualBasic.ApplicationServices.Report
- Microsoft.VisualBasic.Imaging
- Microsoft.VisualBasic.Imaging.Driver
- Microsoft.VisualBasic.MIME.application.xml.MathML
- Microsoft.VisualBasic.Net.Http
- Pen = Microsoft.VisualBasic.Imaging.Pen
- SolidBrush = Microsoft.VisualBasic.Imaging.SolidBrush
- System.Collections.Concurrent
- System.Collections.Generic
- System.Drawing
- System.Globalization
- System.Linq

## File tree
- Canvas.vb
- ComplexFormulaLayout.vb
- FormulaLayout.vb
- FormulaRenderStyle.vb
- MathFormulaHtmlRenderer.vb
- MathFormulaRenderer.vb

