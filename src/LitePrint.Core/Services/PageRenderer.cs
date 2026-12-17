using SkiaSharp;

namespace LitePrint.Core;

public sealed class PreviewRenderOptions
{
    public PrintRange Range { get; set; } = PrintRange.All;
    public MmRect? PrintableArea { get; set; }
    public bool ClipToUsable { get; set; }
    /// <summary>屏幕预览专用的辅助虚线框（绝不进入导出/打印）。</summary>
    public bool ShowGuides { get; set; } = true;
    /// <summary>屏幕预览专用：显示可打印区域边界（若与整页不同）。</summary>
    public bool ShowPrintableBoundary { get; set; }
}

/// <summary>把整页排版用 SkiaSharp 渲染成位图，供 WPF 预览与数字验收使用；几何与 PdfExporter 共用模型/文字布局。</summary>
public static class PageRenderer
{
    public static SKBitmap RenderPage(DocumentState state, SourceStore store, double pxPerMm, PreviewRenderOptions? options = null)
    {
        options ??= new PreviewRenderOptions();
        pxPerMm = Math.Clamp(pxPerMm, 0.2, 40);
        int w = Math.Max(1, (int)Math.Round(PaperLayout.A4WidthMm * pxPerMm));
        int h = Math.Max(1, (int)Math.Round(PaperLayout.A4HeightMm * pxPerMm));
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        var layout = state.Layout;

        for (int frame = 0; frame < 2; frame++)
        {
            if (!options.Range.Includes(frame)) continue;
            var f = state.Frame(frame);
            if (!f.HasContent) continue;

            var usable = layout.GetUsableRect(frame, options.PrintableArea);
            int save = canvas.Save();
            if (options.ClipToUsable && usable.Width > 0 && usable.Height > 0)
            {
                canvas.ClipRect(new SKRect((float)(usable.X * pxPerMm), (float)(usable.Y * pxPerMm), (float)(usable.Right * pxPerMm), (float)(usable.Bottom * pxPerMm)));
            }
            if (f.Ticket is { } ticket) DrawTicket(canvas, ticket, store, pxPerMm);
            foreach (var text in f.Texts) DrawText(canvas, text, pxPerMm);
            canvas.RestoreToCount(save);
        }

        // 显式开启的边框/裁切线（与导出逻辑一致）
        using var borderPaint = new SKPaint { Style = SKPaintStyle.Stroke, Color = new SKColor(0x37, 0x41, 0x51), StrokeWidth = (float)Math.Max(1, 0.25 * pxPerMm), IsAntialias = true };
        for (int frame = 0; frame < 2; frame++)
        {
            if (!options.Range.Includes(frame)) continue;
            if (!state.Frame(frame).HasContent) continue;
            if (layout.ShowBorder)
            {
                var r = layout.GetFrameBaseRect(frame);
                canvas.DrawRect((float)(r.X * pxPerMm), (float)(r.Y * pxPerMm), (float)(r.Width * pxPerMm), (float)(r.Height * pxPerMm), borderPaint);
            }
        }
        if (layout.ShowCutLine && options.Range == PrintRange.All)
        {
            bool any = (options.Range.Includes(0) && state.Top.HasContent) || (options.Range.Includes(1) && state.Bottom.HasContent);
            if (any)
            {
                var top = layout.GetFrameBaseRect(0);
                double y = top.Bottom + layout.GapMm / 2.0;
                using var cutPaint = new SKPaint { Style = SKPaintStyle.Stroke, Color = new SKColor(0x37, 0x41, 0x51), StrokeWidth = (float)Math.Max(1, 0.2 * pxPerMm), IsAntialias = true, PathEffect = SKPathEffect.CreateDash(new float[] { (float)(3 * pxPerMm), (float)(2 * pxPerMm) }, 0) };
                canvas.DrawLine((float)(top.X * pxPerMm), (float)(y * pxPerMm), (float)(top.Right * pxPerMm), (float)(y * pxPerMm), cutPaint);
            }
        }

        // 屏幕预览辅助线（不参与导出）
        if (options.ShowGuides)
        {
            using var guide = new SKPaint { Style = SKPaintStyle.Stroke, Color = new SKColor(0x7C, 0x8C, 0xA3, 0xB0), StrokeWidth = (float)Math.Max(1, 0.25 * pxPerMm), IsAntialias = true, PathEffect = SKPathEffect.CreateDash(new float[] { (float)(2.5 * pxPerMm), (float)(2 * pxPerMm) }, 0) };
            for (int frame = 0; frame < 2; frame++)
            {
                var r = layout.GetFrameBaseRect(frame);
                canvas.DrawRect((float)(r.X * pxPerMm), (float)(r.Y * pxPerMm), (float)(r.Width * pxPerMm), (float)(r.Height * pxPerMm), guide);
            }
        }
        if (options.ShowPrintableBoundary && options.PrintableArea is { } pa)
        {
            using var pp = new SKPaint { Style = SKPaintStyle.Stroke, Color = new SKColor(0x2D, 0x8C, 0x8C, 0x90), StrokeWidth = (float)Math.Max(1, 0.2 * pxPerMm), IsAntialias = true, PathEffect = SKPathEffect.CreateDash(new float[] { (float)(1 * pxPerMm), (float)(1.5 * pxPerMm) }, 0) };
            canvas.DrawRect((float)(pa.X * pxPerMm), (float)(pa.Y * pxPerMm), (float)(pa.Width * pxPerMm), (float)(pa.Height * pxPerMm), pp);
        }
        return bmp;
    }

    private static void DrawTicket(SKCanvas canvas, TicketItem t, SourceStore store, double pxPerMm)
    {
        var src = TicketBitmap.Get(t, store, out bool dispose);
        if (src == null) return;
        try
        {
            using var img = SKImage.FromBitmap(src);
            int save = canvas.Save();
            canvas.Translate((float)(t.CenterXMm * pxPerMm), (float)(t.CenterYMm * pxPerMm));
            canvas.RotateDegrees((float)t.RotationDegrees);
            var dest = new SKRect(
                (float)(-t.WidthMm / 2 * pxPerMm), (float)(-t.HeightMm / 2 * pxPerMm),
                (float)(t.WidthMm / 2 * pxPerMm), (float)(t.HeightMm / 2 * pxPerMm));
            using var paint = new SKPaint { IsAntialias = true };
            SkiaCompat.DrawImage(canvas, img, dest, paint);
            canvas.RestoreToCount(save);
        }
        finally
        {
            if (dispose) src.Dispose();
        }
    }

    private static void DrawText(SKCanvas canvas, TextItem t, double pxPerMm)
    {
        if (string.IsNullOrWhiteSpace(t.Text)) return;
        var layout = TextLayout.Measure(t);
        var typeface = TextLayout.GetTypeface(t.FontFamily, t.Bold);
        float sizePx = (float)(layout.FontSizeMm * pxPerMm);
        using var font = new SKFont(typeface, sizePx) { Edging = SKFontEdging.Antialias, Subpixel = true, Hinting = SKFontHinting.None };
        using var paint = new SKPaint { Color = SKColor.Parse(t.ColorHex), IsAntialias = true };
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            var line = layout.Lines[i];
            if (line.Text.Length == 0) continue;
            float x = (float)((t.XMm + line.XOffsetMm) * pxPerMm);
            float y = (float)((t.YMm + i * layout.LineHeightMm + layout.BaselineOffsetMm) * pxPerMm);
            SkiaCompat.DrawText(canvas, line.Text, x, y, SKTextAlign.Left, font, paint);
        }
    }
}
