using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LitePrint.App.Dialogs;
using LitePrint.Core;
using SkiaSharp;

namespace LitePrint.App.Controls;

/// <summary>
/// A4 页面自绘控件：编辑态（打印框虚线、选中手柄、越界提示）与最终预览态共用同一套毫米坐标。
/// 控件只负责绘制，不直接修改文档；交互由 MainWindow 处理。
/// </summary>
public sealed class PageView : FrameworkElement
{
    public const double PagePaddingDip = 26;
    public const double MinZoom = 25;
    public const double MaxZoom = 400;

    public DocumentState? State { get; set; }
    public SourceStore? Store { get; set; }
    public int SelFrame { get; set; } = -1;
    public bool SelIsText { get; set; }
    public Guid SelTextId { get; set; }
    public double ZoomPercent { get; private set; } = 100;
    public bool FinalPreview { get; set; }
    public MmRect? PrintableArea { get; set; }
    public PrintRange Range { get; set; } = PrintRange.All;
    /// <summary>最终预览与打印共用：灰度模式下票据转灰、文字变黑。</summary>
    public PrintColorMode PrintColorMode { get; set; } = PrintColorMode.Color;
    public bool TextToolActive { get; set; }
    public int DragHoverFrame { get; set; } = -1;
    /// <summary>拖动时命中居中 / 框中心的参考线（毫米，null 表示不显示）。</summary>
    public double? SnapGuideXMm { get; set; }
    public double? SnapGuideYMm { get; set; }
    private const string EmptyImportLabel = "＋ 导入文件";
    private const string EmptyPasteLabel = "粘贴图片";

    internal readonly record struct PreviewKey(string Id, double X, double Y, double W, double H, bool Gray, int Size);
    // shortcut: 仅保留最近四张预览（双框 × 两种颜色），多页排版时改为按字节限额。
    private readonly List<(PreviewKey Key, BitmapSource Image)> _bitmapCache = new(4);
    private readonly Dictionary<string, Brush> _brushCache = new();

    // 调色（与 App.xaml 的明亮扁平调色板一致）
    private static readonly Brush PageBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
    private static readonly Brush ShadowBrush = Freeze(new SolidColorBrush(Color.FromRgb(214, 226, 240)));
    private static readonly Brush PageBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(186, 202, 221)));
    private static readonly Brush FrameFillBrush = Freeze(new SolidColorBrush(Color.FromRgb(246, 249, 253)));
    private static readonly Brush FrameDimBrush = Freeze(new SolidColorBrush(Color.FromRgb(238, 242, 248)));
    private static readonly Brush FrameDashBrush = Freeze(new SolidColorBrush(Color.FromRgb(166, 184, 207)));
    private static readonly Brush ChipBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(226, 236, 248)));
    private static readonly Brush ChipInkBrush = Freeze(new SolidColorBrush(Color.FromRgb(55, 82, 120)));
    private static readonly Brush MutedBrush = Freeze(new SolidColorBrush(Color.FromRgb(120, 136, 158)));
    private static readonly Brush AccentBrush = Freeze(new SolidColorBrush(Color.FromRgb(37, 99, 235)));
    // 选中文字的高亮底必须半透明，否则会盖住文字本身（仅用于选中文字时垫底）。
    private static readonly Brush AccentSoftBrush = Freeze(new SolidColorBrush(Color.FromArgb(70, 191, 219, 254)));
    private static readonly Brush VioletBrush = Freeze(new SolidColorBrush(Color.FromRgb(109, 40, 217)));
    private static readonly Brush AmberBrush = Freeze(new SolidColorBrush(Color.FromRgb(180, 83, 9)));
    private static readonly Brush AmberSoftBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 243, 214)));
    private static readonly Brush RoseBrush = Freeze(new SolidColorBrush(Color.FromRgb(190, 18, 60)));
    private static readonly Brush RoseSoftBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 228, 234)));
    private static readonly Brush WhiteBrush = Freeze(new SolidColorBrush(Colors.White));
    private static readonly Brush GuideBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(120, 120, 120)));

    public PageView()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified);
        SetZoom(100);
    }

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>每毫米对应的 DIP 数（96 DPI 屏幕基准）。</summary>
    public double DipPerMm => 96.0 / 25.4 * ZoomPercent / 100.0;

    public void SetZoom(double percent)
    {
        ZoomPercent = Math.Clamp(percent, MinZoom, MaxZoom);
        Width = PaperLayout.A4WidthMm * DipPerMm + PagePaddingDip * 2;
        Height = PaperLayout.A4HeightMm * DipPerMm + PagePaddingDip * 2;
        InvalidateVisual();
    }

    public Point MmToDip(double xMm, double yMm)
        => new(PagePaddingDip + xMm * DipPerMm, PagePaddingDip + yMm * DipPerMm);

    public Point MmToDip(MmPoint p) => MmToDip(p.X, p.Y);

    public MmPoint DipToMm(Point p)
        => new((p.X - PagePaddingDip) / DipPerMm, (p.Y - PagePaddingDip) / DipPerMm);

    /// <summary>把元素坐标（相对 PageView）换算成毫米。命中测试用。</summary>
    public MmPoint ElementToMm(Point elementPoint) => DipToMm(elementPoint);

    // ---------- 渲染 ----------

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double dip = DipPerMm;
        var origin = new Point(PagePaddingDip, PagePaddingDip);
        double pw = PaperLayout.A4WidthMm * dip;
        double ph = PaperLayout.A4HeightMm * dip;

        // 扁平偏移底面 + 纸面
        dc.DrawRectangle(ShadowBrush, null, new Rect(origin.X + 5, origin.Y + 6, pw, ph));
        dc.DrawRectangle(PageBrush, new Pen(PageBorderBrush, 1), new Rect(origin.X, origin.Y, pw, ph));

        var state = State;
        if (state == null) return;
        var layout = state.Layout;
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        if (FinalPreview)
        {
            RenderFinal(dc, state, layout, origin, pw, ph, dip, ppd);
            return;
        }

        // ---------- 编辑态 ----------
        for (int f = 0; f < 2; f++)
        {
            var frame = state.Frame(f);
            var baseRect = layout.GetFrameBaseRect(f);
            var rectDip = new Rect(MmToDip(baseRect.X, baseRect.Y), new Size(baseRect.Width * dip, baseRect.Height * dip));
            bool included = Range.Includes(f);
            dc.DrawRectangle(included ? FrameFillBrush : FrameDimBrush, null, rectDip);
            if (included)
            {
                if (frame.Ticket is { } tk) DrawTicket(dc, tk, dip);
                foreach (var tx in frame.Texts) DrawTextItem(dc, tx, dip, ppd);
            }
            else
            {
                // 不在输出范围内的框：内容淡化显示，提示不输出
                if (frame.Ticket is { } tk2) DrawTicket(dc, tk2, dip, 0.32);
                foreach (var tx in frame.Texts) DrawTextItem(dc, tx, dip, ppd, 0.35);
            }

            // 可打印区域边界（与打印框不同时，细紫点线）
            if (PrintableArea is { } pa && included)
            {
                var usable = layout.GetUsableRect(f, pa);
                if (usable.Width > 0.01 && usable.Height > 0.01)
                {
                    var uDip = new Rect(MmToDip(usable.X, usable.Y), new Size(usable.Width * dip, usable.Height * dip));
                    var penP = new Pen(VioletBrush, 1) { DashStyle = new DashStyle(new double[] { 1.5, 3.5 }, 0), Brush = VioletBrush };
                    penP.Brush = new SolidColorBrush(Color.FromArgb(130, 109, 40, 217));
                    dc.DrawRectangle(null, penP, uDip);
                }
            }

            // 打印框虚线边界
            var dash = new Pen(FrameDashBrush, 1.1) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) };
            dc.DrawRectangle(null, dash, rectDip);

            // 越界提醒（琥珀色框）
            if (included && frame.Ticket is { } tOver && IsTicketOverflowing(tOver, f))
            {
                dc.DrawRectangle(null, new Pen(AmberBrush, 2.2), rectDip);
            }

            // 拖拽悬停
            if (DragHoverFrame == f)
            {
                dc.DrawRectangle(null, new Pen(AccentBrush, 2.4), rectDip);
            }

            // 框标签
            string chip = f == 0 ? "上框" : "下框";
            if (!included) chip += " · 不输出";
            if (DragHoverFrame == f) chip = "松开导入到" + (f == 0 ? "上框" : "下框");
            DrawChip(dc, chip, rectDip, origin, ppd, DragHoverFrame == f);

            // 空框提示
            if (frame.Ticket == null && frame.Texts.Count == 0)
            {
                DrawEmptyHint(dc, rectDip, origin, ppd, included);
            }
        }

        // 选中框
        if (SelFrame is 0 or 1 && SelFrame < 2)
        {
            var frame = state.Frame(SelFrame);
            if (SelIsText)
            {
                var text = frame.Texts.FirstOrDefault(x => x.Id == SelTextId);
                if (text != null)
                {
                    var b = TextLayout.GetBounds(text);
                    if (b.Width < 2) b = new MmRect(b.X, b.Y, 4, Math.Max(b.Height, 2));
                    var r = new Rect(MmToDip(b.X - 0.8, b.Y - 0.8), new Size((b.Width + 1.6) * dip, (b.Height + 1.6) * dip));
                    dc.DrawRectangle(AccentSoftBrush.Clone(), null, r); // 浅蓝底提示可拖动
                    var pen = new Pen(AccentBrush, 1.4) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
                    dc.DrawRectangle(null, pen, r);
                }
            }
            else if (frame.Ticket is { } t)
            {
                DrawTicketSelection(dc, t, dip);
            }
        }

        // 拖动吸附参考线（磁吸到纸张中轴或打印框中心）
        if (SnapGuideXMm is { } gx || SnapGuideYMm is { } gy)
        {
            var guidePen = new Pen(AccentBrush, 1.2) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
            if (SnapGuideXMm is { } x) dc.DrawLine(guidePen, MmToDip(x, -4), MmToDip(x, PaperLayout.A4HeightMm + 4));
            if (SnapGuideYMm is { } y) dc.DrawLine(guidePen, MmToDip(-4, y), MmToDip(PaperLayout.A4WidthMm + 4, y));
        }
    }

    private bool IsTicketOverflowing(TicketItem t, int frame)
    {
        var state = State; if (state == null) return false;
        var bounds = t.GetBoundsMm();
        var usable = state.Layout.GetUsableRect(frame, PrintableArea);
        return bounds.X < usable.X - 0.01 || bounds.Y < usable.Y - 0.01 || bounds.Right > usable.Right + 0.01 || bounds.Bottom > usable.Bottom + 0.01;
    }

    private void RenderFinal(DrawingContext dc, DocumentState state, PaperLayout layout, Point origin, double pw, double ph, double dip, double ppd)
    {
        var layoutPaper = state.Layout;
        dc.PushClip(new RectangleGeometry(new Rect(origin.X, origin.Y, pw, ph)));
        for (int f = 0; f < 2; f++)
        {
            if (!Range.Includes(f)) continue;
            var frame = state.Frame(f);
            if (!frame.HasContent) continue;
            var usable = layout.GetUsableRect(f, PrintableArea);
            bool pushed = false;
            // 与 PrinterService.LitePrintPaginator 完全一致：最终预览始终按打印框 ∩ 可打印区域裁剪。
            if (usable.Width > 0.01 && usable.Height > 0.01)
            {
                dc.PushClip(new RectangleGeometry(new Rect(MmToDip(usable.X, usable.Y), new Size(usable.Width * dip, usable.Height * dip))));
                pushed = true;
            }
            bool gray = PrintColorMode == PrintColorMode.Grayscale;
            if (frame.Ticket is { } t) DrawTicket(dc, t, dip, grayscale: gray);
            foreach (var tx in frame.Texts) DrawTextItem(dc, tx, dip, ppd, colorOverride: gray ? Brushes.Black : null);
            if (pushed) dc.Pop();
        }
        dc.Pop();

        // 打印框边框 / 中间裁切线：与 PrinterService.DrawFrameLines 同色、同粗细、同虚线、同范围。
        var lineColor = Color.FromRgb(0x37, 0x41, 0x51);
        if (layoutPaper.ShowBorder)
        {
            var pen = new Pen(new SolidColorBrush(lineColor), 0.25 * dip);
            for (int f = 0; f < 2; f++)
            {
                if (!Range.Includes(f)) continue;
                var r = layoutPaper.GetFrameBaseRect(f);
                var rDip = new Rect(MmToDip(r.X, r.Y), new Size(r.Width * dip, r.Height * dip));
                dc.DrawRectangle(null, pen, rDip);
            }
        }
        if (layoutPaper.ShowCutLine && Range == PrintRange.All && layoutPaper.GetFrameBaseRect(0).Height > 0)
        {
            var top = layoutPaper.GetFrameBaseRect(0);
            var bottom = layoutPaper.GetFrameBaseRect(1);
            double y = (top.Bottom + bottom.Y) / 2.0;
            double x0 = Math.Min(top.X, bottom.X);
            double x1 = Math.Max(top.Right, bottom.Right);
            var pen2 = new Pen(new SolidColorBrush(lineColor), 0.2 * dip) { DashStyle = new DashStyle(new double[] { 3, 2 }, 0) };
            dc.DrawLine(pen2, MmToDip(x0, y), MmToDip(x1, y));
        }
    }

    private void DrawChip(DrawingContext dc, string text, Rect frameDip, Point origin, double ppd, bool active)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            11.5, active ? WhiteBrush : ChipInkBrush, ppd);
        double w = ft.Width + 14, h = ft.Height + 4;
        double x = frameDip.X + 2;
        double y = frameDip.Y - h - 4;
        if (y < origin.Y - 2) y = frameDip.Y + 4;
        var r = new Rect(x, y, w, h);
        dc.DrawRoundedRectangle(active ? AccentBrush : ChipBgBrush, null, r, 6, 6);
        dc.DrawText(ft, new Point(x + 7, y + 2));
    }

    private void DrawEmptyHint(DrawingContext dc, Rect frameDip, Point origin, double ppd, bool included)
    {
        var family = new FontFamily("Segoe UI, Microsoft YaHei UI");
        var tf = new Typeface(family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var ft1 = new FormattedText(TextToolActive ? "点击此处放置文字" : "拖入 PDF / 图片，或双击导入",
            CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 13, MutedBrush, ppd);
        var ft2 = new FormattedText(TextToolActive ? "文字工具已开启" : "也可 Ctrl+V 粘贴截图",
            CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11.5, MutedBrush, ppd);
        double cx = frameDip.X + frameDip.Width / 2, cy = frameDip.Y + frameDip.Height / 2;
        if (frameDip.Width < ft1.Width + 20)
        {
            // 极窄框：不画提示，避免溢出
            return;
        }

        // 空框直接给出两个可点按钮（0.2.0）：导入文件 / 粘贴图片
        bool buttons = !TextToolActive && !FinalPreview && TryGetEmptyButtonRects(frameDip, ppd, out var imp, out var pas);

        // 图标：扁平小票据轮廓
        double iw = 34, ih = 42;
        double titleY = buttons ? cy - 64 : cy;
        var iconRect = new Rect(cx - iw / 2, titleY - ih - 12, iw, ih);
        var iconPen = new Pen(FrameDashBrush, 1.4);
        dc.DrawRoundedRectangle(WhiteBrush, iconPen, iconRect, 5, 5);
        dc.DrawLine(iconPen, new Point(iconRect.X + 8, iconRect.Y + 14), new Point(iconRect.Right - 8, iconRect.Y + 14));
        dc.DrawLine(iconPen, new Point(iconRect.X + 8, iconRect.Y + 21), new Point(iconRect.Right - 8, iconRect.Y + 21));
        dc.DrawLine(iconPen, new Point(iconRect.X + 8, iconRect.Y + 28), new Point(iconRect.Right - 14, iconRect.Y + 28));
        dc.DrawText(ft1, new Point(cx - ft1.Width / 2, titleY));
        double hintY = buttons ? cy + 20 : titleY + ft1.Height + 3;
        dc.DrawText(ft2, new Point(cx - ft2.Width / 2, hintY));

        if (!buttons) return;
        var btnInk = Freeze(new SolidColorBrush(Color.FromRgb(37, 99, 235)));
        var btnSoft = Freeze(new SolidColorBrush(Color.FromRgb(220, 233, 255)));
        var btnInkDark = Freeze(new SolidColorBrush(Color.FromRgb(30, 64, 175)));
        var btnLabel = Freeze(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
        dc.DrawRoundedRectangle(btnInk, null, imp, 9, 9);
        var ti = new FormattedText(EmptyImportLabel, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 12.5, btnLabel, ppd);
        dc.DrawText(ti, new Point(imp.X + (imp.Width - ti.Width) / 2, imp.Y + (imp.Height - ti.Height) / 2));
        dc.DrawRoundedRectangle(btnSoft, null, pas, 9, 9);
        var tp = new FormattedText(EmptyPasteLabel, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 12.5, btnInkDark, ppd);
        dc.DrawText(tp, new Point(pas.X + (pas.Width - tp.Width) / 2, pas.Y + (pas.Height - tp.Height) / 2));
    }

    /// <summary>空框内「导入文件 / 粘贴图片」按钮的命中矩形（控件 DIP 坐标）。</summary>
    private bool TryGetEmptyButtonRects(Rect frameDip, double ppd, out Rect import, out Rect paste)
    {
        import = default; paste = default;
        if (frameDip.Width < 250 || frameDip.Height < 150) return false;
        var tf = new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var ti = new FormattedText(EmptyImportLabel, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 12.5, MutedBrush, ppd);
        var tp = new FormattedText(EmptyPasteLabel, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 12.5, MutedBrush, ppd);
        double w1 = ti.Width + 30, w2 = tp.Width + 30, h = 32, gap = 10;
        double cx = frameDip.X + frameDip.Width / 2, cy = frameDip.Y + frameDip.Height / 2;
        double x0 = cx - (w1 + w2 + gap) / 2;
        double y0 = cy - 24;
        import = new Rect(x0, y0, w1, h);
        paste = new Rect(x0 + w1 + gap, y0, w2, h);
        return true;
    }

    /// <summary>命中空框按钮：返回所属框与是否为粘贴按钮。仅空框在编辑态可用。</summary>
    public bool TryHitEmptyButton(Point elementPoint, out int frame, out bool paste)
    {
        frame = -1; paste = false;
        var state = State;
        if (state == null || FinalPreview || TextToolActive) return false;
        double dip = DipPerMm, ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (int f = 0; f < 2; f++)
        {
            var fr = state.Frame(f);
            if (fr.Ticket != null || fr.Texts.Count != 0) continue;
            var rm = state.Layout.GetFrameBaseRect(f);
            var rd = new Rect(MmToDip(rm.X, rm.Y), new Size(rm.Width * dip, rm.Height * dip));
            if (!TryGetEmptyButtonRects(rd, ppd, out var imp, out var pas)) continue;
            if (imp.Contains(elementPoint)) { frame = f; paste = false; return true; }
            if (pas.Contains(elementPoint)) { frame = f; paste = true; return true; }
        }
        return false;
    }

    private void DrawTicket(DrawingContext dc, TicketItem t, double dip, double opacity = 1.0, bool grayscale = false)
    {
        var center = MmToDip(t.CenterXMm, t.CenterYMm);
        bool pushed = false;
        if (opacity < 0.999) { dc.PushOpacity(opacity); pushed = true; }
        dc.PushTransform(new RotateTransform(t.RotationDegrees, center.X, center.Y));
        var r = new Rect(center.X - t.WidthMm / 2 * dip, center.Y - t.HeightMm / 2 * dip, t.WidthMm * dip, t.HeightMm * dip);
        var bmp = GetBitmap(t, grayscale);
        if (bmp != null)
        {
            dc.DrawImage(bmp, r);
        }
        else
        {
            dc.DrawRectangle(RoseSoftBrush, new Pen(RoseBrush, 1), r);
        }
        dc.Pop();
        if (pushed) dc.Pop();
    }

    private void DrawTicketSelection(DrawingContext dc, TicketItem t, double dip)
    {
        var corners = t.GetCorners();
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(MmToDip(corners[0]), false, true);
            for (int i = 1; i < corners.Length; i++) ctx.LineTo(MmToDip(corners[i]), true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(null, new Pen(AccentBrush, 1.7), geo);
        // 四角手柄
        foreach (var c in corners)
        {
            var p = MmToDip(c);
            dc.DrawRectangle(WhiteBrush, new Pen(AccentBrush, 1.6), new Rect(p.X - 4.5, p.Y - 4.5, 9, 9));
        }
        // 旋转手柄
        var handle = t.GetRotateHandleMm();
        var center = MmToDip(t.CenterXMm, t.CenterYMm);
        var hp = MmToDip(handle);
        dc.DrawLine(new Pen(AccentBrush, 1.3), center, hp);
        dc.DrawEllipse(WhiteBrush, new Pen(AccentBrush, 1.8), hp, 5.5, 5.5);
        dc.DrawEllipse(AccentBrush, null, hp, 1.6, 1.6);
    }

    private void DrawTextItem(DrawingContext dc, TextItem t, double dip, double ppd, double opacity = 1.0, Brush? colorOverride = null)
    {
        if (string.IsNullOrWhiteSpace(t.Text)) return;
        var layout = TextLayout.Measure(t);
        if (layout.Lines.Count == 0) return;
        var typeface = new Typeface(WpfFamily(t.FontFamily), FontStyles.Normal, t.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        var brush = colorOverride ?? GetBrush(t.ColorHex);
        double emDip = t.FontSizePt * 25.4 / 72.0 * dip;
        bool pushed = false;
        if (opacity < 0.999) { dc.PushOpacity(opacity); pushed = true; }
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            var line = layout.Lines[i];
            if (string.IsNullOrEmpty(line.Text)) continue;
            var ft = new FormattedText(line.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, emDip, brush, ppd);
            double x = PagePaddingDip + (t.XMm + line.XOffsetMm) * dip;
            double baseline = PagePaddingDip + (t.YMm + i * layout.LineHeightMm + layout.BaselineOffsetMm) * dip;
            dc.DrawText(ft, new Point(x, baseline - ft.Baseline));
        }
        if (pushed) dc.Pop();
    }

    private static FontFamily WpfFamily(string family) => family switch
    {
        // 与 PrinterService.WpfFamily 保持一致，避免最终预览与打印使用不同字体。
        "等线" => new FontFamily("DengXian"),
        "黑体" => new FontFamily("SimHei"),
        "楷体" => new FontFamily("KaiTi"),
        "仿宋" => new FontFamily("FangSong"),
        "Arial" => new FontFamily("Arial"),
        _ => new FontFamily("DengXian"),
    };

    private Brush GetBrush(string hex)
    {
        if (_brushCache.TryGetValue(hex, out var b)) return b;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var sb = new SolidColorBrush(color); sb.Freeze();
            _brushCache[hex] = sb;
            return sb;
        }
        catch
        {
            return Brushes.Black;
        }
    }

    // ---------- 位图缓存 ----------

    internal double ScreenPixelsPerMm => DipPerMm * VisualTreeHelper.GetDpi(this).PixelsPerDip;

    internal static PreviewKey GetPreviewKey(TicketItem t, bool grayscale, double pixelsPerMm)
    {
        // 分档复用缩略图，放大时逐级恢复细节。旋转和平移由 WPF 处理。
        double pixels = Math.Max(t.WidthMm, t.HeightMm) * pixelsPerMm;
        int size = pixels <= 1536 ? 1536 : pixels <= 3072 ? 3072 : int.MaxValue;
        return new PreviewKey(t.SourceId, t.CropX, t.CropY, t.CropW, t.CropH, grayscale, size);
    }

    internal static BitmapSource? CreateBitmap(TicketItem t, SourceStore store, PreviewKey key)
    {
        var bmp = TicketBitmap.Get(t, store, out bool dispose);
        if (bmp == null) return null;
        using var crop = dispose ? bmp : null;
        double scale = (double)key.Size / Math.Max(bmp.Width, bmp.Height);
        using var small = scale < 1 ? SkiaCompat.Resize(bmp,
            Math.Max(1, (int)Math.Round(bmp.Width * scale)),
            Math.Max(1, (int)Math.Round(bmp.Height * scale))) : null;
        using var gray = key.Gray ? TicketBitmap.ToGrayscale(small ?? bmp) : null;
        return Ui.FromSkBitmap(gray ?? small ?? bmp);
    }

    internal void CacheBitmap(PreviewKey key, BitmapSource image)
    {
        if (_bitmapCache.Count >= 4) _bitmapCache.RemoveAt(0);
        _bitmapCache.Add((key, image));
    }

    public BitmapSource? GetBitmap(TicketItem t, bool grayscale = false)
    {
        if (Store == null) return null;
        var key = GetPreviewKey(t, grayscale, ScreenPixelsPerMm);
        foreach (var entry in _bitmapCache)
            if (entry.Key == key) return entry.Image;
        try
        {
            var image = CreateBitmap(t, Store, key);
            if (image != null) CacheBitmap(key, image);
            return image;
        }
        catch { return null; }
    }

    public void InvalidateBitmaps()
    {
        _bitmapCache.RemoveAll(entry => entry.Key.Id != State?.Top.Ticket?.SourceId &&
            entry.Key.Id != State?.Bottom.Ticket?.SourceId);
    }
}