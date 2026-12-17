using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LitePrint.App.Controls;

/// <summary>裁剪预览控件：在原始整页上拖出保留区域（归一化矩形 0..1）。只负责交互与绘制。</summary>
public sealed class CropView : FrameworkElement
{
    private const double Pad = 14;
    private const double HandleHalf = 5;
    private const double HitRadius = 13;

    private enum DragKind { None, Move, TL, TR, BR, BL }

    private BitmapSource? _source;
    private Rect _crop = new(0, 0, 1, 1);
    private Rect _imageRect;
    private DragKind _drag = DragKind.None;
    private Point _startPoint;
    private Rect _startCrop;
    private readonly Dictionary<string, Brush> _brushCache = new();

    public event Action? CropChanged;

    public CropView()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        MinHeight = 240;
    }

    public BitmapSource? Source
    {
        get => _source;
        set { _source = value; InvalidateVisual(); }
    }

    public Rect Crop
    {
        get => _crop;
        set
        {
            var r = ClampRect(value);
            if (r == _crop) return;
            _crop = r;
            InvalidateVisual();
            CropChanged?.Invoke();
        }
    }

    public void SetCropSilently(Rect r)
    {
        _crop = ClampRect(r);
        InvalidateVisual();
    }

    private static Rect ClampRect(Rect r)
    {
        double x = Math.Clamp(r.X, 0, 1), y = Math.Clamp(r.Y, 0, 1);
        double w = Math.Clamp(r.Width, 0.02, 1 - x), h = Math.Clamp(r.Height, 0.02, 1 - y);
        if (w <= 0) { w = 0.02; x = 0; }
        if (h <= 0) { h = 0.02; y = 0; }
        return new Rect(x, y, w, h);
    }

    private Brush B(string key)
    {
        if (!_brushCache.TryGetValue(key, out var b))
        {
            b = (Brush)Application.Current.FindResource(key);
            _brushCache[key] = b;
        }
        return b;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        return new Size(Math.Max(200, double.IsInfinity(availableSize.Width) ? 520 : availableSize.Width),
                        Math.Max(240, double.IsInfinity(availableSize.Height) ? 480 : availableSize.Height));
    }

    private void ComputeImageRect()
    {
        _imageRect = Rect.Empty;
        if (_source == null || ActualWidth <= 2 * Pad || ActualHeight <= 2 * Pad) return;
        double sw = _source.PixelWidth, sh = _source.PixelHeight;
        if (sw <= 0 || sh <= 0) return;
        double availW = ActualWidth - 2 * Pad, availH = ActualHeight - 2 * Pad;
        double k = Math.Min(availW / sw, availH / sh);
        double w = sw * k, h = sh * k;
        _imageRect = new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
    }

    private Rect CropPx => new(_imageRect.X + _crop.X * _imageRect.Width, _imageRect.Y + _crop.Y * _imageRect.Height, _crop.Width * _imageRect.Width, _crop.Height * _imageRect.Height);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(232, 238, 246)), null, new Rect(0, 0, ActualWidth, ActualHeight), 10, 10);
        ComputeImageRect();
        if (_source == null || _imageRect.IsEmpty)
        {
            var ft = new FormattedText("正在准备预览…", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 13, B("MutedBrush"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(ft, new Point((ActualWidth - ft.Width) / 2, (ActualHeight - ft.Height) / 2));
            return;
        }
        // 阴影 + 图片
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(203, 216, 232)), null, new Rect(_imageRect.X + 4, _imageRect.Y + 5, _imageRect.Width, _imageRect.Height));
        dc.DrawImage(_source, _imageRect);
        var c = CropPx;
        var dim = new SolidColorBrush(Color.FromArgb(125, 15, 23, 42));
        // 四块暗化区
        dc.DrawRectangle(dim, null, new Rect(_imageRect.X, _imageRect.Y, _imageRect.Width, c.Y - _imageRect.Y));
        dc.DrawRectangle(dim, null, new Rect(_imageRect.X, c.Bottom, _imageRect.Width, _imageRect.Bottom - c.Bottom));
        dc.DrawRectangle(dim, null, new Rect(_imageRect.X, c.Y, c.X - _imageRect.X, c.Height));
        dc.DrawRectangle(dim, null, new Rect(c.Right, c.Y, _imageRect.Right - c.Right, c.Height));
        // 三分线
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), 1);
        for (int i = 1; i <= 2; i++)
        {
            double gx = c.X + c.Width * i / 3.0, gy = c.Y + c.Height * i / 3.0;
            dc.DrawLine(gridPen, new Point(gx, c.Y), new Point(gx, c.Bottom));
            dc.DrawLine(gridPen, new Point(c.X, gy), new Point(c.Right, gy));
        }
        // 裁剪框
        dc.DrawRectangle(null, new Pen(B("AccentBrush"), 2), c);
        // 四角手柄
        foreach (var p in new[] { c.TopLeft, c.TopRight, c.BottomRight, c.BottomLeft })
        {
            dc.DrawRoundedRectangle(Brushes.White, new Pen(B("AccentBrush"), 1.8), new Rect(p.X - HandleHalf, p.Y - HandleHalf, HandleHalf * 2, HandleHalf * 2), 2, 2);
        }
        // 外部轮廓（若裁剪不是整页，提示原图边界）
        dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(90, 100, 116, 139)), 1), _imageRect);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        ComputeImageRect();
        if (_imageRect.IsEmpty) return;
        var p = e.GetPosition(this);
        var c = CropPx;
        _startPoint = p;
        _startCrop = _crop;
        if (Near(p, c.TopLeft)) _drag = DragKind.TL;
        else if (Near(p, c.TopRight)) _drag = DragKind.TR;
        else if (Near(p, c.BottomRight)) _drag = DragKind.BR;
        else if (Near(p, c.BottomLeft)) _drag = DragKind.BL;
        else if (c.Contains(p)) _drag = DragKind.Move;
        else _drag = DragKind.None;
        if (_drag != DragKind.None)
        {
            CaptureMouse();
            e.Handled = true;
        }
    }

    private static bool Near(Point a, Point b) => Math.Abs(a.X - b.X) <= HitRadius && Math.Abs(a.Y - b.Y) <= HitRadius;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_imageRect.IsEmpty) return;
        var p = e.GetPosition(this);
        if (_drag == DragKind.None || !IsMouseCaptured)
        {
            // 光标反馈
            var c = CropPx;
            Cursor = Near(p, c.TopLeft) || Near(p, c.BottomRight) ? Cursors.SizeNWSE
                : Near(p, c.TopRight) || Near(p, c.BottomLeft) ? Cursors.SizeNESW
                : c.Contains(p) ? Cursors.SizeAll : Cursors.Arrow;
            return;
        }
        double dx = (p.X - _startPoint.X) / _imageRect.Width;
        double dy = (p.Y - _startPoint.Y) / _imageRect.Height;
        var s = _startCrop;
        Rect n;
        switch (_drag)
        {
            case DragKind.Move:
                double nx = Math.Clamp(s.X + dx, 0, 1 - s.Width);
                double ny = Math.Clamp(s.Y + dy, 0, 1 - s.Height);
                n = new Rect(nx, ny, s.Width, s.Height);
                break;
            case DragKind.TL:
                n = FromEdges(s.X + dx, s.Y + dy, s.Right, s.Bottom);
                break;
            case DragKind.TR:
                n = FromEdges(s.X, s.Y + dy, s.Right + dx, s.Bottom);
                break;
            case DragKind.BR:
                n = FromEdges(s.X, s.Y, s.Right + dx, s.Bottom + dy);
                break;
            case DragKind.BL:
                n = FromEdges(s.X + dx, s.Y, s.Right, s.Bottom + dy);
                break;
            default:
                return;
        }
        n = ClampRect(n);
        if (n != _crop)
        {
            _crop = n;
            InvalidateVisual();
            CropChanged?.Invoke();
        }
    }

    private static Rect FromEdges(double x1, double y1, double x2, double y2)
    {
        const double min = 0.02;
        x1 = Math.Clamp(x1, 0, 1); x2 = Math.Clamp(x2, 0, 1);
        y1 = Math.Clamp(y1, 0, 1); y2 = Math.Clamp(y2, 0, 1);
        if (x2 < x1) (x1, x2) = (x2, x1);
        if (y2 < y1) (y1, y2) = (y2, y1);
        if (x2 - x1 < min) { if (x2 + (min - (x2 - x1)) <= 1) x2 = x1 + min; else x1 = Math.Max(0, x2 - min); }
        if (y2 - y1 < min) { if (y2 + (min - (y2 - y1)) <= 1) y2 = y1 + min; else y1 = Math.Max(0, y2 - min); }
        return new Rect(x1, y1, Math.Max(min, x2 - x1), Math.Max(min, y2 - y1));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_drag != DragKind.None)
        {
            _drag = DragKind.None;
            if (IsMouseCaptured) ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = DragKind.None;
    }
}
