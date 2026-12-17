using System.Windows;
using System.Windows.Threading;

namespace LitePrint.App;

public partial class App : Application
{
    public App()
    {
        // 本机部分显卡/远程桌面驱动下 WPF 硬件渲染不出图，强制软件渲染保证预览可见。
        // shortcut: 全程软件渲染（CPU 合成预览，超大图交互可能比硬件渲染慢）；升级条件：能可靠探测硬件渲染可用性后改为自动选择。
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show("操作没有完成：" + e.Exception.Message + "\n\n当前排版仍在，可重试或撤销上一步。",
            "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
