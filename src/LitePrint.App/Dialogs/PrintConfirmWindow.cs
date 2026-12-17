using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LitePrint.App.Dialogs;

/// <summary>
/// 0.2.1：提交打印前的最终轻量确认。即使关闭/记住了检查提醒或处于最终预览，也必须在这里点“确认打印”才会提交任务。
/// 默认按钮是“取消”（Enter / Esc 都取消），避免顺手按回车误打印。
/// </summary>
public sealed class PrintConfirmWindow : Window
{
    public bool Confirmed { get; private set; }

    public PrintConfirmWindow(Window owner, string printer, int copies, string rangeText, string colorText, bool finalPreview, bool clipOverflow)
    {
        Owner = owner;
        Title = "确认提交打印";
        SizeToContent = SizeToContent.Height;
        Width = 540;
        MaxWidth = Math.Max(320, SystemParameters.WorkArea.Width - 16);
        MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 24);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = Ui.Brush("BgBrush");
        Foreground = Ui.Brush("InkBrush");
        FontFamily = Ui.UiFont;
        FontSize = 13;
        Loaded += (_, _) => Ui.ClampWindowToWorkArea(this);

        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        root.Children.Add(Ui.Heading("要现在提交打印吗？"));
        var sub = Ui.Muted("点击「确认打印」后才会把任务发送到打印机；当前还没有提交打印。", 12.5);
        sub.Margin = new Thickness(0, 6, 0, 0);
        root.Children.Add(sub);

        var card = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        AddRow(card, "打印机", printer);
        AddRow(card, "份数", copies + " 份");
        AddRow(card, "范围", rangeText);
        AddRow(card, "颜色", colorText);
        if (clipOverflow) AddRow(card, "越界处理", "将按打印框 / 可打印区域裁剪超出部分");
        if (finalPreview) AddRow(card, "输出效果", "最终预览（所见即所印）");
        root.Children.Add(new Border
        {
            Background = Brushes.White,
            BorderBrush = Ui.Brush("LineBrush"),
            BorderThickness = new Thickness(1, 1, 1, 2),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10, 14, 10),
            Child = card,
        });

        var warn = new Border
        {
            Background = Ui.Brush("AmberSoftBrush"),
            BorderBrush = Ui.Brush("AmberBrush"),
            BorderThickness = new Thickness(1, 1, 1, 2),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 12, 0, 0),
        };
        warn.Child = new TextBlock
        {
            Text = "提交后打印机将实际出纸。提交成功只表示任务已进入打印队列，不代表已经印完；如不确定打印机、份数、范围或颜色，请点「取消」。",
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19,
            Foreground = Ui.Brush("AmberBrush"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
        };
        root.Children.Add(warn);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        // 安全默认：Enter / Esc 均走取消，必须显式点击或 Tab 到“确认打印”再按空格才会提交。
        var cancel = new Button
        {
            Content = "取消",
            Padding = new Thickness(18, 7, 18, 6),
            IsCancel = true,
            IsDefault = true,
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "不提交打印（Esc / Enter 也取消）",
        };
        cancel.Click += (_, _) => { Confirmed = false; DialogResult = false; };
        var confirm = new Button
        {
            Content = "确认打印",
            Style = (Style)FindResource("PrimaryButton"),
            Padding = new Thickness(20, 7, 20, 6),
            IsDefault = false,
            ToolTip = "点击后才提交打印任务",
        };
        confirm.Click += (_, _) => { Confirmed = true; DialogResult = true; };
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        root.Children.Add(buttons);

        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    private static void AddRow(Panel panel, string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = new TextBlock { Text = label, FontSize = 12, Foreground = Ui.Brush("MutedBrush") };
        var v = new TextBlock { Text = value, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("InkBrush"), TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(v, 1);
        grid.Children.Add(l);
        grid.Children.Add(v);
        panel.Children.Add(grid);
    }
}
