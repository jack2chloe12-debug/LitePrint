using SkiaSharp;

namespace LitePrint.Core;

/// <summary>
/// 保守的白边检测。规则：
/// - 只裁掉“纯白/近白且无透明内容”的连续外边带；任何非白像素（包括淡字、印章、浅色边框）都算内容。
/// - 在内容外保留 padding（默认 3mm，至少 8px），保护印章、条码/二维码静区不被切。
/// - 单边最多裁掉 30%，总保留面积至少 15%；超出即放弃（返回 null，保留原样）。
/// - 全白图不裁剪。
/// </summary>
public static class WhitespaceTrimmer
{
    public const double DefaultPaddingMm = 3.0;
    public const double MaxTrimFractionPerSide = 0.30;
    public const double MinKeepAreaFraction = 0.15;
    private const int InkThreshold = 245; // 任一通道 < 245 视为有内容（淡字/印章均保留）
    private const int AlphaThreshold = 16;

    /// <summary>返回归一化裁剪矩形 (x,y,w,h)（0..1），不需要裁剪时返回 null。</summary>
    public static (double X, double Y, double W, double H)? Detect(SKBitmap bitmap, double dpi, double paddingMm = DefaultPaddingMm)
    {
        int w = bitmap.Width, h = bitmap.Height;
        if (w < 8 || h < 8) return null;
        if (dpi <= 1 || !double.IsFinite(dpi)) dpi = 96;

        int minX = w, minY = h, maxX = -1, maxY = -1;
        var pixels = bitmap.GetPixelSpan();
        bool direct = bitmap.ColorType is SKColorType.Bgra8888 or SKColorType.Rgba8888;
        for (int y = 0; y < h; y++)
        {
            var row = pixels.Slice(y * bitmap.RowBytes, w * bitmap.BytesPerPixel);
            for (int x = 0; x < w; x++)
            {
                int i = x * 4;
                if (direct && row[i + 3] < AlphaThreshold) continue;
                if (direct && row[i + 3] == 255)
                {
                    if (row[i] >= InkThreshold && row[i + 1] >= InkThreshold && row[i + 2] >= InkThreshold) continue;
                }
                else
                {
                    // 半透明像素须先解除预乘，保持原有阈值语义。
                    var c = bitmap.GetPixel(x, y);
                    if (c.Alpha < AlphaThreshold || (c.Red >= InkThreshold && c.Green >= InkThreshold && c.Blue >= InkThreshold)) continue;
                }
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = y;
                // 本行已找到内容，已知水平范围内部不会再扩大边界。
                x = maxX;
            }
        }
        GC.KeepAlive(bitmap);
        if (maxX < 0) return null;

        int padding = Math.Max(8, (int)Math.Ceiling(paddingMm / 25.4 * dpi));
        int left = Math.Max(0, minX - padding);
        int top = Math.Max(0, minY - padding);
        int right = Math.Min(w - 1, maxX + padding);
        int bottom = Math.Min(h - 1, maxY + padding);

        // 至少省下 0.5mm 才有意义（避免为几个像素去裁剪）
        int minSaving = Math.Max(2, (int)Math.Ceiling(0.5 / 25.4 * dpi));
        int trimLeft = left, trimTop = top, trimRight = w - 1 - right, trimBottom = h - 1 - bottom;
        int maxSideTrimX = (int)(w * MaxTrimFractionPerSide), maxSideTrimY = (int)(h * MaxTrimFractionPerSide);
        if (trimLeft < minSaving || trimLeft > maxSideTrimX) left = 0;
        if (trimTop < minSaving || trimTop > maxSideTrimY) top = 0;
        if (trimRight < minSaving || trimRight > maxSideTrimX) right = w - 1;
        if (trimBottom < minSaving || trimBottom > maxSideTrimY) bottom = h - 1;
        if (left == 0 && top == 0 && right == w - 1 && bottom == h - 1) return null;

        int fw = right - left + 1, fh = bottom - top + 1;
        if ((double)fw * fh < w * h * MinKeepAreaFraction) return null;
        return ((double)left / w, (double)top / h, (double)fw / w, (double)fh / h);
    }
}
