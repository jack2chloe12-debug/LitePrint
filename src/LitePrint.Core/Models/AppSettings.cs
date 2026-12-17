namespace LitePrint.Core;

/// <summary>
/// 只保存用户偏好：上次打印机、边距/间距、文字样式、窗口位置大小。
/// 严禁加入票据路径、票据内容、备注文本、打印历史。
/// </summary>
public sealed class AppSettings
{
    public string? LastPrinter { get; set; }
    public double MarginLeftMm { get; set; } = PaperLayout.DefaultMarginMm;
    public double MarginRightMm { get; set; } = PaperLayout.DefaultMarginMm;
    public double MarginTopMm { get; set; } = PaperLayout.DefaultMarginMm;
    public double MarginBottomMm { get; set; } = PaperLayout.DefaultMarginMm;
    public double GapMm { get; set; } = PaperLayout.DefaultGapMm;
    public bool AutoTrim { get; set; } = true;
    /// <summary>打印/导出前是否弹出检查提醒；false 表示已记住选择，越界内容直接按框/可打印区域裁剪。</summary>
    public bool ShowOutputCheckPrompt { get; set; } = true;
    public bool ShowBorder { get; set; }
    public bool ShowCutLine { get; set; }
    public string TextFontFamily { get; set; } = "等线";
    public double TextFontSizePt { get; set; } = 12.0;
    public string TextColorHex { get; set; } = "#111827";
    public bool TextBold { get; set; }
    public int TextAlign { get; set; }
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }
    public bool FirstRunCompleted { get; set; }
    public string LayoutMode { get; set; } = "A4-Portrait-Dual";
    public string PaperOrientation { get; set; } = "Portrait";

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    public void ApplyToLayout(PaperLayout layout)
    {
        layout.MarginLeftMm = Math.Clamp(MarginLeftMm, PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        layout.MarginRightMm = Math.Clamp(MarginRightMm, PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        layout.MarginTopMm = Math.Clamp(MarginTopMm, PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        layout.MarginBottomMm = Math.Clamp(MarginBottomMm, PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        layout.GapMm = Math.Clamp(GapMm, PaperLayout.MinGapMm, PaperLayout.MaxGapMm);
        layout.AutoTrim = AutoTrim;
        layout.ShowBorder = ShowBorder;
        layout.ShowCutLine = ShowCutLine;
    }

    public void CaptureFromLayout(PaperLayout layout)
    {
        MarginLeftMm = layout.MarginLeftMm;
        MarginRightMm = layout.MarginRightMm;
        MarginTopMm = layout.MarginTopMm;
        MarginBottomMm = layout.MarginBottomMm;
        GapMm = layout.GapMm;
        AutoTrim = layout.AutoTrim;
        ShowBorder = layout.ShowBorder;
        ShowCutLine = layout.ShowCutLine;
    }
}
