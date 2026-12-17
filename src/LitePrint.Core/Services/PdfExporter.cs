using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace LitePrint.Core;

public sealed class PdfExportOptions
{
    /// <summary>为 true 时按可用区（框∩可打印区域）裁剪越界内容，与最终预览/打印一致。</summary>
    public bool ClipToUsable { get; set; }
    /// <summary>打印机可打印区域（mm）；导出时默认 null（按整页 A4 与框几何输出）。</summary>
    public MmRect? PrintableArea { get; set; }
    /// <summary>颜色模式：灰度时票据转灰、文字变黑；默认彩色。</summary>
    public PrintColorMode ColorMode { get; set; } = PrintColorMode.Color;
}

public sealed class LitePrintFontResolver : IFontResolver
{
    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        var choice = FontCatalog.Resolve(familyName);
        return new FontResolverInfo((isBold ? "B|" : "R|") + choice.Family);
    }

    public byte[] GetFont(string faceName)
    {
        var parts = faceName.Split('|', 2);
        bool bold = parts.Length == 2 && parts[0] == "B";
        string family = parts.Length == 2 ? parts[1] : faceName;
        return File.ReadAllBytes(FontCatalog.GetFontFile(family, bold));
    }
}

/// <summary>把当前排版输出为单页 A4 PDF（210×297mm）。与预览共用几何/文字布局计算。</summary>
public static class PdfExporter
{
    private static readonly object FontLock = new();
    private static bool _resolverInstalled;

    public static void EnsureFontResolver()
    {
        lock (FontLock)
        {
            if (_resolverInstalled) return;
            GlobalFontSettings.FontResolver = new LitePrintFontResolver();
            _resolverInstalled = true;
        }
    }

    public static byte[] Build(DocumentState state, SourceStore store, PdfExportOptions? options = null)
    {
        options ??= new PdfExportOptions();
        EnsureFontResolver();

        using var doc = new PdfDocument();
        doc.Info.Title = "LitePrint";
        doc.Info.Creator = "LitePrint";
        var page = doc.AddPage();
        page.Width = XUnit.FromMillimeter(PaperLayout.A4WidthMm);
        page.Height = XUnit.FromMillimeter(PaperLayout.A4HeightMm);

        using (var gfx = XGraphics.FromPdfPage(page))
        {
            DrawPage(gfx, state, store, options, PrintRange.All);
        }

        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    /// <summary>只输出指定范围（用于"仅上框/仅下框"打印与最终预览一致性核对）。</summary>
    public static byte[] Build(DocumentState state, SourceStore store, PrintRange range, PdfExportOptions? options)
    {
        options ??= new PdfExportOptions();
        EnsureFontResolver();

        using var doc = new PdfDocument();
        doc.Info.Title = "LitePrint";
        doc.Info.Creator = "LitePrint";
        var page = doc.AddPage();
        page.Width = XUnit.FromMillimeter(PaperLayout.A4WidthMm);
        page.Height = XUnit.FromMillimeter(PaperLayout.A4HeightMm);
        using (var gfx = XGraphics.FromPdfPage(page))
        {
            DrawPage(gfx, state, store, options, range);
        }
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    /// <summary>整页渲染：纸张白底 + 指定范围内的票据与文字 + 显式开启的边框/裁切线。不画任何辅助线或手柄。</summary>
    public static void DrawPage(XGraphics gfx, DocumentState state, SourceStore store, PdfExportOptions options, PrintRange range)
    {
        var layout = state.Layout;
        // 背景：确保任何阅读器都按白纸显示
        gfx.DrawRectangle(XBrushes.White, 0, 0, Mm(PaperLayout.A4WidthMm), Mm(PaperLayout.A4HeightMm));

        for (int frame = 0; frame < 2; frame++)
        {
            if (!range.Includes(frame)) continue;
            var f = state.Frame(frame);
            if (!f.HasContent) continue;

            var usable = layout.GetUsableRect(frame, options.PrintableArea);
            XGraphicsState? clipState = null;
            if (options.ClipToUsable && usable.Width > 0.01 && usable.Height > 0.01)
            {
                clipState = gfx.Save();
                gfx.IntersectClip(new XRect(Mm(usable.X), Mm(usable.Y), Mm(usable.Width), Mm(usable.Height)));
            }

            if (f.Ticket is { } ticket) DrawTicket(gfx, ticket, store, options.ColorMode);
            foreach (var text in f.Texts) DrawText(gfx, text, options.ColorMode);

            if (clipState != null) gfx.Restore(clipState);
        }

        // 显式开启的打印框边框与中间裁切线（默认关闭；绝不包含编辑辅助线）。几何与 PrinterService.DrawFrameLines 一致。
        for (int frame = 0; frame < 2; frame++)
        {
            if (!range.Includes(frame)) continue;
            if (layout.ShowBorder)
            {
                var r = layout.GetFrameBaseRect(frame);
                var pen = new XPen(XColor.FromArgb(0x37, 0x41, 0x51), Mm(0.25));
                gfx.DrawRectangle(pen, Mm(r.X), Mm(r.Y), Mm(r.Width), Mm(r.Height));
            }
        }
        if (layout.ShowCutLine && range == PrintRange.All && layout.GetFrameBaseRect(0).Height > 0)
        {
            var top = layout.GetFrameBaseRect(0);
            var bottom = layout.GetFrameBaseRect(1);
            double y = (top.Bottom + bottom.Y) / 2.0;
            double x0 = Math.Min(top.X, bottom.X);
            double x1 = Math.Max(top.Right, bottom.Right);
            var pen = new XPen(XColor.FromArgb(0x37, 0x41, 0x51), Mm(0.2)) { DashPattern = new double[] { 3, 2 } };
            gfx.DrawLine(pen, Mm(x0), Mm(y), Mm(x1), Mm(y));
        }
    }

    private static void DrawTicket(XGraphics gfx, TicketItem t, SourceStore store, PrintColorMode colorMode)
    {
        var bytes = TicketBitmap.GetEmbeddableBytes(t, store, colorMode == PrintColorMode.Grayscale)
            ?? throw new InvalidOperationException("无法加载导出位图。");
        using var ms = new MemoryStream(bytes);
        using var ximg = XImage.FromStream(ms);
        var st = gfx.Save();
        gfx.TranslateTransform(Mm(t.CenterXMm), Mm(t.CenterYMm));
        gfx.RotateTransform(t.RotationDegrees);
        gfx.DrawImage(ximg, -Mm(t.WidthMm) / 2, -Mm(t.HeightMm) / 2, Mm(t.WidthMm), Mm(t.HeightMm));
        gfx.Restore(st);
    }

    private static void DrawText(XGraphics gfx, TextItem t, PrintColorMode colorMode)
    {
        if (string.IsNullOrWhiteSpace(t.Text)) return;
        var layout = TextLayout.Measure(t);
        var style = t.Bold ? XFontStyleEx.Bold : XFontStyleEx.Regular;
        string family = FontCatalog.Resolve(t.FontFamily).Family;
        var font = new XFont(family, t.FontSizePt, style);
        var brush = colorMode == PrintColorMode.Grayscale ? XBrushes.Black : new XSolidBrush(ParseColor(t.ColorHex));
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            var line = layout.Lines[i];
            if (line.Text.Length == 0) continue;
            double xMm = t.XMm + line.XOffsetMm;
            double baselineMm = t.YMm + i * layout.LineHeightMm + layout.BaselineOffsetMm;
            gfx.DrawString(line.Text, font, brush, Mm(xMm), Mm(baselineMm), XStringFormats.BaseLineLeft);
        }
    }

    public static XColor ParseColor(string? hex)
    {
        if (!SettingsService.IsHexColor(hex)) return XColor.FromArgb(0x11, 0x18, 0x27);
        var s = hex!;
        return XColor.FromArgb(
            byte.Parse(s.AsSpan(1, 2), NumberStyles.HexNumber),
            byte.Parse(s.AsSpan(3, 2), NumberStyles.HexNumber),
            byte.Parse(s.AsSpan(5, 2), NumberStyles.HexNumber));
    }

    private static double Mm(double mm) => Units.MmToPt(mm);
}
