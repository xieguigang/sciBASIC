# Microsoft.VisualBasic.MIME.Office.PPTX

A PowerPoint presentation writer for sciBASIC# that serialises page graphics into OOXML DrawingML parts.

## Features

- `PresentationDocument` managing multiple slides and exporting a `.pptx` package
- GDI+ style `PresentationPageGraphic` that accumulates shapes, text, images and tables without rasterising
- shape primitives: rectangles, rounded rectangles, ellipses, lines and sampled free forms
- text elements with alignment, font size and colour, plus table elements with a reusable table style
- pixel to EMU unit conversion, colour, line width and dash preset helpers
- `PptxPackager` writing the OPC/ZIP package with the presentation, drawing and relationship parts
