using System.Drawing;
using PDFtoImage;
using PDFtoImage.Exceptions;
using SkiaSharp;

namespace LitePrint.Core;

public sealed record PdfRenderResult(SKBitmap Bitmap, double WidthMm, double HeightMm, int DpiUsed) : IDisposable
{
    public void Dispose() => Bitmap.Dispose();
}

/// <summary>
/// PDF 读取：PDFium（PDFtoImage）300 DPI 渲染为位图，页面尺寸来自 PDF 页面框。
/// 加密 PDF 不尝试解密，直接给出提示。
/// </summary>
public static class PdfRenderer
{
    // shortcut: PDF 页按 300 DPI 栅格化后排版（高分辨率大页占内存更多，且不是矢量复用）；升级条件：需要无损放大/更小内存时改为按页保留矢量并按需渲染。
    public const int DefaultRenderDpi = 300;
    public const int MaxRenderPixels = 7000;

    public static int GetPageCount(byte[] bytes)
    {
        try
        {
            return Conversion.GetPageCount(bytes);
        }
        catch (Exception ex)
        {
            throw Translate(ex);
        }
    }

    /// <summary>返回页面物理尺寸（mm，已按 72pt/in 换算）。</summary>
    public static (double WidthMm, double HeightMm) GetPageSizeMm(byte[] bytes, int pageIndexZeroBased)
    {
        try
        {
            SizeF size = Conversion.GetPageSize(bytes, pageIndexZeroBased);
            return (size.Width * 25.4 / 72.0, size.Height * 25.4 / 72.0);
        }
        catch (Exception ex)
        {
            throw Translate(ex);
        }
    }

    public static PdfRenderResult RenderPage(byte[] bytes, int pageIndexZeroBased, int dpi = DefaultRenderDpi)
    {
        int pageCount;
        try { pageCount = Conversion.GetPageCount(bytes); }
        catch (Exception ex) { throw Translate(ex); }
        if (pageIndexZeroBased < 0 || pageIndexZeroBased >= pageCount)
            throw new ImportException($"PDF 页码超出范围（共 {pageCount} 页）");

        double widthMm, heightMm;
        try
        {
            var size = Conversion.GetPageSize(bytes, pageIndexZeroBased);
            widthMm = size.Width * 25.4 / 72.0;
            heightMm = size.Height * 25.4 / 72.0;
        }
        catch (Exception ex) { throw Translate(ex); }
        if (!double.IsFinite(widthMm) || !double.IsFinite(heightMm) || widthMm <= 0.5 || heightMm <= 0.5)
            throw new ImportException("PDF 页面尺寸无效");

        // 超大页面限制像素，避免内存耗尽；限制时记录实际 DPI 用于清晰度提示
        double maxDimInch = Math.Max(widthMm, heightMm) / 25.4;
        int usedDpi = Math.Min(dpi, (int)Math.Floor(MaxRenderPixels / maxDimInch));
        if (usedDpi < 1) throw new ImportException("PDF 页面过大或渲染分辨率无效");

        try
        {
            var options = new RenderOptions(Dpi: usedDpi, WithAnnotations: true, WithFormFill: true);
            var bitmap = Conversion.ToImage(bytes, pageIndexZeroBased, password: null, options: options);
            if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
                throw new ImportException("PDF 页面渲染失败（结果为空）");
            if (bitmap.ColorType != SKColorType.Bgra8888)
            {
                var converted = bitmap.Copy(SKColorType.Bgra8888) ?? bitmap;
                if (!ReferenceEquals(converted, bitmap)) bitmap.Dispose();
                bitmap = converted;
            }
            return new PdfRenderResult(bitmap, widthMm, heightMm, usedDpi);
        }
        catch (ImportException) { throw; }
        catch (Exception ex) { throw Translate(ex); }
    }

    private static ImportException Translate(Exception ex)
    {
        return ex switch
        {
            PdfPasswordProtectedException => new ImportException("PDF 已加密，请先解除密码保护后再导入（轻印不会绕过加密）", ex),
            PdfUnsupportedSecuritySchemeException => new ImportException("PDF 使用了不支持的加密方式，请先解除密码保护后再导入", ex),
            PdfInvalidFormatException => new ImportException("PDF 文件已损坏或不是有效的 PDF", ex),
            PdfCannotOpenFileException => new ImportException("无法打开 PDF 文件（文件可能损坏或被占用）", ex),
            PdfPageNotFoundException => new ImportException("PDF 页面不存在", ex),
            _ => new ImportException("PDF 无法读取：" + (ex.Message ?? ex.GetType().Name), ex)
        };
    }
}
