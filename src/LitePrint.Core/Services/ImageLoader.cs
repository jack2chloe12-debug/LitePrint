using SkiaSharp;

namespace LitePrint.Core;

public sealed class LoadedImage
{
    public required SKBitmap Bitmap { get; init; }
    public required ImageMetadata Metadata { get; init; }
}

/// <summary>解码图片并按 EXIF 方向摆正（不改变源文件，不重新编码）。</summary>
public static class ImageLoader
{
    public static LoadedImage Load(byte[] bytes)
    {
        if (bytes.Length == 0) throw new ImportException("文件内容为空");
        SKBitmap? raw = null;
        try
        {
            raw = SKBitmap.Decode(bytes);
        }
        catch (Exception ex)
        {
            throw new ImportException("图片无法解码：" + ex.Message);
        }
        if (raw == null || raw.Width <= 0 || raw.Height <= 0)
            throw new ImportException("图片已损坏或格式不受支持（仅支持 JPG/PNG）");

        var meta = ImageMetadataReader.Parse(bytes, raw.Width, raw.Height);
        SKBitmap upright = raw;
        if (meta.Orientation >= 2 && meta.Orientation <= 8)
        {
            try
            {
                upright = ApplyOrientation(raw, meta.Orientation);
                if (!ReferenceEquals(upright, raw)) raw.Dispose();
            }
            catch
            {
                // 方向处理失败时保留原样，不让导入崩溃
                upright = raw;
            }
        }
        // 统一为 Bgra8888 便于预览转换
        if (upright.ColorType != SKColorType.Bgra8888)
        {
            var converted = upright.Copy(SKColorType.Bgra8888) ?? upright;
            if (!ReferenceEquals(converted, upright)) upright.Dispose();
            upright = converted;
        }
        return new LoadedImage { Bitmap = upright, Metadata = meta };
    }

    /// <summary>按 EXIF 方向值（1..8）旋转/镜像，返回新位图。像素映射在连续坐标下推导，保持精确。</summary>
    public static SKBitmap ApplyOrientation(SKBitmap src, int orientation)
    {
        if (orientation <= 1 || orientation > 8) return src.Copy(SKColorType.Bgra8888) ?? src;
        int w = src.Width, h = src.Height;
        bool swap = orientation >= 5;
        int dw = swap ? h : w, dh = swap ? w : h;
        var dst = new SKBitmap(dw, dh, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dst);
        canvas.Clear(SKColors.Transparent);
        SKMatrix m = new SKMatrix { ScaleX = 1, ScaleY = 1, Persp2 = 1 };
        switch (orientation)
        {
            case 2: // 水平镜像
                m.ScaleX = -1; m.TransX = w; break;
            case 3: // 旋转 180
                m.ScaleX = -1; m.ScaleY = -1; m.TransX = w; m.TransY = h; break;
            case 4: // 垂直镜像
                m.ScaleY = -1; m.TransY = h; break;
            case 5: // 转置：x' = y, y' = x
                m.ScaleX = 0; m.SkewX = 1; m.TransX = 0; m.SkewY = 1; m.ScaleY = 0; m.TransY = 0; break;
            case 6: // 顺时针 90°：x' = h - y, y' = x
                m.ScaleX = 0; m.SkewX = -1; m.TransX = h; m.SkewY = 1; m.ScaleY = 0; m.TransY = 0; break;
            case 7: // 横向镜像并顺时针 90°：x' = h - y, y' = w - x
                m.ScaleX = 0; m.SkewX = -1; m.TransX = h; m.SkewY = -1; m.ScaleY = 0; m.TransY = w; break;
            case 8: // 逆时针 90°：x' = y, y' = w - x
                m.ScaleX = 0; m.SkewX = 1; m.TransX = 0; m.SkewY = -1; m.ScaleY = 0; m.TransY = w; break;
        }
        canvas.SetMatrix(m);
        using var img = SKImage.FromBitmap(src);
        SkiaCompat.DrawImage(canvas, img, 0, 0);
        canvas.Flush();
        return dst;
    }
}