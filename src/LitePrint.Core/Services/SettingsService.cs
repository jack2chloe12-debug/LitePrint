using System.Text.Json;

namespace LitePrint.Core;

/// <summary>
/// 设置持久化：%LocalAppData%\LitePrint\settings.json。只保存 AppSettings 中的偏好字段，
/// 不保存票据、备注、路径或历史。写入采用临时文件替换，损坏时回退默认值。
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string FilePath { get; }

    public SettingsService(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LitePrint", "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            string json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            Sanitize(settings);
            return settings;
        }
        catch
        {
            // 设置文件损坏：不影响使用，按默认值启动（不覆盖原文件直到下次保存）
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Sanitize(settings);
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = FilePath + ".tmp";
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(tmp, json, new System.Text.UTF8Encoding(false));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch
        {
            // 设置保存失败不应导致崩溃或阻断打印/导出
        }
    }

    public static void Sanitize(AppSettings s)
    {
        s.MarginLeftMm = Math.Clamp(Finite(s.MarginLeftMm, PaperLayout.DefaultMarginMm), PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        s.MarginRightMm = Math.Clamp(Finite(s.MarginRightMm, PaperLayout.DefaultMarginMm), PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        s.MarginTopMm = Math.Clamp(Finite(s.MarginTopMm, PaperLayout.DefaultMarginMm), PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        s.MarginBottomMm = Math.Clamp(Finite(s.MarginBottomMm, PaperLayout.DefaultMarginMm), PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        s.GapMm = Math.Clamp(Finite(s.GapMm, PaperLayout.DefaultGapMm), PaperLayout.MinGapMm, PaperLayout.MaxGapMm);
        s.TextFontSizePt = Math.Clamp(Finite(s.TextFontSizePt, 12), 6, 96);
        if (string.IsNullOrWhiteSpace(s.TextFontFamily)) s.TextFontFamily = "等线";
        if (!IsHexColor(s.TextColorHex)) s.TextColorHex = "#111827";
        s.TextAlign = Math.Clamp(s.TextAlign, 0, 2);
        s.LayoutMode = "A4-Portrait-Dual";
        s.PaperOrientation = "Portrait";
        if (s.WindowWidth is { } w && (!double.IsFinite(w) || w < 400)) s.WindowWidth = null;
        if (s.WindowHeight is { } h && (!double.IsFinite(h) || h < 400)) s.WindowHeight = null;
    }

    private static double Finite(double v, double fallback) => double.IsFinite(v) ? v : fallback;

    public static bool IsHexColor(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length != 7 || s[0] != '#') return false;
        for (int i = 1; i < 7; i++)
        {
            char c = s[i];
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        }
        return true;
    }
}
