Imports System.IO
Imports System.Drawing
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.Imaging
Imports Microsoft.VisualBasic.Imaging.BitmapImage
Imports Microsoft.VisualBasic.Imaging.BitmapImage.Jpeg
Imports Microsoft.VisualBasic.Imaging.BitmapImage.Gif
Imports Microsoft.VisualBasic.Serialization

''' <summary>
''' the dependency free jpeg / gif codec self test: encode -> decode round trip,
''' the default image loader magic number dispatch and the bitmap save routing.
''' </summary>
Module JpegGifSelfTest

    Private failures As Integer = 0

    Function Run() As Integer
        failures = 0

        Call Console.WriteLine()
        Call Console.WriteLine("-- jpeg / gif image codec --")

        Call JpegRoundTrip()
        Call JpegLargeSizeRoundTrip()
        Call GifStaticRoundTrip()
        Call GifAnimatedRoundTrip()
        Call DefaultLoaderDispatch()
        Call BitmapSaveRouting()

        Return failures
    End Function

    Private Sub Check(condition As Boolean, message As String)
        If condition Then
            Call Console.WriteLine($"   [ok]   {message}")
        Else
            failures += 1
            Call Console.WriteLine($"   [FAIL] {message}")
        End If
    End Sub

    ''' <summary>
    ''' 使用 <see cref="DebugAudit"/> 记录断言结果，失败的时候除了计数还会写入审计事件缓冲区，
    ''' 便于最后导出为 JSON 测试报告。
    ''' </summary>
    Private Sub CheckAudit(condition As Boolean, message As String)
        If DebugAudit.Test(condition, message) Then
            Call Console.WriteLine($"   [ok]   {message}")
        Else
            failures += 1
            Call Console.WriteLine($"   [FAIL] {message}")
        End If
    End Sub

    ''' <summary>
    ''' build a 3 channels (rgb -> bgr) bitmap buffer from a per pixel colour function.
    ''' </summary>
    Private Function BuildRgb(w As Integer, h As Integer, fn As Func(Of Integer, Integer, Integer())) As BitmapBuffer
        Dim buf(w * h * 3 - 1) As Byte

        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim c As Integer() = fn(x, y)
                Dim i As Integer = (y * w + x) * 3
                buf(i) = CByte(c(2))      ' b
                buf(i + 1) = CByte(c(1))  ' g
                buf(i + 2) = CByte(c(0))  ' r
            Next
        Next

        Return New BitmapBuffer(buf, New Size(w, h), 3)
    End Function

    Private Sub JpegRoundTrip()
        Dim w As Integer = 32
        Dim h As Integer = 32

        ' a smooth gradient keeps the lossy error small
        Dim src As BitmapBuffer = BuildRgb(w, h, Function(x, y)
                                                 Return New Integer() {
                                                     CInt(255 * x / (w - 1)),
                                                     CInt(255 * y / (h - 1)),
                                                     CInt(255 * (x + y) / (2 * (w - 1)))
                                                 }
                                             End Function)

        Using ms As New MemoryStream()
            Call JpegWriter.Save(ms, src, 90)
            Dim jpg As Byte() = ms.ToArray()

            Call Check(jpg.Length > 0, $"jpeg encoded size > 0 (got {jpg.Length} bytes)")

            Dim dec As JpegImage = JpegImage.Decode(jpg)

            Call Check(dec.Width = w AndAlso dec.Height = h, $"jpeg decode size matches ({dec.Width}x{dec.Height})")

            Dim db As BitmapBuffer = dec.GetMemoryBitmap()
            Dim a As Byte() = src.RawBuffer
            Dim b As Byte() = db.RawBuffer

            Dim maxDiff As Integer = 0
            Dim sumDiff As Long = 0

            For i As Integer = 0 To a.Length - 1
                Dim d As Integer = Math.Abs(CInt(a(i)) - CInt(b(i)))
                If d > maxDiff Then maxDiff = d
                sumDiff += d
            Next

            Call Check(maxDiff < 64, $"jpeg max per-pixel diff < 64 (got {maxDiff})")
            Call Check((sumDiff \ a.Length) < 24, $"jpeg average per-channel diff < 24 (got {sumDiff \ a.Length})")
        End Using
    End Sub

    ''' <summary>
    ''' 大尺寸的图片往返编码: sof 段之中的宽高是 16 位大端整数，当宽度或者高度大于 255 的时候
    ''' 会使用到高位字节。如果解码器在读取的时候按字节类型左移(没有先转换为 integer)，
    ''' 那么移动 8 位的结果会被截断为零，从而将整张图片读成一个很小的尺寸。
    ''' </summary>
    Private Sub JpegLargeSizeRoundTrip()
        Dim w As Integer = 322
        Dim h As Integer = 241

        Dim src As BitmapBuffer = BuildRgb(w, h, Function(x, y)
                                                 Return New Integer() {
                                                     CInt(255 * x / (w - 1)),
                                                     CInt(255 * y / (h - 1)),
                                                     CInt(255 * (x + y) / (2 * (w - 1)))
                                                 }
                                             End Function)

        Using ms As New MemoryStream()
            Call JpegWriter.Save(ms, src, 90)

            Dim dec As JpegImage = JpegImage.Decode(ms.ToArray())

            Call CheckAudit(dec.Width = w AndAlso dec.Height = h,
                            $"jpeg decode keeps the 16 bits image size ({dec.Width}x{dec.Height}, expected {w}x{h})")
            Call CheckAudit(dec.Quality = 75,
                            $"a decoded jpeg keeps the default re-encode quality 75 (got {dec.Quality})")

            Dim db As BitmapBuffer = dec.GetMemoryBitmap()
            Dim a As Byte() = src.RawBuffer
            Dim b As Byte() = db.RawBuffer
            Dim maxDiff As Integer = 0
            Dim sumDiff As Long = 0

            For i As Integer = 0 To a.Length - 1
                Dim d As Integer = Math.Abs(CInt(a(i)) - CInt(b(i)))
                If d > maxDiff Then maxDiff = d
                sumDiff += d
            Next

            Call CheckAudit(maxDiff < 64, $"large jpeg max per-pixel diff < 64 (got {maxDiff})")
            Call CheckAudit((sumDiff \ a.Length) < 24, $"large jpeg average per-channel diff < 24 (got {sumDiff \ a.Length})")

            Call DebugAudit.SaveReport(IO.Path.Combine(AppContext.BaseDirectory, "jpeg_self_test_report.json"))
        End Using
    End Sub

    Private Sub GifStaticRoundTrip()
        ' isolated lzw round trip (varying indices exercise the code size transitions)
        Dim testIdx(255) As Byte
        For i As Integer = 0 To 255
            testIdx(i) = CByte((i * 7 + (i \ 3)) Mod 4)
        Next
        Using ms As New MemoryStream()
            Call GifLzwEncoder.Encode(testIdx, ms, 2)
            Dim enc As Byte() = ms.ToArray()
            Using ms2 As New MemoryStream(enc)
                Dim decStream As New MemoryStream()
                Call GifLzwDecoder.Decode(ms2, decStream, 2)
                Dim dec As Byte() = decStream.ToArray()
                Dim same As Boolean = (dec.Length = testIdx.Length)
                If same Then
                    For i As Integer = 0 To testIdx.Length - 1
                        If dec(i) <> testIdx(i) Then same = False : Exit For
                    Next
                End If
                Call Check(same, $"isolated gif lzw round-trip (dec len={dec.Length}, exp={testIdx.Length})")
            End Using
        End Using

        Dim w As Integer = 16
        Dim h As Integer = 16
        Dim palette As Integer()() = {
            New Integer() {255, 0, 0},
            New Integer() {0, 255, 0},
            New Integer() {0, 0, 255},
            New Integer() {255, 255, 255}
        }

        Dim src As BitmapBuffer = BuildRgb(w, h, Function(x, y) palette((x + y) Mod 4))

        Using ms As New MemoryStream()
            Call GifWriter.Save(ms, src)
            Dim gif As Byte() = ms.ToArray()

            Call Check(gif.Length > 0, $"gif encoded size > 0 (got {gif.Length} bytes)")

            Dim dec As GifImage = GifImage.Decode(gif)

            Call Check(dec.Width = w AndAlso dec.Height = h, $"gif size matches ({dec.Width}x{dec.Height})")
            Call Check(dec.FrameCount = 1, $"gif single frame (got {dec.FrameCount})")

            Call Check(SameRgb(src, dec.GetMemoryBitmap()), "gif static pixels exact round-trip")
        End Using
    End Sub

    ''' <summary>
    ''' compare the first three channels (bgr) of two buffers, ignoring any alpha and
    ''' the difference between 3 and 4 channel layouts.
    ''' </summary>
    Private Function SameRgb(a As BitmapBuffer, b As BitmapBuffer) As Boolean
        If a Is Nothing OrElse b Is Nothing Then
            Return False
        End If
        If a.Width <> b.Width OrElse a.Height <> b.Height Then
            Return False
        End If

        Dim ac As Integer = a.GetPixelChannels()
        Dim bc As Integer = b.GetPixelChannels()
        Dim ar As Byte() = a.RawBuffer
        Dim br As Byte() = b.RawBuffer

        For i As Integer = 0 To a.Width * a.Height - 1
            Dim ai As Integer = i * ac
            Dim bi As Integer = i * bc

            If ar(ai) <> br(bi) OrElse ar(ai + 1) <> br(bi + 1) OrElse ar(ai + 2) <> br(bi + 2) Then
                Return False
            End If
        Next

        Return True
    End Function

    Private Sub GifAnimatedRoundTrip()
        Dim w As Integer = 8
        Dim h As Integer = 8
        Dim palette As Integer()() = {
            New Integer() {255, 0, 0},
            New Integer() {0, 255, 0},
            New Integer() {0, 0, 255},
            New Integer() {255, 255, 255}
        }

        Dim frames As New List(Of BitmapBuffer)()

        For k As Integer = 0 To 2
            frames.Add(BuildRgb(w, h, Function(x, y) palette((x + y + k) Mod 4)))
        Next

        Dim delays As Integer() = {10, 20, 30}

        Using ms As New MemoryStream()
            Call GifWriter.Save(ms, frames, 0, delays, Nothing)
            Dim gif As Byte() = ms.ToArray()

            Dim dec As GifImage = GifImage.Decode(gif)

            Call Check(dec.FrameCount = 3, $"animated frame count = 3 (got {dec.FrameCount})")
            Call Check(dec.LoopCount = 0, $"loop count = 0 (got {dec.LoopCount})")
            Call Check(dec.Delays.Length = 3 AndAlso dec.Delays(0) = 10 AndAlso dec.Delays(1) = 20 AndAlso dec.Delays(2) = 30, "per frame delays preserved")

            Call Check(SameRgb(frames(0), dec.Frame(0)), "animated first frame exact round-trip")
        End Using
    End Sub

    Private Sub DefaultLoaderDispatch()
        Dim w As Integer = 16
        Dim h As Integer = 16
        Dim palette As Integer()() = {
            New Integer() {255, 0, 0},
            New Integer() {0, 255, 0},
            New Integer() {0, 0, 255},
            New Integer() {255, 255, 255}
        }
        Dim src As BitmapBuffer = BuildRgb(w, h, Function(x, y) palette((x + y) Mod 4))

        ' gif dispatch
        Using ms As New MemoryStream(GifWriter.Encode(New List(Of BitmapBuffer) From {src}, 0))
            Dim img As Image = Image.FromStream(ms)
            Call Check(img IsNot Nothing AndAlso img.Width = w AndAlso img.Height = h, "Image.FromStream(gif) decodes")
            Call Check(TypeOf img Is GifImage, "Image.FromStream(gif) returns GifImage")
        End Using

        ' jpeg dispatch
        Using tmp As New MemoryStream()
            Call JpegWriter.Save(tmp, src, 90)
            Using ms As New MemoryStream(tmp.ToArray())
                Dim img As Image = Image.FromStream(ms)
                Call Check(img IsNot Nothing AndAlso img.Width = w AndAlso img.Height = h, "Image.FromStream(jpeg) decodes")
                Call Check(TypeOf img Is JpegImage, "Image.FromStream(jpeg) returns JpegImage")
            End Using
        End Using
    End Sub

    Private Sub BitmapSaveRouting()
        Dim w As Integer = 16
        Dim h As Integer = 16
        Dim src As BitmapBuffer = BuildRgb(w, h, Function(x, y) New Integer() {(x * 16) Mod 256, (y * 16) Mod 256, ((x + y) * 8) Mod 256})
        Dim bmp As New Bitmap(src)

        ' jpeg
        Using ms As New MemoryStream()
            Call bmp.Save(ms, ImageFormats.Jpeg)
            Dim jpg As Byte() = ms.ToArray()
            Call Check(jpg.Length > 2 AndAlso jpg(0) = &HFF AndAlso jpg(1) = &HD8, "Bitmap.Save(Jpeg) emits a valid jpeg stream")
        End Using

        ' gif
        Using ms As New MemoryStream()
            Call bmp.Save(ms, ImageFormats.Gif)
            Dim gif As Byte() = ms.ToArray()
            Call Check(gif.Length > 6 AndAlso gif(0) = AscW("G"c) AndAlso gif(1) = AscW("I"c) AndAlso gif(2) = AscW("F"c), "Bitmap.Save(Gif) emits a valid gif header")
        End Using

        ' png
        Using ms As New MemoryStream()
            Call bmp.Save(ms, ImageFormats.Png)
            Dim png As Byte() = ms.ToArray()
            Call Check(png.Length > 8 AndAlso png(0) = &H89 AndAlso png(1) = &H50 AndAlso png(2) = &H4E AndAlso png(3) = &H47, "Bitmap.Save(Png) emits a valid png header")
        End Using
    End Sub
End Module
