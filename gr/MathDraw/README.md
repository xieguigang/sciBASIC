# Microsoft.VisualBasic.Drawing.MathDraw

A formula layout and rendering engine for sciBASIC#, drawing MathML and expression trees through any `IGraphics` device.

## Features

- layout engine with fraction, script, radical, bracket and symbol boxes
- renders MathML content markup, `MathExpression` and `LambdaExpression` trees
- `Canvas` facade exposing measure and draw for a single formula without managing device state
- pluggable `FormulaRenderStyle` for fonts, spacing and line widths
- HTML formula renderer for host documents
