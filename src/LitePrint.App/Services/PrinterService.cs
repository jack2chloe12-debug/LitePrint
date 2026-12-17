using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LitePrint.App.Dialogs;
using LitePrint.Core;
using SkiaSharp;

namespace LitePrint.App.Services;

public sealed record PrinterInfo(string Name, bool IsDefault, bool IsOffline, bool HasProblem, string StatusText)
{
    public string DisplayName => IsDefault ? Name + "（默认）" : Name;
}

/// <summary>本机打印机的枚举、可打印区域查询与提交。只使用 System.Printing，不联网。</summary>
public static class PrinterService
{
    private const double MmPerDip = 25.4 / 96.0;
    internal const double DipPerMm = 96.0 / 25.4;

    public static IReadOnlyList<PrinterInfo> GetPrinters()
    {
        var list = new List<PrinterInfo>();
        try
        {
            using var server = new LocalPrintServer();
            string? defaultName = null;
            try { defaultName = server.DefaultPrintQueue?.FullName; } catch { }
            var queues = server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections });
            foreach (var q in queues)
            {
                try
                {
                    q.Refresh();
                    var s = q.QueueStatus;
                    bool offline = (s & (PrintQueueStatus.Offline | PrintQueueStatus.NotAvailable)) != 0;
                    bool problem = offline || (s & (PrintQueueStatus.Error | PrintQueueStatus.PaperOut | PrintQueueStatus.PaperJam | PrintQueueStatus.Paused | PrintQueueStatus.PaperProblem | PrintQueueStatus.OutputBinFull | PrintQueueStatus.UserIntervention | PrintQueueStatus.ServerUnknown)) != 0;
                    bool isDefault = defaultName != null && string.Equals(q.FullName, defaultName, StringComparison.OrdinalIgnoreCase);
                    list.Add(new PrinterInfo(q.FullName, isDefault, offline, problem, DescribeStatus(s)));
                }
                catch { }
            }
        }
        catch { }
        list.Sort((a, b) => a.IsDefault != b.IsDefault ? (a.IsDefault ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }

    private static string DescribeStatus(PrintQueueStatus s)
    {
        var parts = new List<string>();
        if ((s & PrintQueueStatus.Offline) != 0) parts.Add("脱机");
        if ((s & PrintQueueStatus.NotAvailable) != 0) parts.Add("不可用");
        if ((s & PrintQueueStatus.Paused) != 0) parts.Add("已暂停");
        if ((s & PrintQueueStatus.PaperOut) != 0) parts.Add("缺纸");
        if ((s & PrintQueueStatus.PaperJam) != 0) parts.Add("卡纸");
        if ((s & PrintQueueStatus.PaperProblem) != 0) parts.Add("纸张问题");
        if ((s & PrintQueueStatus.OutputBinFull) != 0) parts.Add("出纸盒已满");
        if ((s & PrintQueueStatus.UserIntervention) != 0) parts.Add("需要人工处理");
        if ((s & PrintQueueStatus.Error) != 0) parts.Add("错误");
        if ((s & PrintQueueStatus.ServerUnknown) != 0) parts.Add("打印服务异常");
        if ((s & PrintQueueStatus.Printing) != 0) parts.Add("打印中");
        if ((s & PrintQueueStatus.Processing) != 0) parts.Add("处理中");
        return parts.Count == 0 ? "就绪" : string.Join("、", parts);
    }

    /// <summary>返回 null 表示打印机当前可用；否则返回给用户看的中文原因。</summary>
    public static string? CheckPrinterUsable(PrinterInfo? p)
    {
        if (p == null) return "未选择打印机：请在底部选择打印机，或点“刷新”。";
        if (p.IsOffline) return $"打印机「{p.Name}」当前离线（{p.StatusText}）。请检查电源与连接后重试，当前排版会保留。";
        if (p.HasProblem) return $"打印机「{p.Name}」当前不可用：{p.StatusText}。请先处理打印机状态后重试，当前排版会保留。";
        return null;
    }

    /// <summary>读取指定打印机在 A4 纵向下的可打印区域（mm，原点为纸张左上角）。读不到返回 null。</summary>
    public static MmRect? GetPrintableArea(string printerName)
    {
        try
        {
            using var server = new LocalPrintServer();
            using var queue = new PrintQueue(server, printerName);
            PrintTicket ticket;
            try { ticket = BuildTicket(queue); } catch { ticket = queue.DefaultPrintTicket; }
            var caps = queue.GetPrintCapabilities(ticket);
            var area = caps?.PageImageableArea;
            if (area == null) return null;
            double x = area.OriginWidth * MmPerDip, y = area.OriginHeight * MmPerDip;
            double w = area.ExtentWidth * MmPerDip, h = area.ExtentHeight * MmPerDip;
            if (!(w > 20) || !(h > 20)) return null;
            return new MmRect(x, y, w, h);
        }
        catch
        {
            return null;
        }
    }

    private static PrintTicket BuildTicket(PrintQueue queue)
    {
        var t = queue.DefaultPrintTicket;
        t.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4);
        t.PageOrientation = PageOrientation.Portrait;
        t.CopyCount = 1;
        try
        {
            var merged = queue.MergeAndValidatePrintTicket(queue.UserPrintTicket, t);
            if (merged.ValidatedPrintTicket != null) return merged.ValidatedPrintTicket;
        }
        catch { }
        return t;
    }

    /// <summary>提交一份打印任务。注意：返回表示任务已提交到打印队列，不代表纸张已实际印出。</summary>
    public static void Submit(DocumentState state, SourceStore store, string printerName, PrintRange range, int copies, PrintColorMode colorMode, bool clipToUsable, MmRect? printableArea, string description)
    {
        using var server = new LocalPrintServer();
        using var queue = new PrintQueue(server, printerName);
        var ticket = BuildTicket(queue);
        var dialog = new PrintDialog { PrintQueue = queue, PrintTicket = ticket };
        var paginator = new LitePrintPaginator(state, store, range, Math.Max(1, copies), colorMode, clipToUsable, printableArea);
        dialog.PrintDocument(paginator, description);
    }

    public static void SubmitTestPage(string printerName, byte[] pdfBytes)
    {
        using var server = new LocalPrintServer();
        using var queue = new PrintQueue(server, printerName);
        var ticket = BuildTicket(queue);
        var dialog = new PrintDialog { PrintQueue = queue, PrintTicket = ticket };
        using var rendered = PdfRenderer.RenderPage(pdfBytes, 0, 300);
        var bmp = Ui.FromSkBitmap(rendered.Bitmap);
        if (bmp == null) throw new InvalidOperationException("测试页渲染失败。");
        dialog.PrintDocument(new SingleImagePaginator(bmp), "轻印 LitePrint 测试页");
    }

    public static string WpfFamily(string family) => family switch
    {
        "黑体" => "SimHei",
        "楷体" => "KaiTi",
        "仿宋" => "FangSong",
        "Arial" => "Arial",
        _ => "DengXian",
    };
}

/// <summary>把排版画到 A4 固定尺寸页面（96 DIP 坐标，打印机按 100% 输出，不再缩放）。</summary>
internal sealed class LitePrintPaginator : DocumentPaginator
{
    private readonly DocumentState _state;
    private readonly SourceStore _store;
    private readonly PrintRange _range;
    private readonly int _copies;
    private readonly PrintColorMode _mode;
    private readonly bool _clip;
    private readonly MmRect? _printableArea;
    private readonly Size _pageSize;
    private const double DipPerMm = PrinterService.DipPerMm;

    public static readonly Size DefaultPageSize = new(PaperLayout.A4WidthMm * 96.0 / 25.4, PaperLayout.A4HeightMm * 96.0 / 25.4);

    public LitePrintPaginator(DocumentState state, SourceStore store, PrintRange range, int copies, PrintColorMode mode, bool clip, MmRect? printableArea)
    {
        _state = state; _store = store; _range = range; _copies = Math.Max(1, copies); _mode = mode; _clip = clip; _printableArea = printableArea;
        _pageSize = DefaultPageSize;
    }

    public override bool IsPageCountValid => true;
    public override int PageCount => _copies;
    public override Size PageSize { get => _pageSize; set { } }
    public override IDocumentPaginatorSource? Source => null;

    public override DocumentPage GetPage(int pageNumber)
    {
        var visual = BuildVisual();
        return new DocumentPage(visual, _pageSize, new Rect(new Point(0, 0), _pageSize), new Rect(new Point(0, 0), _pageSize));
    }

    private DrawingVisual BuildVisual()
    {
        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        dc.DrawRectangle(Brushes.White, null, new Rect(new Point(0, 0), _pageSize));
        var layout = _state.Layout;
        for (int f = 0; f < 2; f++)
        {
            if (!_range.Includes(f)) continue;
            var frame = _state.Frame(f);
            if (!frame.HasContent) continue;
            var usable = layout.GetUsableRect(f, _printableArea);
            bool pushed = false;
            if (_clip && usable.Width > 0.01 && usable.Height > 0.01)
            {
                dc.PushClip(new RectangleGeometry(new Rect(usable.X * DipPerMm, usable.Y * DipPerMm, usable.Width * DipPerMm, usable.Height * DipPerMm)));
                pushed = true;
            }
            if (frame.Ticket is { } t) DrawTicket(dc, t);
            foreach (var tx in frame.Texts) DrawText(dc, tx);
            if (pushed) dc.Pop();
        }
        DrawFrameLines(dc, layout, _range);
        dc.Close();
        return visual;
    }

    private void DrawTicket(DrawingContext dc, TicketItem t)
    {
        var bmp = TicketBitmap.Get(t, _store, out bool dispose);
        if (bmp == null) throw new InvalidOperationException("找不到票据位图。");
        SKBitmap? gray = null;
        try
        {
            BitmapSource? source;
            if (_mode == PrintColorMode.Grayscale)
            {
                gray = TicketBitmap.ToGrayscale(bmp);
                source = Ui.FromSkBitmap(gray);
            }
            else source = Ui.FromSkBitmap(bmp);
            if (source == null) throw new InvalidOperationException("无法加载打印位图。");
            double cx = t.CenterXMm * DipPerMm, cy = t.CenterYMm * DipPerMm;
            double w = t.WidthMm * DipPerMm, h = t.HeightMm * DipPerMm;
            dc.PushTransform(new RotateTransform(t.RotationDegrees, cx, cy));
            dc.DrawImage(source, new Rect(cx - w / 2, cy - h / 2, w, h));
            dc.Pop();
        }
        finally
        {
            gray?.Dispose();
            if (dispose) bmp.Dispose();
        }
    }

    private void DrawText(DrawingContext dc, TextItem tx)
    {
        var layout = TextLayout.Measure(tx);
        var typeface = new Typeface(new FontFamily(PrinterService.WpfFamily(tx.FontFamily)), FontStyles.Normal, tx.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        Brush brush = _mode == PrintColorMode.Grayscale ? Brushes.Black : FreezeBrush(tx.ColorHex);
        double emDip = tx.FontSizePt * 25.4 / 72.0 * DipPerMm;
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            var line = layout.Lines[i];
            if (line.Text.Length == 0) continue;
            var ft = new FormattedText(line.Text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, emDip, brush, 1.0);
            double x = (tx.XMm + line.XOffsetMm) * DipPerMm;
            double baseline = (tx.YMm + i * layout.LineHeightMm + layout.BaselineOffsetMm) * DipPerMm;
            dc.DrawText(ft, new Point(x, baseline - ft.Baseline));
        }
    }

    private static Brush FreezeBrush(string hex)
    {
        try
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
        catch { return Brushes.Black; }
    }

    private static void DrawFrameLines(DrawingContext dc, PaperLayout layout, PrintRange range)
    {
        if (layout.ShowBorder)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51)), 0.25 * DipPerMm);
            pen.Freeze();
            for (int f = 0; f < 2; f++)
            {
                if (!range.Includes(f)) continue;
                var r = layout.GetFrameBaseRect(f);
                dc.DrawRectangle(null, pen, new Rect(r.X * DipPerMm, r.Y * DipPerMm, r.Width * DipPerMm, r.Height * DipPerMm));
            }
        }
        if (layout.ShowCutLine && range == PrintRange.All && layout.GetFrameBaseRect(0).Height > 0)
        {
            var top = layout.GetFrameBaseRect(0);
            var bottom = layout.GetFrameBaseRect(1);
            double y = (top.Bottom + bottom.Y) / 2.0;
            double x0 = Math.Min(top.X, bottom.X);
            double x1 = Math.Max(top.Right, bottom.Right);
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51)), 0.2 * DipPerMm)
            {
                DashStyle = new DashStyle(new double[] { 3, 2 }, 0)
            };
            pen.Freeze();
            dc.DrawLine(pen, new Point(x0 * DipPerMm, y * DipPerMm), new Point(x1 * DipPerMm, y * DipPerMm));
        }
    }
}

/// <summary>测试页分页器：整页铺一张图。</summary>
internal sealed class SingleImagePaginator : DocumentPaginator
{
    private readonly BitmapSource _image;
    private const double DipPerMm = PrinterService.DipPerMm;
    private readonly Size _pageSize = LitePrintPaginator.DefaultPageSize;
    public SingleImagePaginator(BitmapSource image) { _image = image; }
    public override bool IsPageCountValid => true;
    public override int PageCount => 1;
    public override Size PageSize { get => _pageSize; set { } }
    public override IDocumentPaginatorSource? Source => null;
    public override DocumentPage GetPage(int pageNumber)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(new Point(0, 0), _pageSize));
            dc.DrawImage(_image, new Rect(new Point(0, 0), _pageSize));
        }
        return new DocumentPage(visual, _pageSize, new Rect(new Point(0, 0), _pageSize), new Rect(new Point(0, 0), _pageSize));
    }
}
