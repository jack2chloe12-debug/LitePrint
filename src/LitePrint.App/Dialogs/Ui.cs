using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace LitePrint.App.Dialogs;

/// <summary>对话框共用的小工具：资源查找、Skia 位图转 WPF 位图、统一窗口外观。</summary>
public static class Ui
{
    public static readonly FontFamily UiFont = new("Segoe UI, Microsoft YaHei UI");

    public static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);

    public static void StyleWindow(Window w, double width, double height)
    {
        // 小屏适配：初始尺寸不超过工作区，加载后再按工作区夹紧尺寸与位置，避免对话框溢出屏幕。
        var wa = SystemParameters.WorkArea;
        w.Width = Math.Min(width, Math.Max(320, wa.Width - 24));
        w.Height = Math.Min(height, Math.Max(240, wa.Height - 24));
        w.Background = Brush("BgBrush");
        w.Foreground = Brush("InkBrush");
        w.FontFamily = UiFont;
        w.FontSize = 13;
        w.ResizeMode = ResizeMode.NoResize;
        w.ShowInTaskbar = false;
        w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        w.SnapsToDevicePixels = true;
        w.Loaded += (_, _) => ClampWindowToWorkArea(w);
        w.ContentRendered += (_, _) => ClampWindowToWorkArea(w);
    }

    /// <summary>把对话框夹紧到主屏工作区：最小尺寸不高于工作区，窗口位置不越出上下左右边缘。</summary>
    public static void ClampWindowToWorkArea(Window w)
    {
        var wa = SystemParameters.WorkArea;
        double availW = Math.Max(300, wa.Width - 8), availH = Math.Max(220, wa.Height - 8);
        if (w.MinWidth > availW) w.MinWidth = availW;
        if (w.MinHeight > availH) w.MinHeight = availH;
        if (double.IsNaN(w.MaxWidth) || w.MaxWidth > availW) w.MaxWidth = availW;
        if (double.IsNaN(w.MaxHeight) || w.MaxHeight > availH) w.MaxHeight = availH;
        if (!double.IsNaN(w.Width) && w.Width > availW) w.Width = availW;
        if (!double.IsNaN(w.Height) && w.Height > availH) w.Height = availH;
        if (!w.IsLoaded) return;
        double ww = double.IsNaN(w.Width) ? w.ActualWidth : w.Width;
        double wh = double.IsNaN(w.Height) ? w.ActualHeight : w.Height;
        if (ww <= 0 || wh <= 0) return;
        if (w.Left < wa.Left) w.Left = wa.Left;
        if (w.Top < wa.Top) w.Top = wa.Top;
        if (w.Left + ww > wa.Right) w.Left = Math.Max(wa.Left, wa.Right - ww);
        if (w.Top + wh > wa.Bottom) w.Top = Math.Max(wa.Top, wa.Bottom - wh);
    }

    public static BitmapSource? FromSkBitmap(SKBitmap? bmp)
    {
        if (bmp == null) return null;
        try
        {
            using var converted = bmp.ColorType == SKColorType.Bgra8888 ? null : bmp.Copy(SKColorType.Bgra8888);
            bmp = converted ?? bmp;
            if (bmp.ColorType != SKColorType.Bgra8888) return null;
            var format = bmp.AlphaType switch
            {
                SKAlphaType.Opaque => PixelFormats.Bgr32,
                SKAlphaType.Unpremul => PixelFormats.Bgra32,
                _ => PixelFormats.Pbgra32
            };
            var source = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, format, null,
                bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
            GC.KeepAlive(bmp);
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }

    public static TextBlock Heading(string text) => new()
    {
        Text = text,
        FontSize = 18,
        FontWeight = FontWeights.Bold,
        Foreground = Brush("InkBrush"),
        TextWrapping = TextWrapping.Wrap,
    };

    public static TextBlock Muted(string text, double size = 12) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = Brush("MutedBrush"),
        TextWrapping = TextWrapping.Wrap,
        LineHeight = size * 1.55,
    };
}