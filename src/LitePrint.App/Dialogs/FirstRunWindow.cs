using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LitePrint.App.Dialogs;

/// <summary>首次使用提醒：进纸方向、打印面、半张纸再利用的适用条件。</summary>
public sealed class FirstRunWindow : Window
{
    public FirstRunWindow(Window owner)
    {
        Owner = owner;
        Title = "使用前请留意";
        Ui.StyleWindow(this, 620, 620);
        Height = double.NaN;
        SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 24);

        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 22) };
        root.Children.Add(Ui.Heading("使用前请留意"));
        var sub = Ui.Muted("轻印只在本机处理文件，不联网、不保存票据；以下三点决定打印结果是否正确。");
        sub.Margin = new Thickness(0, 6, 0, 0);
        root.Children.Add(sub);

        root.Children.Add(Card("1  进纸方向",
            "A4 纵向放入打印机，纸面顶部先进入打印机时，先印出上框内容。不同型号的进纸方向不同，请以打印机说明为准；第一次使用请先打印测试页核对方向与位置。"));
        root.Children.Add(Card("2  打印面与方向",
            "默认单面打印。需要双面时，请使用打印机说明支持的手动双面 / 可重复进纸方式，并按说明放回纸张；不确定时不要重复使用已打印过一面的纸，以免卡纸或墨迹污染。"));
        root.Children.Add(Card("3  半张纸再利用",
            "只在打印机支持“可重复进纸 / 手动双面”、纸张为完整 A4 且已按说明正确放回时，才使用“仅上框”或“仅下框”输出到用过的半张纸上。首次请用测试页确认方向，避免浪费纸张。"));

        var note = Ui.Muted("打印前若内容超出打印框或可打印区域，轻印会提示并由你确认是否裁剪，不会静默截断。", 11.5);
        note.Margin = new Thickness(2, 12, 0, 0);
        root.Children.Add(note);

        var ok = new Button { Content = "知道了", IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Padding = new Thickness(22, 7, 22, 6), Style = (Style)FindResource("PrimaryButton") };
        ok.Click += (_, _) => { DialogResult = true; };
        root.Children.Add(ok);
        // 低分辨率下允许纵向滚动，保证「知道了」始终可达。
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    private static Border Card(string title, string body)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = Ui.Brush("InkBrush") });
        var b = new TextBlock { Text = body, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 5, 0, 0), Foreground = Ui.Brush("InkBrush") };
        sp.Children.Add(b);
        return new Border
        {
            Background = Brushes.White,
            BorderBrush = Ui.Brush("LineBrush"),
            BorderThickness = new Thickness(1, 1, 1,2),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 11, 14, 12),
            Margin = new Thickness(0, 12, 0, 0),
            Child = sp,
        };
    }
}