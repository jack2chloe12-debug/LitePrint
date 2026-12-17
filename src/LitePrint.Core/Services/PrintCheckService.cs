namespace LitePrint.Core;

public enum CheckSeverity { Info, Warning, Blocking }

public sealed record PrintCheckIssue(string Code, CheckSeverity Severity, string Message, int FrameIndex = -1);

public sealed class PrintCheckReport
{
    public List<PrintCheckIssue> Issues { get; } = new();
    public bool HasBlocking => Issues.Any(i => i.Severity == CheckSeverity.Blocking);
    public bool HasWarnings => Issues.Any(i => i.Severity == CheckSeverity.Warning);
    public bool HasOverflow => Issues.Any(i => i.Code is "overflow-frame" or "overflow-printable" or "text-overflow");
    public bool CanProceed => !HasBlocking;

    /// <summary>是否需要弹出检查对话框（调用前先处理 HasBlocking）：最终预览不弹；记住选择后不弹；普通打印总是确认，快速打印/导出仅在提醒时确认。</summary>
    public bool ShouldPrompt(bool alwaysConfirm, bool finalPreview, bool showPrompt)
        => !finalPreview && showPrompt && (alwaysConfirm || HasWarnings);

    /// <summary>不弹窗时是否直接裁剪：最终预览始终按所见裁剪；记住选择后仅在越界时裁剪。</summary>
    public bool AutoClip(bool finalPreview, bool showPrompt)
        => finalPreview || (!showPrompt && HasOverflow);

    public void Add(string code, CheckSeverity severity, string message, int frame = -1)
        => Issues.Add(new PrintCheckIssue(code, severity, message, frame));
}

/// <summary>打印/导出前的检查：空白、越界、尺寸未确定、不可读、低清晰度等。不修改排版。</summary>
public static class PrintCheckService
{
    public const double LowDpiThreshold = 150.0;
    private const double ToleranceMm = 0.05;

    public static PrintCheckReport Check(DocumentState state, PrintRange range, MmRect? printableArea, SourceStore? store, bool forPrint, string? printerProblem = null)
    {
        var report = new PrintCheckReport();
        if (!state.RangeHasContent(range))
        {
            report.Add("empty", CheckSeverity.Blocking, "当前打印范围没有内容：请先导入票据或切换打印范围。");
            return report;
        }

        if (forPrint && !string.IsNullOrEmpty(printerProblem))
        {
            report.Add("printer", CheckSeverity.Blocking, printerProblem);
        }

        bool anyContentInRange = false;
        for (int frame = 0; frame < 2; frame++)
        {
            string name = frame == 0 ? "上框" : "下框";
            if (!range.Includes(frame)) continue;
            var f = state.Frame(frame);
            if (!f.HasContent)
            {
                if (range == PrintRange.All)
                    report.Add("blank-frame", CheckSeverity.Info, name + "为空：输出将保留这一半空白。", frame);
                continue;
            }
            anyContentInRange = true;

            var frameRect = state.Layout.GetFrameBaseRect(frame);
            var usableRect = state.Layout.GetUsableRect(frame, printableArea);

            if (usableRect.Width < 1 || usableRect.Height < 1)
            {
                report.Add("no-printable-area", CheckSeverity.Blocking,
                    "打印机可打印区域与" + name + "没有交集：请调整边距/间距，或在打印机设置中检查纸张与边距。", frame);
                continue;
            }

            if (f.Ticket is { } t)
            {
                if (store != null && !store.Contains(t.SourceId))
                {
                    report.Add("unreadable", CheckSeverity.Blocking, name + "票据的位图不可用，请重新导入该文件。", frame);
                }

                if (!t.HasReliableSize && !t.SizeConfirmed)
                {
                    // 2026-12-16 按用户反馈：无可靠 DPI 不再阻断输出；提示当前 96 DPI 参考尺寸，确认后可直接继续。
                    report.Add("size-undetermined", CheckSeverity.Warning,
                        name + "图片没有可靠的 DPI，当前按 96 DPI 的参考尺寸暂定为 " + t.WidthMm.ToString("0.#") + " × " + t.HeightMm.ToString("0.#") + " mm；可在右侧输入宽度或高度（mm）精确确认，或确认后按当前尺寸继续。", frame);
                }

                var b = t.GetBoundsMm();
                var of = DescribeOverflow(b, frameRect);
                if (of != null)
                {
                    report.Add("overflow-frame", CheckSeverity.Warning,
                        name + "票据超出打印框：" + of + " mm。可缩小、移动，或在确认后按框裁剪输出。", frame);
                }
                if (printableArea is { } pa)
                {
                    var of2 = DescribeOverflow(b, usableRect);
                    if (of2 != null && of2 != of)
                    {
                        report.Add("overflow-printable", CheckSeverity.Warning,
                            name + "票据超出打印机可打印区域：" + of2 + " mm。可调整打印机边距，或确认后按可打印区域裁剪输出。", frame);
                    }
                }

                double dpi = t.EffectiveDpi;
                if (dpi > 0 && dpi < LowDpiThreshold)
                {
                    report.Add("low-dpi", CheckSeverity.Warning,
                        name + "票据的有效分辨率约 " + dpi.ToString("0") + " DPI，低于 " + LowDpiThreshold.ToString("0") + " DPI，打印可能不够清晰。", frame);
                }
                if (t.AutoTrimmed)
                {
                    report.Add("auto-trimmed", CheckSeverity.Info,
                        name + "已自动保守去除白边（保留安全边距，可在右侧关闭或恢复原始内容）。", frame);
                }
            }

            foreach (var text in f.Texts)
            {
                if (string.IsNullOrWhiteSpace(text.Text)) continue;
                var tb = TextLayout.GetBounds(text);
                string? side = DescribeOverflow(tb, usableRect);
                if (side != null)
                {
                    report.Add("text-overflow", CheckSeverity.Warning,
                        name + "文字“" + Preview(text.Text) + "”超出" + (printableArea != null && DescribeOverflow(tb, frameRect) == null ? "打印机可打印区域" : "打印框") + "：" + side + " mm，超出部分会被裁剪。", frame);
                }
            }
        }

        if (!anyContentInRange && !report.HasBlocking)
        {
            report.Add("empty", CheckSeverity.Blocking, "当前打印范围没有内容：请先导入票据或切换打印范围。");
        }
        return report;
    }

    private static string Preview(string text)
    {
        var single = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return single.Length <= 12 ? single : single[..12] + "…";
    }

    /// <summary>返回超出矩形四边的描述；未超出返回 null。</summary>
    public static string? DescribeOverflow(MmRect r, MmRect limit)
    {
        double left = Math.Max(0, limit.X - r.X);
        double right = Math.Max(0, r.Right - limit.Right);
        double top = Math.Max(0, limit.Y - r.Y);
        double bottom = Math.Max(0, r.Bottom - limit.Bottom);
        if (left <= ToleranceMm && right <= ToleranceMm && top <= ToleranceMm && bottom <= ToleranceMm) return null;
        var parts = new List<string>();
        if (left > ToleranceMm) parts.Add("左 " + left.ToString("0.#"));
        if (right > ToleranceMm) parts.Add("右 " + right.ToString("0.#"));
        if (top > ToleranceMm) parts.Add("上 " + top.ToString("0.#"));
        if (bottom > ToleranceMm) parts.Add("下 " + bottom.ToString("0.#"));
        return string.Join("、", parts);
    }

    public static bool IsOverflowing(MmRect r, MmRect limit) => DescribeOverflow(r, limit) != null;
}
