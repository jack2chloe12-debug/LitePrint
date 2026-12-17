using System.Text;
using LitePrint.Core;
using SkiaSharp;
using Xunit;

namespace LitePrint.Tests;

public class PdfPipelineTests
{
    private static readonly MmRect TopUsable = new(8, 8, 194, 136.5);

    private static (DocumentState State, SourceStore Store, TicketItem Ticket) StateWithPng(bool top = true, bool autoTrim = false)
    {
        using var bmp = TestHelpers.MakeContentBitmap(600, 800);
        var png = TestHelpers.EncodePng(bmp, withDpi: true, dpi: 300);
        var store = new SourceStore();
        var svc = new ImportService(store);
        var ticket = svc.CreateTicket(png, "note.png", TicketKind.Image, 1, 1, autoTrim, TopUsable);
        var state = new DocumentState();
        (top ? state.Top : state.Bottom).Ticket = ticket;
        return (state, store, ticket);
    }

    /// <summary>返回非白像素包围盒（像素），无内容返回 null。</summary>
    internal static (int X0, int Y0, int X1, int Y1)? InkBox(SKBitmap bmp, int yStart = 0, int yEnd = -1, int threshold = 245)
    {
        if (yEnd < 0) yEnd = bmp.Height;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (int y = yStart; y < yEnd; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                var c = bmp.GetPixel(x, y);
                if (c.Red < threshold || c.Green < threshold || c.Blue < threshold)
                {
                    if (x < x0) x0 = x;
                    if (y < y0) y0 = y;
                    if (x > x1) x1 = x;
                    if (y > y1) y1 = y;
                }
            }
        }
        return x1 < 0 ? null : (x0, y0, x1, y1);
    }

    private static bool HasInk(SKBitmap bmp, int x, int y, int threshold = 240)
    {
        var c = bmp.GetPixel(x, y);
        return c.Red < threshold || c.Green < threshold || c.Blue < threshold;
    }

    [Fact]
    public void PdfRenderer_ExtraWidePage_RespectsPixelLimitBelow72Dpi()
    {
        using var page = PdfRenderer.RenderPage(TestHelpers.MakePdf(widthMm: 3000, heightMm: 100), 0);
        Assert.InRange(page.DpiUsed, 1, 71);
        Assert.InRange(page.Bitmap.Width, 1, PdfRenderer.MaxRenderPixels);
    }

    [Theory]
    [InlineData(PrintRange.TopOnly)]
    [InlineData(PrintRange.BottomOnly)]
    public void SingleFrame_DoesNotPrintCenterCutLine(PrintRange range)
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            if (range == PrintRange.BottomOnly) state.SwapFrames();
            state.Layout.ShowCutLine = true;
            var pdf = PdfExporter.Build(state, store, range, null);
            using var page = PdfRenderer.RenderPage(pdf, 0, 100);
            int middle = page.Bitmap.Height / 2;
            Assert.Null(InkBox(page.Bitmap, middle - 2, middle + 3));
        }
    }

    [Fact]
    public void PdfRenderer_CountsPages_AndReadsA4Size()
    {
        var pdf = TestHelpers.MakePdf(3);
        Assert.Equal(3, PdfRenderer.GetPageCount(pdf));
        var (w, h) = PdfRenderer.GetPageSizeMm(pdf, 0);
        Assert.Equal(210, w, 1);
        Assert.Equal(297, h, 1);
        var (w2, h2) = PdfRenderer.GetPageSizeMm(pdf, 2);
        Assert.Equal(210, w2, 1);
        Assert.Equal(297, h2, 1);
    }

    [Fact]
    public void PdfRenderer_RenderPage_HasExpectedPixelSizeAndContent()
    {
        var pdf = TestHelpers.MakePdf(2);
        using var rendered = PdfRenderer.RenderPage(pdf, 1, dpi: 150);
        Assert.Equal(150, rendered.DpiUsed);
        Assert.InRange(rendered.Bitmap.Width, 1239, 1241);
        Assert.InRange(rendered.Bitmap.Height, 1753, 1755);
        // 第 2 页的色块位于 20..80mm × 60..85mm → 150dpi 下约 (118..472, 354..502) px
        int px = (int)(50 * 150 / 25.4), py = (int)(72 * 150 / 25.4);
        var c = rendered.Bitmap.GetPixel(px, py);
        Assert.True(c.Red < 80 && c.Green > 80 && c.Blue > 70, $"teal block expected, got {c}");
        // 页面外沿为白色
        var corner = rendered.Bitmap.GetPixel(3, 3);
        Assert.True(corner.Red > 240 && corner.Green > 240 && corner.Blue > 240);
    }

    [Fact]
    public void PdfRenderer_EncryptedPdf_ThrowsWithClearMessage()
    {
        var pdf = TestHelpers.MakePdf(1, encrypt: true);
        var ex = Assert.Throws<ImportException>(() => PdfRenderer.RenderPage(pdf, 0));
        Assert.Contains("加密", ex.Message);
    }

    [Fact]
    public void PdfRenderer_CorruptPdf_ThrowsImportException()
    {
        var ex = Assert.Throws<ImportException>(() => PdfRenderer.GetPageCount(Encoding.ASCII.GetBytes("not a real pdf file")));
        Assert.Contains("PDF", ex.Message);
        Assert.Throws<ImportException>(() => PdfRenderer.RenderPage(Encoding.ASCII.GetBytes("%PDF-1.4 broken"), 0));
    }

    [Fact]
    public void PdfRenderer_RotatedPage_SizeMatchesRenderedBitmap()
    {
        var pdf = TestHelpers.MakePdf(1, rotateFirstPage: 90);
        var (w, h) = PdfRenderer.GetPageSizeMm(pdf, 0);
        using var rendered = PdfRenderer.RenderPage(pdf, 0, dpi: 72);
        Assert.True(rendered.Bitmap.Width > rendered.Bitmap.Height, $"rendered bitmap should be landscape, got {rendered.Bitmap.Width}x{rendered.Bitmap.Height}");
        Assert.True(w > h, $"GetPageSizeMm should follow page rotation, got {w}x{h}");
        Assert.Equal(w, rendered.WidthMm, 1);
        Assert.Equal(h, rendered.HeightMm, 1);
    }

    [Fact]
    public void PdfExporter_A4_WithImageAtExpectedPhysicalPosition()
    {
        var (state, store, ticket) = StateWithPng();
        using (store)
        {
            var pdf = PdfExporter.Build(state, store, PrintRange.All, null);
            Assert.Equal(1, PdfRenderer.GetPageCount(pdf));
            var (w, h) = PdfRenderer.GetPageSizeMm(pdf, 0);
            Assert.Equal(210, w, 1);
            Assert.Equal(297, h, 1);

            using var rendered = PdfRenderer.RenderPage(pdf, 0, dpi: 100);
            var box = InkBox(rendered.Bitmap);
            Assert.NotNull(box);
            // 票据 99.36×132.5mm 居中于上框；内部深色内容位于 25%..75% / 20%..65%
            var b = ticket.GetBoundsMm();
            double pxPerMm = 100 / 25.4;
            double expX0 = (b.X + b.Width * 0.25) * pxPerMm;
            double expX1 = (b.X + b.Width * 0.75) * pxPerMm;
            double expY0 = (b.Y + b.Height * 0.20) * pxPerMm;
            double expY1 = (b.Y + b.Height * 0.65) * pxPerMm;
            Assert.InRange(box!.Value.X0, expX0 - 3, expX0 + 3);
            Assert.InRange(box.Value.X1, expX1 - 3, expX1 + 3);
            Assert.InRange(box.Value.Y0, expY0 - 3, expY0 + 3);
            Assert.InRange(box.Value.Y1, expY1 - 3, expY1 + 3);
        }
    }

    [Fact]
    public void PdfExporter_PreviewAndExportInkMatch()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            const double pxPerMm = 100 / 25.4;
            var pdf = PdfExporter.Build(state, store, PrintRange.All, null);
            using var fromPdf = PdfRenderer.RenderPage(pdf, 0, dpi: 100);
            using var preview = PageRenderer.RenderPage(state, store, pxPerMm, new PreviewRenderOptions { ShowGuides = false, ShowPrintableBoundary = false });
            var a = InkBox(fromPdf.Bitmap);
            var b = InkBox(preview);
            Assert.NotNull(a); Assert.NotNull(b);
            Assert.InRange(Math.Abs(a!.Value.X0 - b!.Value.X0), 0, 3);
            Assert.InRange(Math.Abs(a.Value.X1 - b.Value.X1), 0, 3);
            Assert.InRange(Math.Abs(a.Value.Y0 - b.Value.Y0), 0, 3);
            Assert.InRange(Math.Abs(a.Value.Y1 - b.Value.Y1), 0, 3);
        }
    }

    [Fact]
    public void PdfExporter_ChineseAndEnglishText_IsEmbeddedAndRendered()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            var text = new TextItem { Text = "备注：核对金额 ¥128.00\n第二行 ABC abc", XMm = 20, YMm = 20, FontSizePt = 14, Bold = true, ColorHex = "#1D4ED8" };
            state.Bottom.Texts.Add(text);
            var pdf = PdfExporter.Build(state, store, PrintRange.BottomOnly, null);
            var raw = Encoding.Latin1.GetString(pdf);
            Assert.Contains("/FontFile2", raw); // TrueType 子集嵌入
            Assert.Contains("/Font", raw);

            using var rendered = PdfRenderer.RenderPage(pdf, 0, dpi: 150);
            int yStart = (int)(18 * 150 / 25.4), yEnd = (int)(46 * 150 / 25.4);
            var box = InkBox(rendered.Bitmap, yStart, yEnd, 230);
            Assert.NotNull(box);
            double pxPerMm = 150 / 25.4;
            Assert.InRange(box!.Value.X0, 20 * pxPerMm - 3, 20 * pxPerMm + 3);
            Assert.InRange(box.Value.Y0, 20 * pxPerMm - 3, 20 * pxPerMm + 8);
            var layout = TextLayout.Measure(text);
            Assert.True(box.Value.Y1 > (20 + layout.LineHeightMm) * pxPerMm, "second line should be rendered");
            Assert.True(box.Value.Y1 <= (20 + layout.HeightMm) * pxPerMm + 4);
            // 颜色（蓝字）：在文字区域内找到蓝色占优的墨迹像素
            bool blueFound = false;
            for (int y = yStart; y < yEnd && !blueFound; y++)
                for (int x = 0; x < rendered.Bitmap.Width; x++)
                {
                    var p = rendered.Bitmap.GetPixel(x, y);
                    if (p.Blue > p.Red + 40 && p.Blue > 120) { blueFound = true; break; }
                }
            Assert.True(blueFound, "text should contain blue-ish pixels");
        }
    }

    [Fact]
    public void PdfExporter_Text_MatchesPreviewGeometry()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            state.Top.Ticket = null; // 只测文字
            var text = new TextItem { Text = "左对齐文字\n第二行", XMm = 30, YMm = 40, FontSizePt = 16, Align = TextAlign.Left };
            state.Top.Texts.Add(text);
            const double pxPerMm = 4.0;
            var pdf = PdfExporter.Build(state, store, PrintRange.All, null);
            using var fromPdf = PdfRenderer.RenderPage(pdf, 0, dpi: (int)Math.Round(pxPerMm * 25.4));
            using var preview = PageRenderer.RenderPage(state, store, pxPerMm, new PreviewRenderOptions { ShowGuides = false, ShowPrintableBoundary = false });
            var a = InkBox(fromPdf.Bitmap, 0, (int)(148 * pxPerMm), 200);
            var b = InkBox(preview, 0, (int)(148 * pxPerMm), 200);
            Assert.NotNull(a); Assert.NotNull(b);
            Assert.InRange(Math.Abs(a!.Value.X0 - b!.Value.X0), 0, 4);
            Assert.InRange(Math.Abs(a.Value.X1 - b.Value.X1), 0, 4);
            Assert.InRange(Math.Abs(a.Value.Y0 - b.Value.Y0), 0, 4);
            Assert.InRange(Math.Abs(a.Value.Y1 - b.Value.Y1), 0, 4);
        }
    }

    [Fact]
    public void PdfExporter_OnlyBottom_LeavesTopBlank_AndDoesNotMoveBottom()
    {
        var (state, store, topTicket) = StateWithPng();
        using (store)
        {
            var pdfBytes = TestHelpers.MakePdf(2);
            var svc = new ImportService(store);
            var bottom = svc.CreateTicket(pdfBytes, "invoice.pdf", TicketKind.Pdf, 2, 2, false, new MmRect(8, 152.5, 194, 136.5));
            state.Bottom.Ticket = bottom;
            state.Bottom.Texts.Add(new TextItem { Text = "下框备注", XMm = 15, YMm = 160, FontSizePt = 11 });
            var bottomBoundsBefore = bottom.GetBoundsMm();

            var allPdf = PdfExporter.Build(state, store, PrintRange.All, null);
            var bottomPdf = PdfExporter.Build(state, store, PrintRange.BottomOnly, null);
            using var all = PdfRenderer.RenderPage(allPdf, 0, dpi: 100);
            using var onlyBottom = PdfRenderer.RenderPage(bottomPdf, 0, dpi: 100);

            int splitY = (int)(148.5 * 100 / 25.4);
            var topHalf = InkBox(onlyBottom.Bitmap, 0, splitY, 250);
            Assert.Null(topHalf);
            var a = InkBox(all.Bitmap, splitY + 1, all.Bitmap.Height);
            var b = InkBox(onlyBottom.Bitmap, splitY + 1, onlyBottom.Bitmap.Height);
            Assert.NotNull(a); Assert.NotNull(b);
            Assert.Equal(a!.Value, b!.Value);
            Assert.Equal(bottomBoundsBefore, bottom.GetBoundsMm());
            // 仅下框导出时下框内容必须与全部导出时的下框位置一致（不重排）
            Assert.True(bottom.GetBoundsMm().Y >= 152.5);
        }
    }

    [Fact]
    public void PdfExporter_BorderAndCutLine_OnlyWhenExplicitlyEnabled()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            int pxPerMm = 4;
            int borderX = 8 * pxPerMm; // 边框线 x=8mm
            int borderY = 100 * pxPerMm;
            var defaultPdf = PdfExporter.Build(state, store, PrintRange.All, null);
            using (var r = PdfRenderer.RenderPage(defaultPdf, 0, dpi: (int)Math.Round(pxPerMm * 25.4)))
            {
                Assert.False(HasInk(r.Bitmap, borderX, borderY, 200), "默认不应印出边框");
                int cutY = (int)Math.Round(148.5 * r.Bitmap.Height / 297.0);
                int cutInk = 0;
                for (int x = 0; x < r.Bitmap.Width; x += 2) if (HasInk(r.Bitmap, x, cutY, 200) || HasInk(r.Bitmap, x, cutY + 1, 200) || HasInk(r.Bitmap, x, cutY - 1, 200)) cutInk++;
                Assert.True(cutInk < 5, "默认不应印出裁切线");
            }

            state.Layout.ShowBorder = true;
            state.Layout.ShowCutLine = true;
            var enabledPdf = PdfExporter.Build(state, store, PrintRange.All, null);
            using (var r = PdfRenderer.RenderPage(enabledPdf, 0, dpi: (int)Math.Round(pxPerMm * 25.4)))
            {
                bool borderHit = false;
                for (int dx = -1; dx <= 1 && !borderHit; dx++)
                    for (int dy = -1; dy <= 1 && !borderHit; dy++)
                        borderHit = HasInk(r.Bitmap, borderX + dx, borderY + dy, 200);
                Assert.True(borderHit, "显式开启后应印出边框");
                int cutY = (int)Math.Round(148.5 * r.Bitmap.Height / 297.0);
                int cutInk = 0;
                for (int x = 0; x < r.Bitmap.Width; x++) if (HasInk(r.Bitmap, x, cutY, 200) || HasInk(r.Bitmap, x, cutY + 1, 200) || HasInk(r.Bitmap, x, cutY - 1, 200)) cutInk++;
                Assert.True(cutInk > 20, "显式开启后应印出裁切线");
            }
        }
    }

    [Fact]
    public void PdfExporter_ClipToUsable_ClipsOverflowingTicket()
    {
        var (state, store, ticket) = StateWithPng();
        using (store)
        {
            // 放大到远超框（300×300mm），中心不变
            ticket.SetBoundingSize(300, null);
            ticket.CenterYMm = 100; // 让内容横跨可用区下边界 144.5mm
            Assert.True(ticket.GetBoundsMm().Bottom > 200);

            var unclipped = PdfExporter.Build(state, store, PrintRange.All, new PdfExportOptions { ClipToUsable = false });
            using (var r = PdfRenderer.RenderPage(unclipped, 0, dpi: 72))
            {
                Assert.True(InkBox(r.Bitmap, (int)(146 * 72 / 25.4), (int)(152 * 72 / 25.4)) != null, "未裁剪时越界内容会溢出到框外");
            }

            var clipped = PdfExporter.Build(state, store, PrintRange.All, new PdfExportOptions { ClipToUsable = true, PrintableArea = TopUsable });
            using (var r = PdfRenderer.RenderPage(clipped, 0, dpi: 72))
            {
                Assert.Null(InkBox(r.Bitmap, (int)(145 * 72 / 25.4), r.Bitmap.Height, 250));
                Assert.NotNull(InkBox(r.Bitmap, 0, (int)(144 * 72 / 25.4), 250));
            }
        }
    }

    [Fact]
    public void PdfExporter_ShowBorder_RespectsPrintRange()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            state.Layout.ShowBorder = true;
            int pxPerMm = 4;
            var pdf = PdfExporter.Build(state, store, PrintRange.BottomOnly, null);
            using var r = PdfRenderer.RenderPage(pdf, 0, dpi: (int)Math.Round(pxPerMm * 25.4));
            // 上框边框不应出现（上框不在范围内）
            bool topBorder = false;
            for (int dx = -1; dx <= 1; dx++) topBorder |= HasInk(r.Bitmap, 8 * pxPerMm + dx, 100 * pxPerMm, 200);
            Assert.False(topBorder);
        }
    }

    [Fact]
    public void PdfExporter_Grayscale_ConvertsTicketAndTextToGray()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            state.Top.Texts.Add(new TextItem { Text = "灰度备注", XMm = 12, YMm = 120, FontSizePt = 14, ColorHex = "#1D4ED8" });
            static (int Colored, int Dark) Count(SKBitmap bmp)
            {
                int colored = 0, dark = 0;
                for (int y = 0; y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        var c = bmp.GetPixel(x, y);
                        int max = Math.Max(c.Red, Math.Max(c.Green, c.Blue));
                        int min = Math.Min(c.Red, Math.Min(c.Green, c.Blue));
                        if (max - min > 8) colored++;
                        if (c.Red < 180) dark++;
                    }
                return (colored, dark);
            }
            var colorPdf = PdfExporter.Build(state, store, PrintRange.TopOnly, new PdfExportOptions { ColorMode = PrintColorMode.Color });
            using (var r = PdfRenderer.RenderPage(colorPdf, 0, dpi: 100))
            {
                var (colored, _) = Count(r.Bitmap);
                Assert.True(colored > 100, $"彩色导出应包含红/蓝色块，实际 {colored} 个彩色像素");
            }
            var grayPdf = PdfExporter.Build(state, store, PrintRange.TopOnly, new PdfExportOptions { ColorMode = PrintColorMode.Grayscale });
            using (var r = PdfRenderer.RenderPage(grayPdf, 0, dpi: 100))
            {
                var (colored, dark) = Count(r.Bitmap);
                Assert.True(dark > 500, "灰度导出仍应包含内容");
                Assert.True(colored == 0, $"灰度导出不应有彩色像素，实际 {colored}");
            }
        }
    }

    [Fact]
    public void PrintCheck_EmptyRange_IsBlocking()
    {
        var state = new DocumentState();
        var report = PrintCheckService.Check(state, PrintRange.All, null, null, forPrint: true);
        Assert.True(report.HasBlocking);
        Assert.Contains(report.Issues, i => i.Code == "empty");
        Assert.False(report.CanProceed);
    }

    [Fact]
    public void PrintCheck_ValidFittedTicket_HasNoBlockingOrOverflow()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            var report = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: true);
            Assert.False(report.HasBlocking);
            Assert.False(report.HasOverflow);
            Assert.True(report.CanProceed);
        }
    }

    [Fact]
    public void PrintCheck_OverflowFrame_IsWarningWithOverflowFlag()
    {
        var (state, store, ticket) = StateWithPng();
        using (store)
        {
            ticket.CenterXMm = 190; // 右移越界
            var report = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: true);
            Assert.False(report.HasBlocking);
            Assert.True(report.HasOverflow);
            Assert.Contains(report.Issues, i => i.Code == "overflow-frame" && i.Severity == CheckSeverity.Warning && i.Message.Contains("右"));
        }
    }

    [Fact]
    public void PrintCheck_UnreliableUnconfirmedImage_IsWarningAndCanProceed()
    {
        using var bmp = TestHelpers.MakeContentBitmap(300, 400);
        var png = TestHelpers.EncodePng(bmp, withDpi: false);
        using var store = new SourceStore();
        var svc = new ImportService(store);
        var ticket = svc.CreateTicket(png, "shot.png", TicketKind.Image, 1, 1, false, TopUsable);
        var state = new DocumentState();
        state.Top.Ticket = ticket;
        var report = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: true);
        Assert.False(report.HasBlocking);
        Assert.True(report.CanProceed);
        Assert.True(report.HasWarnings);
        var issue = report.Issues.Single(i => i.Code == "size-undetermined");
        Assert.Equal(CheckSeverity.Warning, issue.Severity);
        Assert.Contains("96 DPI", issue.Message);
        Assert.Contains("继续", issue.Message);
        // 导出同样只提醒、不阻断
        var exportReport = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: false);
        Assert.False(exportReport.HasBlocking);
        Assert.True(exportReport.CanProceed);
        // 输入 mm 确认尺寸后提醒消失
        ticket.SetBoundingSize(80, null);
        var report2 = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: true);
        Assert.False(report2.HasBlocking);
        Assert.DoesNotContain(report2.Issues, i => i.Code == "size-undetermined");
    }

    [Fact]
    public void PrintCheck_LowDpi_IsWarning()
    {
        var (state, store, ticket) = StateWithPng();
        using (store)
        {
            ticket.SetBoundingSize(200, null); // 放大后有效分辨率降到约 76 DPI
            Assert.True(ticket.EffectiveDpi < 150);
            var report = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: true);
            Assert.Contains(report.Issues, i => i.Code == "low-dpi" && i.Severity == CheckSeverity.Warning);
        }
    }

    [Fact]
    public void PrintCheck_PrinterProblem_IsBlocking()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            var report = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: true, printerProblem: "未选择打印机");
            Assert.True(report.HasBlocking);
            Assert.Contains(report.Issues, i => i.Code == "printer");
            var exportReport = PrintCheckService.Check(new DocumentState { Top = state.Top }, PrintRange.All, null, store, forPrint: false, printerProblem: "未选择打印机");
            Assert.False(exportReport.HasBlocking);
        }
    }

    [Fact]
    public void PrintCheck_PrintableAreaSmallerThanFrame_ReportsOverflowPrintable()
    {
        var (state, store, _) = StateWithPng();
        using (store)
        {
            var report = PrintCheckService.Check(state, PrintRange.All, new MmRect(12, 12, 180, 260), store, forPrint: true);
            Assert.Contains(report.Issues, i => i.Code == "overflow-printable" && i.Severity == CheckSeverity.Warning);
            Assert.True(report.HasOverflow);
        }
    }

    [Fact]
    public void PrintCheck_RememberedChoice_SkipsPromptAndAutoClipsOnlyOverflow()
    {
        var (state, store, ticket) = StateWithPng();
        using (store)
        {
            var fitted = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: true);
            Assert.False(fitted.HasWarnings);
            Assert.False(fitted.ShouldPrompt(alwaysConfirm: false, finalPreview: false, showPrompt: true));
            Assert.True(fitted.ShouldPrompt(alwaysConfirm: true, finalPreview: false, showPrompt: true));
            Assert.False(fitted.ShouldPrompt(alwaysConfirm: true, finalPreview: false, showPrompt: false));
            Assert.False(fitted.ShouldPrompt(alwaysConfirm: true, finalPreview: true, showPrompt: true));
            Assert.False(fitted.AutoClip(finalPreview: false, showPrompt: false));
            Assert.True(fitted.AutoClip(finalPreview: true, showPrompt: true));

            ticket.CenterXMm = 190; // 右移越界
            var overflow = PrintCheckService.Check(state, PrintRange.All, null, store, forPrint: true);
            Assert.True(overflow.HasOverflow);
            Assert.True(overflow.ShouldPrompt(alwaysConfirm: false, finalPreview: false, showPrompt: true));
            Assert.False(overflow.ShouldPrompt(alwaysConfirm: true, finalPreview: false, showPrompt: false));
            Assert.True(overflow.AutoClip(finalPreview: false, showPrompt: false));
            Assert.False(overflow.AutoClip(finalPreview: false, showPrompt: true));
            Assert.True(overflow.AutoClip(finalPreview: true, showPrompt: true));
        }
    }

    [Fact]
    public void TestPage_IsValidA4PdfWithContent()
    {
        var pdf = TestPageGenerator.BuildTestPage();
        Assert.Equal(1, PdfRenderer.GetPageCount(pdf));
        var (w, h) = PdfRenderer.GetPageSizeMm(pdf, 0);
        Assert.Equal(210, w, 1);
        Assert.Equal(297, h, 1);
        using var rendered = PdfRenderer.RenderPage(pdf, 0, dpi: 72);
        Assert.NotNull(InkBox(rendered.Bitmap));
    }
}
