namespace LitePrint.Core;

/// <summary>A4 纵向双联的纸面布局（毫米）。上下框由页边距、中间间距和可打印区域共同决定。</summary>
public sealed class PaperLayout
{
    public const double A4WidthMm = 210.0;
    public const double A4HeightMm = 297.0;
    public const double DefaultMarginMm = 8.0;
    public const double DefaultGapMm = 8.0;
    public const double MinMarginMm = 0.0;
    public const double MaxMarginMm = 30.0;
    public const double MinGapMm = 0.0;
    public const double MaxGapMm = 40.0;

    public double MarginLeftMm { get; set; } = DefaultMarginMm;
    public double MarginRightMm { get; set; } = DefaultMarginMm;
    public double MarginTopMm { get; set; } = DefaultMarginMm;
    public double MarginBottomMm { get; set; } = DefaultMarginMm;
    public double GapMm { get; set; } = DefaultGapMm;

    /// <summary>用户显式开启后才印出打印框边框。</summary>
    public bool ShowBorder { get; set; }
    /// <summary>用户显式开启后才印出中间裁切线。</summary>
    public bool ShowCutLine { get; set; }
    /// <summary>导入时是否自动保守去除白边。</summary>
    public bool AutoTrim { get; set; } = true;

    public double PaperWidthMm => A4WidthMm;
    public double PaperHeightMm => A4HeightMm;
    public MmRect FullPage => new(0, 0, A4WidthMm, A4HeightMm);

    /// <summary>由页边距和中间间距得到的框区域（未与打印机可打印区域求交）。</summary>
    public MmRect GetFrameBaseRect(int frame)
    {
        double width = Math.Max(0, A4WidthMm - MarginLeftMm - MarginRightMm);
        double height = Math.Max(0, (A4HeightMm - MarginTopMm - MarginBottomMm - GapMm) / 2.0);
        double y = frame == 0 ? MarginTopMm : MarginTopMm + height + GapMm;
        return new MmRect(MarginLeftMm, y, width, height);
    }

    /// <summary>框的实际可用区：框区域与打印机可打印区域的交集。printableArea 为 null 时视为整页可打印。</summary>
    public MmRect GetUsableRect(int frame, MmRect? printableArea)
    {
        var rect = GetFrameBaseRect(frame);
        if (printableArea is { } p)
        {
            rect = rect.Intersect(p);
            if (rect.Width < 0.01 || rect.Height < 0.01) return new MmRect(rect.X, rect.Y, 0, 0);
        }
        return rect;
    }

    public bool IsGeometryValid => GetFrameBaseRect(0).Width >= 20 && GetFrameBaseRect(0).Height >= 20;

    public void ResetDefaults()
    {
        MarginLeftMm = DefaultMarginMm;
        MarginRightMm = DefaultMarginMm;
        MarginTopMm = DefaultMarginMm;
        MarginBottomMm = DefaultMarginMm;
        GapMm = DefaultGapMm;
    }

    public PaperLayout Clone() => (PaperLayout)MemberwiseClone();
}
