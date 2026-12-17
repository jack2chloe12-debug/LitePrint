using SkiaSharp;

namespace LitePrint.Core;

/// <summary>按裁剪矩形从 SourceStore 取票据位图。未裁剪时直接返回缓存位图（dispose=false）；裁剪时返回新位图（dispose=true）。</summary>
public static class TicketBitmap
{
    public static SKBitmap? Get(TicketItem t, SourceStore store, out bool dispose)
    {
        dispose = false;
        var src = store.Get(t.SourceId);
        if (src == null) return null;
        if (!t.IsCropped) return src;

        int sx = (int)Math.Round(t.CropX * src.Width);
        int sy = (int)Math.Round(t.CropY * src.Height);
        int sw = (int)Math.Round(t.CropW * src.Width);
        int sh = (int)Math.Round(t.CropH * src.Height);
        sx = Math.Clamp(sx, 0, Math.Max(0, src.Width - 1));
        sy = Math.Clamp(sy, 0, Math.Max(0, src.Height - 1));
        sw = Math.Clamp(sw, 1, src.Width - sx);
        sh = Math.Clamp(sh, 1, src.Height - sy);

        // 共享只读像素，裁剪视图保留原图行跨度。
        var dst = new SKBitmap();
        if (!src.ExtractSubset(dst, SKRectI.Create(sx, sy, sw, sh)))
        {
            dst.Dispose();
            throw new InvalidOperationException("无法读取裁剪区域。");
        }
        dispose = true;
        return dst;
    }

    public static SKBitmap ToGrayscale(SKBitmap src)
    {
        var gray = new SKBitmap(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(gray);
        using var paint = new SKPaint
        {
            ColorFilter = SKColorFilter.CreateColorMatrix(new float[]
            {
                0.299f, 0.587f, 0.114f, 0, 0,
                0.299f, 0.587f, 0.114f, 0, 0,
                0.299f, 0.587f, 0.114f, 0, 0,
                0, 0, 0, 1, 0,
            })
        };
        canvas.Clear(SKColors.White);
        SkiaCompat.DrawBitmap(canvas, src, 0, 0, paint);
        return gray;
    }

    /// <summary>仅从缓存像素无损编码 PNG，避免将 JPEG 的 EXIF、注释和尾随数据带入 PDF。</summary>
    public static byte[]? GetEmbeddableBytes(TicketItem t, SourceStore store, bool grayscale = false)
    {
        var bmp = Get(t, store, out bool dispose);
        if (bmp == null) return null;
        try
        {
            using var gray = grayscale ? ToGrayscale(bmp) : null;
            using var image = SKImage.FromBitmap(gray ?? bmp);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data?.ToArray();
        }
        finally
        {
            if (dispose) bmp.Dispose();
        }
    }
}
