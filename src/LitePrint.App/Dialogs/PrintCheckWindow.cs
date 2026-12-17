using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LitePrint.Core;

namespace LitePrint.App.Dialogs;

public enum CheckAction { Print, Export, View }

/// <summary>打印 / 导出前的检查对话框：列出问题；有越界时必须勾选确认裁剪才能继续；可勾选记住选择，以后不再弹出此检查。</summary>
public sealed class PrintCheckWindow : Window
{
    private readonly CheckBox? _clipCheck;
    private readonly CheckBox? _rememberCheck;
    private readonly Button _continueBtn;
    private readonly PrintCheckReport _report;
    private readonly CheckAction _action;
    private readonly bool _allowContinue;

    public bool ConfirmedClip => _clipCheck?.IsChecked == true;
    public bool RememberChoice => _rememberCheck?.IsChecked == true;
    public bool Aborted { get; private set; } = true;

    public PrintCheckWindow(Window owner, string title, string subtitle, PrintCheckReport report, CheckAction action, bool allowContinue = true)
    {
        Owner = owner;
        Title = title;
        _report = report;
        _action = action;
        _allowContinue = allowContinue && report.CanProceed;
        Ui.StyleWindow(this, 600, 560);
        double waH = SystemParameters.WorkArea.Height;
        MaxHeight = Math.Max(300, Math.Min(760, waH - 24));
        MinHeight = Math.Min(360, MaxHeight);

        var grid = new Grid { Margin = new Thickness(22, 18, 22, 18) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new StackPanel();
        head.Children.Add(Ui.Heading(title));
        var sub = Ui.Muted(subtitle, 12);
        sub.Margin = new Thickness(0, 5, 0, 0);
        head.Children.Add(sub);
        Grid.SetRow(head, 0);
        grid.Children.Add(head);

        var list = new StackPanel { Margin = new Thickness(0, 12, 0, 8) };
        foreach (var issue in report.Issues)
        {
            list.Children.Add(IssueRow(issue));
        }
        if (report.Issues.Count == 0)
        {
            list.Children.Add(Ui.Muted("没有发现问题，可以继续。"));
        }
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 6, 0) };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);

        var footer = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (report.HasOverflow && action != CheckAction.View && report.CanProceed)
        {
            _clipCheck = new CheckBox
            {
                Content = action == CheckAction.Print
                    ? "我已知悉：继续将按打印框 / 可打印区域裁剪超出部分，框外内容不会印出。"
                    : "我已知悉：继续导出将按打印框裁剪超出部分，框外内容不会出现在 PDF 中。"
            };
            _clipCheck.Checked += (_, _) => UpdateContinue();
            _clipCheck.Unchecked += (_, _) => UpdateContinue();
            _clipCheck.Margin = new Thickness(0, 0, 0, 6);
            footer.Children.Add(_clipCheck);
        }
        if (action != CheckAction.View && _allowContinue)
        {
            _rememberCheck = new CheckBox
            {
                Content = "记住我的选择：以后不再弹出此检查（打印仍会确认）",
                ToolTip = "勾选并确认后，提醒类检查不再弹出，越界自动按打印框 / 可打印区域裁剪；无法输出的问题仍会提示。打印任务提交前始终会再确认一次。可在主窗口「⚙ 版式」重新开启检查提醒。",
                Margin = new Thickness(0, 0, 0, 10)
            };
            footer.Children.Add(_rememberCheck);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _continueBtn = new Button
        {
            Content = action switch { CheckAction.Print => "确认打印", CheckAction.Export => "继续导出", _ => "关闭" },
            Padding = new Thickness(18, 7, 18, 6),
        };
        if (action == CheckAction.Print) _continueBtn.Style = (Style)FindResource("PrimaryButton");
        else if (action == CheckAction.Export) _continueBtn.Style = (Style)FindResource("BlueButton");
        _continueBtn.IsEnabled = _allowContinue && (!report.HasOverflow || action == CheckAction.View);
        _continueBtn.Click += (_, _) => { Aborted = false; DialogResult = true; };
        var cancel = new Button { Content = action == CheckAction.View ? "关闭" : "取消", IsCancel = true, Padding = new Thickness(18, 7, 18, 6), Margin = new Thickness(8, 0, 0, 0) };
        cancel.Click += (_, _) => { Aborted = true; DialogResult = false; };
        if (action == CheckAction.View) { _continueBtn.Visibility = Visibility.Collapsed; cancel.IsDefault = true; }
        else buttons.Children.Add(cancel);
        buttons.Children.Add(_continueBtn);
        footer.Children.Add(buttons);
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);
        Content = grid;
    }

    private void UpdateContinue()
    {
        if (_clipCheck == null) return;
        _continueBtn.IsEnabled = _allowContinue && _clipCheck.IsChecked == true;
    }

    private static Border IssueRow(PrintCheckIssue issue)
    {
        (string label, Brush fg, Brush bg, Brush bar) = issue.Severity switch
        {
            CheckSeverity.Blocking => ("需处理", Ui.Brush("RoseBrush"), Ui.Brush("RoseSoftBrush"), Ui.Brush("RoseBrush")),
            CheckSeverity.Warning => ("提醒", Ui.Brush("AmberBrush"), Ui.Brush("AmberSoftBrush"), Ui.Brush("AmberBrush")),
            _ => ("说明", Ui.Brush("BlueDarkBrush"), Ui.Brush("BlueSoftBrush"), Ui.Brush("BlueBrush")),
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new Border { Background = bar, CornerRadius = new CornerRadius(2) });
        var sp = new StackPanel { Margin = new Thickness(10, 8, 10, 8) };
        sp.Children.Add(new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = fg });
        var msg = new TextBlock { Text = issue.Message, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 19, Margin = new Thickness(0, 2, 0, 0), Foreground = Ui.Brush("InkBrush") };
        sp.Children.Add(msg);
        var body = new Border { Background = bg, CornerRadius = new CornerRadius(8), Child = sp };
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);
        return new Border { Margin = new Thickness(0, 0, 0, 7), Child = grid };
    }
}