using SkiaSharp;

namespace LitePrint.Core;

/// <summary>SkiaSharp 4.x 与 Win7 兼容版使用的 2.88.x 之间少量绘制采样 API 的薄封装。</summary>
public static class SkiaCompat
{
    public static void DrawImage(SKCanvas canvas, SKImage image, float x, float y)
    {
#if NET6_0
        canvas.DrawImage(image, x, y);
#else
        canvas.DrawImage(image, x, y, SKSamplingOptions.Default);
#endif
    }

    public static void DrawImage(SKCanvas canvas, SKImage image, SKRect dest, SKPaint paint)
    {
#if NET6_0
        paint.FilterQuality = SKFilterQuality.High;
        canvas.DrawImage(image, dest, paint);
#else
        canvas.DrawImage(image, dest, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
#endif
    }

    public static void DrawBitmap(SKCanvas canvas, SKBitmap bitmap, float x, float y, SKPaint paint)
    {
#if NET6_0
        paint.FilterQuality = SKFilterQuality.High;
        canvas.DrawBitmap(bitmap, x, y, paint);
#else
        canvas.DrawBitmap(bitmap, x, y, SKSamplingOptions.Default, paint);
#endif
    }

    public static SKBitmap? Resize(SKBitmap bitmap, int width, int height)
    {
#if NET6_0
        return bitmap.Resize(new SKSizeI(width, height), SKFilterQuality.High);
#else
        return bitmap.Resize(new SKSizeI(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
#endif
    }

    public static Span<byte> GetWritablePixels(SKBitmap bitmap)
    {
#if NET6_0
        // SkiaSharp 2.88 的 GetPixelSpan() 只暴露只读 Span；这里通过像素指针取得可写视图供剪贴板解码器原地转换。
        unsafe
        {
            return new Span<byte>((void*)bitmap.GetPixels(), bitmap.RowBytes * bitmap.Height);
        }
#else
        return bitmap.GetPixelSpan();
#endif
    }

    public static float MeasureText(SKFont font, string text)
    {
#if NET6_0
        using var paint = new SKPaint { Typeface = font.Typeface, TextSize = font.Size, IsAntialias = true };
        return paint.MeasureText(text);
#else
        return font.MeasureText(text);
#endif
    }

    public static void DrawText(SKCanvas canvas, string text, float x, float y, SKTextAlign align, SKFont font, SKPaint paint)
    {
#if NET6_0
        paint.Typeface = font.Typeface;
        paint.TextSize = font.Size;
        paint.TextAlign = align;
        paint.SubpixelText = true;
        canvas.DrawText(text, x, y, paint);
#else
        canvas.DrawText(text, x, y, align, font, paint);
#endif
    }
}