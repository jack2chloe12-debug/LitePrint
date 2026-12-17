using System.Reflection;

namespace LitePrint.Core;

public sealed record FontChoice(string Family, string DisplayName, string RegularFile, string? BoldFile);

/// <summary>P0 可用字体目录：只使用系统自带的 TTF 字体，预览(SkiaSharp)与导出(PDFsharp)共用同一字体文件。</summary>
public static class FontCatalog
{
    public static readonly IReadOnlyList<FontChoice> All = new[]
    {
        new FontChoice("等线", "等线（默认）", "Deng.ttf", "Dengb.ttf"),
        new FontChoice("黑体", "黑体", "simhei.ttf", null),
        new FontChoice("楷体", "楷体", "simkai.ttf", null),
        new FontChoice("仿宋", "仿宋", "simfang.ttf", null),
        new FontChoice("Arial", "Arial", "arial.ttf", "arialbd.ttf"),
    };

    private static readonly Dictionary<(string, bool), string> FileCache = new();

    public static string FontsDirectory
    {
        get
        {
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return Path.Combine(win, "Fonts");
        }
    }

    public static FontChoice Resolve(string? family)
    {
        if (string.IsNullOrWhiteSpace(family)) return All[0];
        foreach (var f in All)
            if (string.Equals(f.Family, family, StringComparison.OrdinalIgnoreCase)) return f;
        return All[0];
    }

    /// <summary>返回实际可用的字体文件路径；缺失时回退到默认字体。</summary>
    public static string GetFontFile(string? family, bool bold)
    {
        var choice = Resolve(family);
        var key = (choice.Family, bold);
        lock (FileCache)
        {
            if (FileCache.TryGetValue(key, out var cached)) return cached;
            string? path = null;
            if (bold && choice.BoldFile != null)
            {
                var p = Path.Combine(FontsDirectory, choice.BoldFile);
                if (File.Exists(p)) path = p;
            }
            if (path == null)
            {
                var p = Path.Combine(FontsDirectory, choice.RegularFile);
                if (File.Exists(p)) path = p;
            }
            if (path == null)
            {
                // 回退：默认等线
                var fallback = Path.Combine(FontsDirectory, bold ? "Dengb.ttf" : "Deng.ttf");
                if (!File.Exists(fallback)) fallback = Path.Combine(FontsDirectory, "Deng.ttf");
                path = fallback;
            }
            FileCache[key] = path;
            return path;
        }
    }

    /// <summary>读取 TTF 的 ascent/descent（em 比例），用于预览与导出共用同一基线计算。</summary>
    public static (double Ascent, double Descent) GetVerticalMetrics(string? family, bool bold)
    {
        var choice = Resolve(family);
        var key = (choice.Family, bold);
        lock (MetricsCache)
        {
            if (MetricsCache.TryGetValue(key, out var m)) return m;
            (double, double) result = (0.86, 0.22);
            try
            {
                var bytes = File.ReadAllBytes(GetFontFile(family, bold));
                if (TryReadHeadMetrics(bytes, out var asc, out var desc, out var upm) && upm > 0)
                {
                    double a = (double)asc / upm, d = (double)Math.Abs(desc) / upm;
                    if (a > 0.4 && a < 1.4 && d >= 0 && d < 0.8) result = (a, d);
                }
            }
            catch { /* 回退默认值 */ }
            MetricsCache[key] = result;
            return result;
        }
    }

    private static readonly Dictionary<(string, bool), (double, double)> MetricsCache = new();

    private static bool TryReadHeadMetrics(byte[] b, out int ascender, out int descender, out int unitsPerEm)
    {
        ascender = 0; descender = 0; unitsPerEm = 0;
        if (b.Length < 12) return false;
        int numTables = ReadU16(b, 4);
        int hheaOff = -1, headOff = -1;
        for (int i = 0; i < numTables; i++)
        {
            int rec = 12 + i * 16;
            if (rec + 16 > b.Length) break;
            string tag = System.Text.Encoding.ASCII.GetString(b, rec, 4);
            int offset = (int)ReadU32(b, rec + 8);
            if (tag == "hhea") hheaOff = offset;
            else if (tag == "head") headOff = offset;
        }
        if (hheaOff < 0 || headOff < 0 || hheaOff + 36 > b.Length || headOff + 54 > b.Length) return false;
        unitsPerEm = ReadU16(b, headOff + 18);
        ascender = ReadS16(b, hheaOff + 4);
        descender = ReadS16(b, hheaOff + 6);
        return unitsPerEm > 0;
    }

    private static int ReadU16(byte[] b, int o) => (b[o] << 8) | b[o + 1];
    private static int ReadS16(byte[] b, int o) => (short)((b[o] << 8) | b[o + 1]);
    private static uint ReadU32(byte[] b, int o) => ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
}
