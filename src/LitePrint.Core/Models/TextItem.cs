namespace LitePrint.Core;

public enum TextAlign { Left, Center, Right }

/// <summary>固定于打印框的文字标注（P0 不跟随票据移动）。位置为文字块左上角（纸面 mm）。</summary>
public sealed class TextItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public double XMm { get; set; }
    public double YMm { get; set; }
    public string FontFamily { get; set; } = "等线";
    public double FontSizePt { get; set; } = 12.0;
    public string ColorHex { get; set; } = "#111827";
    public bool Bold { get; set; }
    public TextAlign Align { get; set; } = TextAlign.Left;

    public const double LineHeightFactor = 1.35;

    public TextItem Clone() => (TextItem)MemberwiseClone();
}
