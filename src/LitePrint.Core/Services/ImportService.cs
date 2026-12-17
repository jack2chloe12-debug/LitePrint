using SkiaSharp;

namespace LitePrint.Core;

public sealed record ImportProbe(TicketKind Kind, int PageCount);

/// <summary>把文件/剪贴板字节转成票据对象：PDF 指定页、图片 EXIF 摆正、DPI 判定、保守去白边、自动适应。</summary>
public sealed class ImportService
{
    public const double FitInsetMm = 2.0;
    private readonly SourceStore _store;

    public ImportService(SourceStore store)
    {
        _store = store;
    }

    /// <summary>识别类型并读取 PDF 页数。失败抛出 ImportException（消息可直接显示）。</summary>
    public ImportProbe Probe(byte[] bytes)
    {
        if (bytes.Length == 0) throw new ImportException("文件内容为空");
        if (ImageMetadataReader.IsPdf(bytes))
        {
            int count = PdfRenderer.GetPageCount(bytes);
            if (count <= 0) throw new ImportException("PDF 没有可显示的页面");
            return new ImportProbe(TicketKind.Pdf, count);
        }
        if (ImageMetadataReader.IsPng(bytes) || ImageMetadataReader.IsJpeg(bytes))
        {
            return new ImportProbe(TicketKind.Image, 1);
        }
        throw new ImportException("不支持的文件类型（仅支持 PDF、JPG、JPEG、PNG）");
    }

    /// <summary>探测 PDF 指定页是否可读取/尺寸是否有效，用于多页选择预览。</summary>
    public static (double WidthMm, double HeightMm) GetPdfPageSizeMm(byte[] bytes, int pageIndexZeroBased)
        => PdfRenderer.GetPageSizeMm(bytes, pageIndexZeroBased);

    /// <summary>
    /// 创建票据并自动适应到 usableRect（等比居中，留 FitInsetMm 内边距）。
    /// autoTrim 时先保守去白边再适应。不会修改源文件。
    /// </summary>
    public TicketItem CreateTicket(byte[] bytes, string displayName, TicketKind kind, int pageIndexOneBased, int pageCount,
        bool autoTrim, MmRect usableRect, bool fromClipboard = false, string? sourcePath = null)
    {
        TicketItem ticket;
        if (kind == TicketKind.Pdf)
        {
            int idx = pageIndexOneBased - 1;
            if (idx < 0 || idx >= pageCount) throw new ImportException("PDF 页码超出范围");
            var rendered = PdfRenderer.RenderPage(bytes, idx);
            string id = _store.Add(rendered.Bitmap);
            ticket = new TicketItem
            {
                Kind = TicketKind.Pdf,
                DisplayName = displayName,
                SourcePath = sourcePath,
                SourceId = id,
                PageIndex = pageIndexOneBased,
                PageCount = pageCount,
                NaturalWidthMm = rendered.WidthMm,
                NaturalHeightMm = rendered.HeightMm,
                HasReliableSize = true,
                SizeConfirmed = true,
                SourcePixelWidth = rendered.Bitmap.Width,
                SourcePixelHeight = rendered.Bitmap.Height,
                RenderDpi = rendered.DpiUsed,
                WidthMm = rendered.WidthMm,
                HeightMm = rendered.HeightMm
            };
        }
        else
        {
            var loaded = ImageLoader.Load(bytes);
            var meta = loaded.Metadata;
            string id = _store.Add(loaded.Bitmap);
            bool reliable = meta.HasReliableDpi;
            ticket = new TicketItem
            {
                Kind = TicketKind.Image,
                DisplayName = displayName,
                SourcePath = sourcePath,
                SourceId = id,
                PageIndex = 1,
                PageCount = 1,
                NaturalWidthMm = meta.UprightNaturalWidthMm,
                NaturalHeightMm = meta.UprightNaturalHeightMm,
                HasReliableSize = reliable,
                SizeConfirmed = reliable,
                SourcePixelWidth = loaded.Bitmap.Width,
                SourcePixelHeight = loaded.Bitmap.Height,
                RenderDpi = reliable && meta.DpiX is { } dx ? dx : 96.0,
                WidthMm = meta.UprightNaturalWidthMm,
                HeightMm = meta.UprightNaturalHeightMm
            };
        }

        if (autoTrim)
        {
            var bitmap = _store.Get(ticket.SourceId);
            if (bitmap != null)
            {
                var crop = WhitespaceTrimmer.Detect(bitmap, ticket.RenderDpi);
                if (crop is { } c)
                {
                    ticket.ApplyCrop(c.X, c.Y, c.W, c.H);
                    ticket.AutoTrimmed = true;
                }
            }
        }

        var fitRect = usableRect;
        if (usableRect.Width > 8 && usableRect.Height > 8)
            fitRect = usableRect.Inflate(-FitInsetMm);
        ticket.FitToRect(fitRect);
        return ticket;
    }
}
