using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LitePrint.Core;

namespace LitePrint.App.Dialogs;

/// <summary>多页 PDF 的选页对话框：逐页预览后选择其中一页。</summary>
public sealed class PdfPagePickerWindow : Window
{
    private readonly byte[] _bytes;
    private readonly int _pageCount;
    private readonly Button _ok;
    private readonly Image _image;
    private readonly TextBlock _pageLabel;
    private readonly Button _prev;
    private readonly Button _next;
    private int _page = 1;

    public int SelectedPage => _page;

    public PdfPagePickerWindow(Window owner, byte[] bytes, string fileName, int pageCount)
    {
        Owner = owner;
        _bytes = bytes;
        _pageCount = pageCount;
        Title = "选择 PDF 页面";
        Ui.StyleWindow(this, 720, 760);
        MinHeight = Math.Min(480, Math.Max(240, SystemParameters.WorkArea.Height - 16));
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var root = new DockPanel { Margin = new Thickness(20, 16, 20, 16) };
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        head.Children.Add(Ui.Heading("这份 PDF 有多页，请选择要打印的一页"));
        head.Children.Add(Ui.Muted(fileName + " · 共 " + pageCount + " 页"));
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        _prev = new Button { Content = "‹ 上一页", Padding = new Thickness(12, 5, 12, 4) };
        _next = new Button { Content = "下一页 ›", Padding = new Thickness(12, 5, 12, 4), Margin = new Thickness(6, 0, 0, 0) };
        _pageLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, Margin = new Thickness(14, 0, 14, 0) };
        var cancel = new Button { Content = "取消", IsCancel = true, Padding = new Thickness(16, 5, 16, 4) };
        _ok = new Button { Content = "使用此页", IsDefault = true, Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(16, 5, 16, 4), Margin = new Thickness(16, 0, 0, 0) };
        bottom.Children.Add(_prev); bottom.Children.Add(_pageLabel); bottom.Children.Add(_next); bottom.Children.Add(cancel); bottom.Children.Add(_ok);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        var border = new Border { Background = Brushes.White, BorderBrush = Ui.Brush("LineBrush"), BorderThickness = new Thickness(1, 1, 1, 3), CornerRadius = new CornerRadius(12), Padding = new Thickness(10) };
        var grid = new Grid();
        _image = new Image { Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        grid.Children.Add(_image);
        border.Child = grid;
        root.Children.Add(border);
        Content = root;

        _prev.Click += (_, _) => { if (_page > 1) { _page--; ShowPage(); } };
        _next.Click += (_, _) => { if (_page < _pageCount) { _page++; ShowPage(); } };
        cancel.Click += (_, _) => { DialogResult = false; };
        _ok.Click += (_, _) => { DialogResult = true; };
        PreviewKeyDown += (_, e) =>
        {
            if (!_ok.IsEnabled) return;
            if (e.Key == Key.Left && _page > 1) { _page--; ShowPage(); e.Handled = true; }
            else if (e.Key == Key.Right && _page < _pageCount) { _page++; ShowPage(); e.Handled = true; }
        };
        Loaded += (_, _) => ShowPage();
    }

    private async void ShowPage()
    {
        string label = $"第 {_page} / {_pageCount} 页";
        _pageLabel.Text = label + " · 正在加载…";
        _image.Source = null;
        _prev.IsEnabled = _next.IsEnabled = _ok.IsEnabled = false;
        int index = _page - 1;
        try
        {
            var preview = await Task.Run(() =>
            {
                using var page = PdfRenderer.RenderPage(_bytes, index, 110);
                var source = Ui.FromSkBitmap(page.Bitmap) ?? throw new ImportException("无法显示位图");
                return (source, page.WidthMm, page.HeightMm);
            });
            _image.Source = preview.source;
            _pageLabel.Text = $"{label} · {preview.WidthMm:0.#} × {preview.HeightMm:0.#} mm";
        }
        catch (Exception ex)
        {
            _pageLabel.Text = label + " · 渲染失败：" + ex.Message;
        }
        finally
        {
            _prev.IsEnabled = _page > 1;
            _next.IsEnabled = _page < _pageCount;
            _ok.IsEnabled = true;
        }
    }
}