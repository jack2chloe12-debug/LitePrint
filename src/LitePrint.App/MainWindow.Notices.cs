using System.Windows;
using System.Windows.Media;

namespace LitePrint.App;

// 0.2.1：打印提交结果顶部提醒。底部状态栏只留一句话，完整提醒移到工作区上方，常驻到用户点“知道了”或开始下一次打印。
public partial class MainWindow
{
    private void ShowTopNotice(string title, string detail, bool error)
    {
        if (TopNoticeBanner == null) return;
        var accent = (Brush)FindResource(error ? "RoseBrush" : "AccentBrush");
        TopNoticeBanner.Background = (Brush)FindResource(error ? "RoseSoftBrush" : "AccentSoftBrush");
        TopNoticeBanner.BorderBrush = accent;
        TopNoticeBadge.Background = accent;
        TopNoticeTitle.Foreground = accent;
        TopNoticeTitle.Text = title;
        TopNoticeDetail.Text = detail;
        TopNoticeBadgeText.Text = error ? "!" : "✓";
        TopNoticeBanner.Visibility = Visibility.Visible;
    }

    private void DismissTopNotice()
    {
        if (TopNoticeBanner == null || TopNoticeBanner.Visibility != Visibility.Visible) return;
        TopNoticeBanner.Visibility = Visibility.Collapsed;
    }
}
