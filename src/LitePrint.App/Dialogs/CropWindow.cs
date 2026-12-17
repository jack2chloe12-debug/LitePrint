using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LitePrint.App.Controls;
using LitePrint.Core;

namespace LitePrint.App.Dialogs;

/// <summary>手动裁剪：在原始整页上选择保留区域。只改变裁剪，不改变源文件。</summary>
public sealed class CropWindow : Window
{
    private readonly TicketItem _ticket;
    private readonly CropView _view;
    private readonly TextBlock _sizeText;
    private readonly TextBlock _qualityText;
    private readonly TextBlock _percentText;

    public Rect ResultCrop => _view.Crop;
    public bool Applied { get; private set; }

    public CropWindow(Window owner, TicketItem ticket, SourceStore store)
    {
        Owner = owner;
        _ticket = ticket;
        Title = "手动裁剪";
        Ui.StyleWindow(this, 920, 700);
        MinWidth = Math.Min(720, Math.Max(320, SystemParameters.WorkArea.Width - 16));
        MinHeight = Math.Min(520, Math.Max(240, SystemParameters.WorkArea.Height - 16));
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        head.Children.Add(Ui.Heading("手动裁剪 · " + ticket.DisplayName));
        head.Children.Add(Ui.Muted("拖动四角手柄调整保留范围，拖动内部移动。裁剪只影响本次排版，不改动源文件。"));
        Grid.SetRow(head, 0); Grid.SetColumnSpan(head, 2);
        root.Children.Add(head);

        _view = new CropView();
        var frame = new Border { Background = Brushes.White, BorderBrush = Ui.Brush("LineBrush"), BorderThickness = new Thickness(1, 1, 1, 3), CornerRadius = new CornerRadius(12), Padding = new Thickness(4) };
        frame.Child = _view;
        Grid.SetRow(frame, 1);
        root.Children.Add(frame);

        // 右侧信息面板
        var side = new Border { Background = Brushes.White, BorderBrush = Ui.Brush("LineBrush"), BorderThickness = new Thickness(1, 1, 1, 3), CornerRadius = new CornerRadius(12), Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(14, 12, 14, 12) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "保留范围", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("MutedBrush") });
        _percentText = new TextBlock { FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 0) };
        sp.Children.Add(_percentText);
        sp.Children.Add(new TextBlock { Text = "裁剪后的纸面尺寸", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("MutedBrush"), Margin = new Thickness(0, 16, 0, 0) });
        _sizeText = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(_sizeText);
        sp.Children.Add(new TextBlock { Text = "有效分辨率", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("MutedBrush"), Margin = new Thickness(0, 16, 0, 0) });
        _qualityText = new TextBlock { FontSize = 13, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(_qualityText);
        sp.Children.Add(new TextBlock { Text = "裁剪后保持纸面像素密度不变，保留区域在页面上的位置不动；可在主界面用“恢复原始内容”撤销裁剪。", FontSize = 11.5, Foreground = Ui.Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, LineHeight = 17, Margin = new Thickness(0, 16, 0, 0) });
        side.Child = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(side, 1); Grid.SetColumn(side, 1);
        root.Children.Add(side);

        // 底部按钮
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var reset = new Button { Content = "恢复完整内容", Padding = new Thickness(12, 5, 12, 4) };
        var cancel = new Button { Content = "取消", IsCancel = true, Padding = new Thickness(16, 5, 16, 4), Margin = new Thickness(8, 0, 0, 0) };
        var apply = new Button { Content = "应用裁剪", IsDefault = true, Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(16, 5, 16, 4), Margin = new Thickness(8, 0, 0, 0) };
        bottom.Children.Add(reset); bottom.Children.Add(cancel); bottom.Children.Add(apply);
        Grid.SetRow(bottom, 2); Grid.SetColumnSpan(bottom, 2);
        root.Children.Add(bottom);
        Content = root;

        _view.SetCropSilently(new Rect(ticket.CropX, ticket.CropY, ticket.CropW, ticket.CropH));
        _view.CropChanged += UpdateInfo;
        reset.Click += (_, _) => { _view.Crop = new Rect(0, 0, 1, 1); };
        cancel.Click += (_, _) => { Applied = false; DialogResult = false; };
        apply.Click += (_, _) => { Applied = true; DialogResult = true; };

        try
        {
            var src = store.Get(ticket.SourceId);
            _view.Source = Ui.FromSkBitmap(src);
        }
        catch
        {
            _view.Source = null;
        }
        UpdateInfo();
    }

    private void UpdateInfo()
    {
        var r = _view.Crop;
        _percentText.Text = (r.Width * 100).ToString("0.#") + "% × " + (r.Height * 100).ToString("0.#") + "%";
        double wmm = _ticket.WidthMm * r.Width / Math.Max(1e-9, _ticket.CropW);
        double hmm = _ticket.HeightMm * r.Height / Math.Max(1e-9, _ticket.CropH);
        _sizeText.Text = wmm.ToString("0.0") + " × " + hmm.ToString("0.0") + " mm";
        double dpi = wmm > 1e-9 ? _ticket.SourcePixelWidth * r.Width / (wmm / 25.4) : 0;
        _qualityText.Text = dpi.ToString("0") + " DPI";
        if (dpi > 0 && dpi < PrintCheckService.LowDpiThreshold)
        {
            _qualityText.Text += "（低于 " + PrintCheckService.LowDpiThreshold.ToString("0") + " DPI，打印可能不够清晰）";
            _qualityText.Foreground = Ui.Brush("AmberBrush");
        }
        else
        {
            _qualityText.Foreground = Ui.Brush("InkBrush");
        }
    }
}