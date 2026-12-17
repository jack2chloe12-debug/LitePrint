using SkiaSharp;

namespace LitePrint.Core;

public sealed class TextLineLayout
{
    public string Text { get; init; } = "";
    public double WidthMm { get; init; }
    public double XOffsetMm { get; init; }
}

public sealed class TextBlockLayout
{
    public List<TextLineLayout> Lines { get; init; } = new();
    public double WidthMm { get; init; }
    public double HeightMm { get; init; }
    public double LineHeightMm { get; init; }
    public double FontSizeMm { get; init; }
    public double BaselineOffsetMm { get; init; }
    public double AscentMm { get; init; }
    public MmRect BoundsMm { get; init; }
}

/// <summary>文字块排版与测量（SkiaSharp），预览、命中测试和越界检查共用。</summary>
public static class TextLayout
{
    public const double LineHeightFactor = 1.35;

    private static readonly object CacheLock = new();
    private static readonly Dictionary<(string, bool, double, string), double> WidthCache = new();
    private static readonly Dictionary<(string, bool), SKTypeface> TypefaceCache = new();

    public static SKTypeface GetTypeface(string? family, bool bold)
    {
        var choice = FontCatalog.Resolve(family);
        var key = (choice.Family, bold);
        lock (CacheLock)
        {
            if (TypefaceCache.TryGetValue(key, out var tf)) return tf;
            var path = FontCatalog.GetFontFile(choice.Family, bold);
            var loaded = SKTypeface.FromFile(path) ?? SKTypeface.Default;
            TypefaceCache[key] = loaded;
            return loaded;
        }
    }

    /// <summary>测量单行文本宽度（mm）。字号按 em 毫米传入，返回即毫米。</summary>
    public static double MeasureLine(string line, string? family, bool bold, double fontSizePt)
    {
        if (string.IsNullOrEmpty(line)) return 0;
        var key = (FontCatalog.Resolve(family).Family, bold, Math.Round(fontSizePt, 3), line);
        lock (CacheLock)
        {
            if (WidthCache.TryGetValue(key, out var w)) return w;
        }
        double emMm = fontSizePt * 25.4 / 72.0;
        using var font = new SKFont(GetTypeface(family, bold), (float)emMm);
        font.Edging = SKFontEdging.Antialias;
        float widthPx = SkiaCompat.MeasureText(font, line);
        double widthMm = widthPx;
        lock (CacheLock)
        {
            if (WidthCache.Count > 4000) WidthCache.Clear();
            WidthCache[key] = widthMm;
        }
        return widthMm;
    }

    public static string[] SplitLines(string? text)
    {
        if (string.IsNullOrEmpty(text)) return Array.Empty<string>();
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
    }

    public static TextBlockLayout Measure(TextItem item)
    {
        var rawLines = SplitLines(item.Text);
        double emMm = item.FontSizePt * 25.4 / 72.0;
        double lineHeight = emMm * LineHeightFactor;
        var (asc, desc) = FontCatalog.GetVerticalMetrics(item.FontFamily, item.Bold);
        // 行盒内垂直居中字形：(行高 - (ascent+descent)) / 2 + ascent
        double ascentMm = asc * emMm;
        double descentMm = desc * emMm;
        double baselineOffset = Math.Max(ascentMm, (lineHeight - (ascentMm + descentMm)) / 2 + ascentMm);

        var lines = new List<TextLineLayout>(rawLines.Length);
        double maxWidth = 0;
        foreach (var line in rawLines)
        {
            double w = MeasureLine(line, item.FontFamily, item.Bold, item.FontSizePt);
            lines.Add(new TextLineLayout { Text = line, WidthMm = w });
            if (w > maxWidth) maxWidth = w;
        }
        var finalLines = new List<TextLineLayout>(lines.Count);
        foreach (var l in lines)
        {
            double off = item.Align switch
            {
                TextAlign.Center => (maxWidth - l.WidthMm) / 2,
                TextAlign.Right => maxWidth - l.WidthMm,
                _ => 0
            };
            finalLines.Add(new TextLineLayout { Text = l.Text, WidthMm = l.WidthMm, XOffsetMm = off });
        }
        double height = Math.Max(1, rawLines.Length) * lineHeight;
        return new TextBlockLayout
        {
            Lines = finalLines,
            WidthMm = maxWidth,
            HeightMm = height,
            LineHeightMm = lineHeight,
            FontSizeMm = emMm,
            BaselineOffsetMm = baselineOffset,
            AscentMm = ascentMm,
            BoundsMm = new MmRect(item.XMm, item.YMm, maxWidth, height)
        };
    }

    public static MmRect GetBounds(TextItem item) => Measure(item).BoundsMm;

    public static bool ContainsPoint(TextItem item, MmPoint p, double toleranceMm = 1.0)
    {
        var b = Measure(item).BoundsMm;
        return p.X >= b.X - toleranceMm && p.X <= b.Right + toleranceMm && p.Y >= b.Y - toleranceMm && p.Y <= b.Bottom + toleranceMm;
    }
}
