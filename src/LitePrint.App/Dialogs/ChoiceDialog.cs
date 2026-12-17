using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LitePrint.App.Dialogs;

/// <summary>通用单选对话框：返回被点选的选项序号，取消或关闭返回 -1。</summary>
public sealed class ChoiceDialog : Window
{
    private int _result = -1;
    public int SelectedIndex => _result;

    public ChoiceDialog(Window owner, string title, string message, IReadOnlyList<(string Label, string? Description)> options, string cancelLabel = "取消")
    {
        Owner = owner;
        Title = title;
        SizeToContent = SizeToContent.Height;
        Width = 470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = Ui.Brush("BgBrush");
        Foreground = Ui.Brush("InkBrush");
        FontFamily = Ui.UiFont;
        FontSize = 13;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MaxHeight = Math.Max(220, SystemParameters.WorkArea.Height - 24);
        MaxWidth = Math.Max(300, SystemParameters.WorkArea.Width - 16);
        Loaded += (_, _) => Ui.ClampWindowToWorkArea(this);

        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        root.Children.Add(Ui.Heading(title));
        if (!string.IsNullOrEmpty(message))
        {
            var msg = Ui.Muted(message, 12.5);
            msg.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(msg);
        }

        for (int i = 0; i < options.Count; i++)
        {
            int idx = i;
            var opt = options[i];
            var btn = new Button
            {
                Margin = new Thickness(0, i == 0 ? 16 : 8, 0, 0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(14, 10, 14, 10),
                FontWeight = FontWeights.Normal,
            };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = opt.Label, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
            if (!string.IsNullOrEmpty(opt.Description))
            {
                sp.Children.Add(new TextBlock { Text = opt.Description, FontSize = 11.5, Foreground = Ui.Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            }
            btn.Content = sp;
            btn.Click += (_, _) => { _result = idx; DialogResult = true; Close(); };
            root.Children.Add(btn);
        }

        var cancel = new Button
        {
            Content = cancelLabel,
            IsCancel = true,
            Margin = new Thickness(0, 14, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(18, 6, 18, 5),
        };
        cancel.Click += (_, _) => { _result = -1; DialogResult = false; };
        root.Children.Add(cancel);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    public static int Ask(Window owner, string title, string message, params (string Label, string? Description)[] options)
    {
        var dlg = new ChoiceDialog(owner, title, message, options);
        dlg.ShowDialog();
        return dlg.SelectedIndex;
    }
}