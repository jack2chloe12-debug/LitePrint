using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LitePrint.App.Dialogs;
using LitePrint.App.Services;
using LitePrint.Core;

namespace LitePrint.App;

public partial class MainWindow
{
    // ---------- 右侧面板 ----------

    private void RefreshPanels()
    {
        _syncing = true;
        try
        {
            bool locked = _finalPreview;
            if (locked)
            {
                TicketPanel.Visibility = Visibility.Collapsed;
                TextPanel.Visibility = Visibility.Collapsed;
                EmptyPanel.Visibility = Visibility.Collapsed;
                PanelTitle.Text = "属性";
                PanelSubtitle.Text = "最终预览已锁定编辑；返回编辑后可继续精调。";
                FinalPreviewSummaryText.Text = $"范围：{_range.DisplayName()} · 颜色：{(_colorMode == PrintColorMode.Grayscale ? "灰度" : "彩色")} · 份数：{_copies}";
                FillLayoutPanel();
                return;
            }
            var ticket = SelectedTicket;
            var text = SelectedText;
            bool hasTicket = ticket != null, hasText = text != null;
            TicketPanel.Visibility = hasTicket ? Visibility.Visible : Visibility.Collapsed;
            TextPanel.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
            EmptyPanel.Visibility = hasTicket || hasText ? Visibility.Collapsed : Visibility.Visible;
            if (hasTicket)
            {
                PanelTitle.Text = "票据属性";
                PanelSubtitle.Text = "修改会立即反映在纸张上；所有操作可用 Ctrl+Z 撤销。";
                FillTicketPanel(ticket!);
            }
            else if (hasText)
            {
                PanelTitle.Text = "文字属性";
                PanelSubtitle.Text = "文字固定在当前打印框内，可随时修改样式与位置。";
                FillTextPanel(text!);
            }
            else
            {
                PanelTitle.Text = "属性";
                PanelSubtitle.Text = "点击纸张上的对象会弹出工具条；点「精调」或顶栏「属性」可在这里调整尺寸与样式。";
                UpdateEmptySummary();
            }
            FillLayoutPanel();
        }
        finally { _syncing = false; }
    }

    private void UpdateEmptySummary()
    {
        EmptySummary.Text = $"当前：上框 {FrameSummary(_state.Top)}；下框 {FrameSummary(_state.Bottom)}。";
    }

    private static string FrameSummary(FrameState f) =>
        f.Ticket != null ? f.Ticket.DisplayName + (f.Texts.Count > 0 ? $" + {f.Texts.Count} 条文字" : "")
        : f.Texts.Count > 0 ? $"{f.Texts.Count} 条文字" : "空";

    private void FillTicketPanel(TicketItem t)
    {
        TicketName.Text = t.DisplayName;
        string kind = t.Kind == TicketKind.Pdf ? (t.PageCount > 1 ? $"PDF · 第 {t.PageIndex} / {t.PageCount} 页" : "PDF") : "图片";
        string meta = kind;
        if (t.AutoTrimmed) meta += " · 已自动保守去白边";
        if (t.IsCropped && !t.AutoTrimmed) meta += " · 已手动裁剪";
        TicketMeta.Text = meta;
        WidthBox.Text = t.WidthMm.ToString("0.0", CultureInfo.CurrentCulture);
        HeightBox.Text = t.HeightMm.ToString("0.0", CultureInfo.CurrentCulture);
        ScaleBox.Text = t.ScalePercent is { } sp ? sp.ToString("0.#", CultureInfo.CurrentCulture) : "—";
        ScaleBox.IsEnabled = t.ScalePercent != null;
        AngleBox.Text = t.RotationDegrees.ToString("0.#", CultureInfo.CurrentCulture);
        UpdateTicketInfo(t);
        TicketTrimHint.Text = t.IsCropped
            ? (t.AutoTrimmed ? "已自动保守去白边；可手动裁剪或恢复原始内容。" : "当前显示裁剪后的内容；可手动裁剪或恢复原始内容。")
            : "当前为完整内容；可手动裁剪去除多余白边。";
        RestoreCropButton.IsEnabled = t.IsCropped;
        OriginalSizeButton.IsEnabled = t.HasReliableSize;
    }

    private void UpdateTicketInfo(TicketItem t)
    {
        var parts = new List<string>();
        parts.Add("缩放 " + (t.ScalePercent is { } s2 ? s2.ToString("0.#", CultureInfo.CurrentCulture) + "%" : "未确定"));
        parts.Add("有效分辨率 " + t.EffectiveDpi.ToString("0", CultureInfo.CurrentCulture) + " DPI");
        bool warn = false;
        if (_selFrame is 0 or 1)
        {
            var usable = _state.Layout.GetUsableRect(_selFrame, _printableArea);
            var of = PrintCheckService.DescribeOverflow(t.GetBoundsMm(), usable);
            if (of != null) { parts.Add("⚠ 超出可打印范围：" + of + " mm"); warn = true; }
        }
        if (!t.HasReliableSize && !t.SizeConfirmed) { parts.Add("⚠ 物理尺寸未确定：请输入宽度或高度（mm）"); warn = true; }
        TicketInfo.Text = string.Join(" · ", parts);
        TicketInfo.Foreground = (Brush)FindResource(warn ? "AmberBrush" : "InkBrush");
    }

    private void FillTextPanel(TextItem t)
    {
        if (TextContentBox.Text != t.Text) TextContentBox.Text = t.Text;
        var choice = FontCatalog.Resolve(t.FontFamily);
        var item = FontCatalog.All.FirstOrDefault(f => f.Family == choice.Family);
        if (item != null && !ReferenceEquals(FontCombo.SelectedItem, item)) FontCombo.SelectedItem = item;
        FontSizeBox.Text = t.FontSizePt.ToString("0.#", CultureInfo.CurrentCulture);
        BoldCheck.IsChecked = t.Bold;
        AlignCombo.SelectedIndex = (int)t.Align;
        int ci = Array.FindIndex(ColorHexes, h => string.Equals(h, t.ColorHex, StringComparison.OrdinalIgnoreCase));
        ColorCombo.SelectedIndex = ci;
    }

    private void FillLayoutPanel()
    {
        var l = _state.Layout;
        if (!MLBox.IsKeyboardFocused) MLBox.Text = l.MarginLeftMm.ToString("0.#", CultureInfo.CurrentCulture);
        if (!MRBox.IsKeyboardFocused) MRBox.Text = l.MarginRightMm.ToString("0.#", CultureInfo.CurrentCulture);
        if (!MTBox.IsKeyboardFocused) MTBox.Text = l.MarginTopMm.ToString("0.#", CultureInfo.CurrentCulture);
        if (!MBBox.IsKeyboardFocused) MBBox.Text = l.MarginBottomMm.ToString("0.#", CultureInfo.CurrentCulture);
        if (!GapBox.IsKeyboardFocused) GapBox.Text = l.GapMm.ToString("0.#", CultureInfo.CurrentCulture);
        AutoTrimCheck.IsChecked = l.AutoTrim;
        ShowBorderCheck.IsChecked = l.ShowBorder;
        ShowCutLineCheck.IsChecked = l.ShowCutLine;
        ShowCheckPromptCheck.IsChecked = _settings.ShowOutputCheckPrompt;
        var top = l.GetFrameBaseRect(0);
        string s = $"每个打印框约 {top.Width:0.#} × {top.Height:0.#} mm。";
        s += _printableArea is { } pa ? $"当前打印机可打印区域 {pa.Width:0.#} × {pa.Height:0.#} mm（左 {pa.X:0.#} / 上 {pa.Y:0.#}）。" : "选择打印机后会显示其可打印区域。";
        LayoutHint.Text = s;
    }

    private void UpdateLiveFields()
    {
        _syncing = true;
        try
        {
            if (SelectedTicket is { } t)
            {
                WidthBox.Text = t.WidthMm.ToString("0.0", CultureInfo.CurrentCulture);
                HeightBox.Text = t.HeightMm.ToString("0.0", CultureInfo.CurrentCulture);
                if (t.ScalePercent is { } sp) ScaleBox.Text = sp.ToString("0.#", CultureInfo.CurrentCulture);
                AngleBox.Text = t.RotationDegrees.ToString("0.#", CultureInfo.CurrentCulture);
                UpdateTicketInfo(t);
            }
        }
        finally { _syncing = false; }
    }

    // ---------- 票据属性操作 ----------

    private void ApplyWidth(TextBox box)
    {
        if (_syncing) return;
        var t = SelectedTicket; if (t == null) return;
        if (!TryNum(box.Text, out double v) || v <= 0) { SetStatus("请输入有效的宽度（mm）。", true); RefreshPanels(); return; }
        v = Math.Clamp(v, 1, 2000);
        if (Near(v, t.WidthMm)) { RefreshPanels(); return; }
        double k = v / t.WidthMm;
        if (t.HeightMm * k < 1 || t.HeightMm * k > 2000) { SetStatus("尺寸超出可编辑范围（1–2000 mm）。", true); RefreshPanels(); return; }
        Mutate(() => { t.WidthMm = v; t.HeightMm *= k; t.SizeConfirmed = true; }, $"已设置宽度 {v:0.#} mm（保持宽高比）。");
    }

    private void ApplyHeight(TextBox box)
    {
        if (_syncing) return;
        var t = SelectedTicket; if (t == null) return;
        if (!TryNum(box.Text, out double v) || v <= 0) { SetStatus("请输入有效的高度（mm）。", true); RefreshPanels(); return; }
        v = Math.Clamp(v, 1, 2000);
        if (Near(v, t.HeightMm)) { RefreshPanels(); return; }
        double k = v / t.HeightMm;
        if (t.WidthMm * k < 1 || t.WidthMm * k > 2000) { SetStatus("尺寸超出可编辑范围（1–2000 mm）。", true); RefreshPanels(); return; }
        Mutate(() => { t.HeightMm = v; t.WidthMm *= k; t.SizeConfirmed = true; }, $"已设置高度 {v:0.#} mm（保持宽高比）。");
    }

    private void ApplyScale(TextBox box)
    {
        if (_syncing) return;
        var t = SelectedTicket; if (t == null) return;
        if (t.ScalePercent is not { } sp || sp <= 0) { SetStatus("这张图片的物理尺寸尚未确定：请先输入宽度或高度（mm）。", true); RefreshPanels(); return; }
        if (!TryNum(box.Text, out double pct) || pct <= 0) { SetStatus("请输入有效的缩放百分比。", true); RefreshPanels(); return; }
        pct = Math.Clamp(pct, 1, 2000);
        if (Math.Abs(pct - sp) < 0.05) { RefreshPanels(); return; }
        double factor = pct / sp;
        double nw = t.WidthMm * factor, nh = t.HeightMm * factor;
        if (nw < 1 || nw > 2000 || nh < 1 || nh > 2000) { SetStatus("缩放后超出可编辑范围（1–2000 mm）。", true); RefreshPanels(); return; }
        var anchor = new MmPoint(t.CenterXMm, t.CenterYMm);
        Mutate(() => t.ScaleAround(anchor, factor), $"已缩放到 {pct:0.#}%（以票据中心为基准）。");
    }

    private void ApplyAngle(TextBox box)
    {
        if (_syncing) return;
        var t = SelectedTicket; if (t == null) return;
        if (!TryNum(box.Text, out double v)) { SetStatus("角度请输入数字（度）。", true); RefreshPanels(); return; }
        double norm = ((v % 360) + 360) % 360;
        if (Math.Abs(norm - t.RotationDegrees) < 0.01) { RefreshPanels(); return; }
        Mutate(() => t.SetRotation(norm), $"已旋转到 {norm:0.#}°。");
    }

    private MmRect InsetUsable(int frame, double inset = 0)
    {
        var r = _state.Layout.GetUsableRect(frame, _printableArea);
        if (inset > 0 && r.Width > inset * 2 && r.Height > inset * 2) r = r.Inflate(-inset);
        return r;
    }

    private void FitTicketFrame()
    {
        int frame = _selFrame;
        WithTicket(t => Mutate(() => t.FitToRect(InsetUsable(frame)), "已适应打印框并居中。"));
    }

    private void FitTicketWidth()
    {
        int frame = _selFrame;
        WithTicket(t => Mutate(() => t.FitWidth(InsetUsable(frame)), "已适应打印框宽度并居中。"));
    }

    private void FitTicketHeight()
    {
        int frame = _selFrame;
        WithTicket(t => Mutate(() => t.FitHeight(InsetUsable(frame)), "已适应打印框高度并居中。"));
    }

    private void OriginalSizeTicket()
    {
        var t = SelectedTicket; if (t == null) return;
        if (!t.HasReliableSize)
        {
            SetStatus("这张图片没有可靠的物理尺寸（DPI），无法恢复“原始尺寸”。请在“实际尺寸”里输入宽度或高度（mm）来确认尺寸。", true);
            return;
        }
        int frame = _selFrame;
        Mutate(() => t.ResetToOriginalSize(InsetUsable(frame)), "已恢复原始尺寸（100%）并在打印框内居中。");
    }

    private void RotateTicket(double delta)
    {
        WithTicket(t => Mutate(() => t.SetRotation(t.RotationDegrees + delta), $"已旋转到 {t.RotationDegrees:0.#}°。"));
    }

    private void ResetTicketRotation()
    {
        WithTicket(t => { if (Math.Abs(t.RotationDegrees) < 0.001) return; Mutate(() => t.SetRotation(0), "已恢复 0°。"); });
    }

    private void AlignTicket(int mode)
    {
        int frame = _selFrame;
        WithTicket(t => Mutate(() =>
        {
            var r = InsetUsable(frame);
            var b = t.GetBoundsMm();
            switch (mode)
            {
                case 0: t.CenterXMm += r.X - b.X; break;
                case 1: t.CenterXMm += r.CenterX - b.CenterX; break;
                case 2: t.CenterXMm += r.Right - b.Right; break;
                case 3: t.CenterYMm += r.Y - b.Y; break;
                case 4: t.CenterYMm += r.CenterY - b.CenterY; break;
                case 5: t.CenterYMm += r.Bottom - b.Bottom; break;
            }
        }, "已对齐到打印框。"));
    }

    private void ResetTicketPosition()
    {
        int frame = _selFrame;
        WithTicket(t => Mutate(() => t.FitToRect(InsetUsable(frame, ImportService.FitInsetMm)), "已恢复默认位置与适应大小。"));
    }

    private void RestoreTicketContent()
    {
        WithTicket(t => { if (!t.IsCropped) return; Mutate(() => t.RestoreOriginalContent(), "已恢复完整内容（可按 Ctrl+Z 撤销）。"); });
    }

    private void OpenCrop()
    {
        if (_finalPreview) return;
        var t = SelectedTicket; if (t == null) return;
        CommitInlineTextEdit();
        CommitTextEdit(); FlushWheel();
        var dlg = new CropWindow(this, t, _store);
        if (dlg.ShowDialog() == true && dlg.Applied)
        {
            var r = dlg.ResultCrop;
            if (Math.Abs(r.X - t.CropX) < 1e-5 && Math.Abs(r.Y - t.CropY) < 1e-5 && Math.Abs(r.Width - t.CropW) < 1e-5 && Math.Abs(r.Height - t.CropH) < 1e-5) return;
            Mutate(() => t.ApplyCrop(r.X, r.Y, r.Width, r.Height), "已应用裁剪（保持纸面密度与位置；可按 Ctrl+Z 撤销，或“恢复原始内容”）。");
        }
    }

    private async Task ReplaceTicketAsync()
    {
        if (_finalPreview) return;
        if (_busy || SelectedTicket == null) return;
        CommitInlineTextEdit();
        int frame = _selFrame;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "替换票据（PDF / JPG / PNG）",
            Filter = "支持的票据 (*.pdf;*.jpg;*.jpeg;*.png)|*.pdf;*.jpg;*.jpeg;*.png|所有文件 (*.*)|*.*",
            Multiselect = false
        };
        if (dlg.ShowDialog(this) != true) return;
        await ImportFilesAsync(frame, new[] { dlg.FileName });
    }

    // ---------- 文字属性操作 ----------

    private void TextContentBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncing) return;
        var t = SelectedText; if (t == null) return;
        if (t.Text == TextContentBox.Text) return;
        if (_textEditBefore == null) _textEditBefore = _state.Clone();
        t.Text = TextContentBox.Text;
        Page.InvalidateVisual();
        UpdateSummary();
    }

    private void FontCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        var t = SelectedText; if (t == null) return;
        if (FontCombo.SelectedItem is not FontChoice fc || fc.Family == t.FontFamily) return;
        Mutate(() => { t.FontFamily = fc.Family; _settings.TextFontFamily = fc.Family; });
    }

    private void ApplyFontSize(TextBox box)
    {
        if (_syncing) return;
        var t = SelectedText; if (t == null) return;
        if (!TryNum(box.Text, out double v) || v < 6 || v > 96)
        {
            SetStatus("字号请输入 6–96 之间的数字（pt）。", true);
            RefreshPanels();
            return;
        }
        if (Math.Abs(v - t.FontSizePt) < 1e-6) return;
        Mutate(() => { t.FontSizePt = v; _settings.TextFontSizePt = v; });
    }

    private void ColorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        var t = SelectedText; if (t == null) return;
        int i = ColorCombo.SelectedIndex;
        if (i < 0 || i >= ColorHexes.Length) return;
        if (string.Equals(t.ColorHex, ColorHexes[i], StringComparison.OrdinalIgnoreCase)) return;
        string hex = ColorHexes[i];
        Mutate(() => { t.ColorHex = hex; _settings.TextColorHex = hex; });
    }

    private void AlignCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        var t = SelectedText; if (t == null) return;
        int i = AlignCombo.SelectedIndex;
        if (i < 0 || (int)t.Align == i) return;
        Mutate(() => { t.Align = (TextAlign)i; _settings.TextAlign = i; });
    }

    private void BoldCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        var t = SelectedText; if (t == null) return;
        bool b = BoldCheck.IsChecked == true;
        if (t.Bold == b) return;
        Mutate(() => { t.Bold = b; _settings.TextBold = b; });
    }

    // ---------- 版式 ----------

    private void ApplyMargins()
    {
        if (_syncing) return;
        if (!TryNum(MLBox.Text, out var ml) || !TryNum(MRBox.Text, out var mr) || !TryNum(MTBox.Text, out var mt) || !TryNum(MBBox.Text, out var mb) || !TryNum(GapBox.Text, out var gap))
        {
            SetStatus("边距与间距请输入数字（mm）。", true);
            return;
        }
        ml = Math.Clamp(ml, PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        mr = Math.Clamp(mr, PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        mt = Math.Clamp(mt, PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        mb = Math.Clamp(mb, PaperLayout.MinMarginMm, PaperLayout.MaxMarginMm);
        gap = Math.Clamp(gap, PaperLayout.MinGapMm, PaperLayout.MaxGapMm);
        var l = _state.Layout;
        if (Near(l.MarginLeftMm, ml) && Near(l.MarginRightMm, mr) && Near(l.MarginTopMm, mt) && Near(l.MarginBottomMm, mb) && Near(l.GapMm, gap)) { RefreshPanels(); return; }
        double fw = PaperLayout.A4WidthMm - ml - mr;
        double fh = (PaperLayout.A4HeightMm - mt - mb - gap) / 2.0;
        if (fw < 20 || fh < 20)
        {
            SetStatus("边距过大：每个打印框至少需要 20 mm 的宽和高，请调小边距或间距。", true);
            RefreshPanels();
            return;
        }
        Mutate(() => { l.MarginLeftMm = ml; l.MarginRightMm = mr; l.MarginTopMm = mt; l.MarginBottomMm = mb; l.GapMm = gap; },
            $"已应用边距（左 {ml:0.#} · 右 {mr:0.#} · 上 {mt:0.#} · 下 {mb:0.#} · 间距 {gap:0.#} mm）。已放入的内容不会自动移动，可用“适应打印框”重新排版。");
    }

    private void ResetMargins()
    {
        Mutate(() => _state.Layout.ResetDefaults(), "已恢复默认边距（8 mm）与间距（8 mm）。");
    }

    private void LayoutCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        bool autoTrim = AutoTrimCheck.IsChecked == true, border = ShowBorderCheck.IsChecked == true, cut = ShowCutLineCheck.IsChecked == true;
        var l = _state.Layout;
        if (l.AutoTrim == autoTrim && l.ShowBorder == border && l.ShowCutLine == cut) return;
        Mutate(() => { l.AutoTrim = autoTrim; l.ShowBorder = border; l.ShowCutLine = cut; });
    }

    private void ShowCheckPromptCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        bool show = ShowCheckPromptCheck.IsChecked == true;
        if (_settings.ShowOutputCheckPrompt == show) return;
        _settings.ShowOutputCheckPrompt = show;
        try { _settingsService.Save(CaptureSettings()); } catch { }
        SetStatus(show
            ? "已开启：打印 / 导出前显示检查提醒。"
            : "已关闭：记住选择，以后不再弹出检查提醒；越界内容直接按框裁剪。空范围、打印机不可用等问题仍会提示；每次提交打印前仍会再确认一次。");
    }

    private void RememberOutputCheckChoice()
    {
        if (!_settings.ShowOutputCheckPrompt) return;
        _settings.ShowOutputCheckPrompt = false;
        _syncing = true;
        try { ShowCheckPromptCheck.IsChecked = false; } finally { _syncing = false; }
        try { _settingsService.Save(CaptureSettings()); } catch { }
    }

    private void SwapFrames()
    {
        if (_finalPreview) return;
        if (!_state.HasAnyContent) return;
        _selFrame = -1; _selIsText = false; _selTextId = Guid.Empty;
        Mutate(() => _state.SwapFrames(), "已互换上下框的全部内容（票据与文字）。");
    }

    private void ClearFrame(int frame)
    {
        if (_finalPreview) return;
        if (!_state.Frame(frame).HasContent) return;
        if (_selFrame == frame) { _selFrame = -1; _selIsText = false; _selTextId = Guid.Empty; }
        Mutate(() => { var f = _state.Frame(frame); f.Ticket = null; f.Texts.Clear(); }, $"已清空{(frame == 0 ? "上" : "下")}框（可按 Ctrl+Z 撤销）。");
    }

    private void ClearAll()
    {
        if (_finalPreview) return;
        if (!_state.HasAnyContent) return;
        int r = ChoiceDialog.Ask(this, "全部清空", "将清空上下两框的票据和文字。清空后可用 Ctrl+Z 撤销。", ("全部清空", null), ("取消", null));
        if (r != 0) return;
        _selFrame = -1; _selIsText = false; _selTextId = Guid.Empty;
        Mutate(() => { _state.Top = new FrameState(); _state.Bottom = new FrameState(); }, "已清空上下两框（可按 Ctrl+Z 撤销）。");
    }

    private void CopySelectedToOtherFrame()
    {
        if (SelectedTicket != null) CopyTicketToOtherFrame();
        else if (SelectedText != null) CopyTextToOtherFrame();
    }

    private void CopyTicketToOtherFrame()
    {
        if (_finalPreview) return;
        var t = SelectedTicket; if (t == null || _selFrame < 0) return;
        int from = _selFrame, other = 1 - from;
        var src = _state.Frame(from); var dst = _state.Frame(other);
        string otherName = other == 0 ? "上框" : "下框";
        string msg = dst.Ticket != null ? $"{otherName}已有票据：复制会替换它（可用 Ctrl+Z 撤销）。" : $"把当前票据复制到{otherName}。";
        int choice = ChoiceDialog.Ask(this, "复制到" + otherName, msg,
            ("整框复制（票据 + 文字）", src.Texts.Count > 0 ? $"同时复制本框的 {src.Texts.Count} 条文字，并替换{otherName}原有内容" : "复制票据，并清空目标框原有文字"),
            ("只复制票据", $"不复制文字，保留{otherName}原有文字"),
            ("取消", null));
        if (choice < 0 || choice > 1) return;
        FlushWheel(); CommitTextEdit(); CommitInlineTextEdit();
        var before = _state.Clone();
        _state.CopyTicketToOtherFrame(from, includeTexts: choice == 0);
        _history.Push(before); PruneSources();
        _selFrame = other; _selIsText = false; _selTextId = Guid.Empty;
        RefreshAll();
        SetStatus("已复制到" + otherName + "（可按 Ctrl+Z 撤销）。");
    }

    private void CopyTextToOtherFrame()
    {
        if (_finalPreview) return;
        var t = SelectedText; if (t == null || _selFrame < 0) return;
        int from = _selFrame, other = 1 - from;
        var dst = _state.Frame(other);
        string otherName = other == 0 ? "上框" : "下框";
        if (dst.HasContent)
        {
            int r = ChoiceDialog.Ask(this, "复制文字到" + otherName, $"{otherName}已有内容，仍要把这条文字复制过去吗？（将叠加在{otherName}的相同位置）", ("复制", null), ("取消", null));
            if (r != 0) return;
        }
        TextItem? copy = null;
        Mutate(() => copy = _state.CopyTextToOtherFrame(from, t.Id), "已把文字复制到" + otherName + "。");
        if (copy == null) return;
        _selFrame = other; _selIsText = true; _selTextId = copy.Id;
        RefreshAll();
    }

    private void DeleteSelected()
    {
        if (_finalPreview) return;
        if (SelectedTicket != null) DeleteSelectedTicket();
        else if (SelectedText != null) DeleteSelectedText();
    }

    private void DeleteSelectedTicket()
    {
        if (_finalPreview) return;
        if (SelectedTicket == null || _selFrame < 0) return;
        int frame = _selFrame;
        _selFrame = -1; _selIsText = false; _selTextId = Guid.Empty;
        Mutate(() => _state.Frame(frame).Ticket = null, "已删除票据（框内文字保留，可按 Ctrl+Z 撤销）。");
    }

    private void DeleteSelectedText()
    {
        if (_finalPreview) return;
        var t = SelectedText; if (t == null || _selFrame < 0) return;
        int frame = _selFrame; var id = t.Id;
        _selFrame = -1; _selIsText = false; _selTextId = Guid.Empty;
        Mutate(() => _state.Frame(frame).Texts.RemoveAll(x => x.Id == id), "已删除文字（可按 Ctrl+Z 撤销）。");
    }

    // ---------- 导出 ----------

    private bool IsSameAsAnySource(string exportPath)
    {
        string full;
        try { full = System.IO.Path.GetFullPath(exportPath); } catch { return false; }
        foreach (var f in new[] { _state.Top, _state.Bottom })
        {
            var src = f.Ticket?.SourcePath;
            if (string.IsNullOrEmpty(src)) continue;
            try
            {
                if (string.Equals(System.IO.Path.GetFullPath(src), full, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
        }
        return false;
    }

    private async Task<bool> ExportPdfAsync(PrintRange? requestedRange = null)
    {
        if (_busy) return false;
        CommitTextEdit(); CommitInlineTextEdit(); FlushWheel();
        var range = requestedRange ?? _range;
        if (!_state.RangeHasContent(range)) { SetStatus("当前打印范围没有内容，无法导出。", true); return false; }
        var report = PrintCheckService.Check(_state, range, _printableArea, _store, forPrint: false);
        if (report.HasBlocking)
        {
            var w = new PrintCheckWindow(this, "暂时不能导出", "请先处理下面的问题。", report, CheckAction.View);
            w.ShowDialog();
            return false;
        }
        bool showPrompt = _settings.ShowOutputCheckPrompt;
        // 最终预览即输出；记住选择后也不再弹提醒，仅在越界时按框 / 可打印区域裁剪。
        bool clip = report.AutoClip(_finalPreview, showPrompt);
        if (report.ShouldPrompt(alwaysConfirm: false, _finalPreview, showPrompt))
        {
            var w = new PrintCheckWindow(this, "导出前检查", "发现以下提醒，确认后继续导出 PDF。", report, CheckAction.Export);
            if (w.ShowDialog() != true || w.Aborted) return false;
            clip = w.ConfirmedClip;
            if (w.RememberChoice) RememberOutputCheckChoice();
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出 A4 PDF",
            Filter = "PDF 文件 (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = "轻印_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".pdf",
            OverwritePrompt = true
        };
        if (dlg.ShowDialog(this) != true) return false;
        string path = dlg.FileName;
        if (IsSameAsAnySource(path))
        {
            MessageBox.Show(this, "导出文件名与已导入的源文件相同，不能覆盖原件。请换一个文件名。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        _busy = true; UpdateToolbar(); SetStatus("正在导出 PDF…");
        try
        {
            var state = _state.Clone(); var store = _store;
            var options = new PdfExportOptions { ClipToUsable = clip, PrintableArea = _printableArea, ColorMode = _colorMode };
            byte[] bytes = await Task.Run(() => PdfExporter.Build(state, store, range, options));
            await Task.Run(() => File.WriteAllBytes(path, bytes));
            _outputs.Record(state, range);
            SetStatus($"已导出 PDF：{System.IO.Path.GetFileName(path)}（{bytes.Length / 1024.0:0} KB）。");
            return true;
        }
        catch (Exception ex)
        {
            SetStatus("导出失败：" + ex.Message, true);
            MessageBox.Show(this, "导出失败：" + ex.Message + "\n\n当前排版仍保留，可重试或更换保存位置。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        finally { _busy = false; UpdateToolbar(); }
    }

    // ---------- 打印 ----------

    private async Task PrintAsync()
    {
        if (_busy) return;
        CommitTextEdit(); CommitInlineTextEdit(); FlushWheel();
        DismissTopNotice(); // 旧任务的提醒不带到新一次打印
        var info = _printers.FirstOrDefault(p => p.Name == _selectedPrinter);
        if (info == null) { SetStatus("未选择打印机：请在底部选择打印机，或点“刷新”。", true); return; }
        _printerProblem = PrinterService.CheckPrinterUsable(info);
        if (_printerProblem != null)
        {
            SetStatus(_printerProblem, true);
            MessageBox.Show(this, _printerProblem, "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var report = PrintCheckService.Check(_state, _range, _printableArea, _store, forPrint: true, printerProblem: null);
        if (report.HasBlocking)
        {
            var w = new PrintCheckWindow(this, "暂时不能打印", "请先处理下面的问题；当前排版会保留。", report, CheckAction.View);
            w.ShowDialog();
            return;
        }
        bool showPrompt = _settings.ShowOutputCheckPrompt;
        bool clip = report.AutoClip(_finalPreview, showPrompt);
        if (report.ShouldPrompt(alwaysConfirm: true, _finalPreview, showPrompt))
        {
            var w = new PrintCheckWindow(this, "打印前检查", "确认以下内容后提交打印；点击「确认打印」后才会提交任务。", report, CheckAction.Print);
            if (w.ShowDialog() != true || w.Aborted) { SetStatus("已取消打印，未提交打印任务。"); return; }
            clip = w.ConfirmedClip;
            if (w.RememberChoice) RememberOutputCheckChoice();
        }
        else
        {
            // 0.2.1：最终预览、关闭检查提醒或已记住选择只是不弹“问题清单”；提交前仍必须有明确的确认，绝不直接打印。
            var confirm = new PrintConfirmWindow(this, info.Name, _copies, _range.DisplayName(),
                _colorMode == PrintColorMode.Grayscale ? "黑白" : "彩色", _finalPreview, clip && report.HasOverflow);
            if (confirm.ShowDialog() != true || !confirm.Confirmed) { SetStatus("已取消打印，未提交打印任务。"); return; }
        }
        if (!_guard.TryBegin()) { SetStatus("正在提交打印任务或刚提交完成，请稍候再试（防重复提交）。"); return; }
        bool submitted = false;
        _busy = true; UpdateToolbar(); SetStatus("正在提交打印任务…");
        try
        {
            var state = _state.Clone(); var range = _range; var store = _store; var copies = _copies; var mode = _colorMode; var area = _printableArea; var printer = info.Name;
            await Task.Run(() => PrinterService.Submit(state, store, printer, range, copies, mode, clip, area, "轻印 LitePrint · A4 上下双联"));
            submitted = true;
            _outputs.Record(state, range);
            string colorText = mode == PrintColorMode.Grayscale ? "黑白" : "彩色";
            // 提交结果移到工作区顶部醒目横幅：常驻到用户点“知道了”或开始下一次打印。
            ShowTopNotice("已提交打印任务 · 尚未确认实际印出",
                $"打印机「{printer}」 · {copies} 份 · {range.DisplayName()} · {colorText}。任务已进入打印队列，请到打印机取纸核对实际出纸；这只是提交状态，不代表已经印完。", error: false);
            SetStatus("打印任务已提交，请查看顶部提示并到打印机取纸核对。");
        }
        catch (Exception ex)
        {
            SetStatus("打印任务提交失败：" + ex.Message, true);
            ShowTopNotice("打印任务未提交成功", ex.Message + "。排版仍保留；请检查打印机连接、驱动或打印队列后重试。", error: true);
            MessageBox.Show(this, "打印任务没有提交成功：" + ex.Message + "\n\n排版仍保留。请检查打印机连接、驱动或打印队列后重试。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            if (submitted) _guard.End(); else _guard.Abort();
            UpdateToolbar();
        }
    }

    private async Task PrintTestPageAsync()
    {
        if (_busy) return;
        DismissTopNotice();
        var info = _printers.FirstOrDefault(p => p.Name == _selectedPrinter);
        if (info == null) { SetStatus("请先选择打印机再打印测试页。", true); return; }
        _printerProblem = PrinterService.CheckPrinterUsable(info);
        if (_printerProblem != null)
        {
            SetStatus(_printerProblem, true);
            MessageBox.Show(this, _printerProblem, "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!_guard.TryBegin()) { SetStatus("正在提交打印任务或刚提交完成，请稍候再试（防重复提交）。"); return; }
        bool submitted = false;
        _busy = true; UpdateToolbar(); SetStatus("正在提交测试页…");
        try
        {
            string printer = info.Name;
            await Task.Run(() => PrinterService.SubmitTestPage(printer, TestPageGenerator.BuildTestPage()));
            submitted = true;
            ShowTopNotice("已提交 A4 测试页 · 尚未确认实际印出",
                $"打印机「{printer}」。提交成功不代表已经印出；请到打印机取纸核对上下方向标记、100 × 100 mm 校验框与 148.5 mm 裁切线。", error: false);
            SetStatus("测试页已提交，请查看顶部提示并到打印机取纸核对。");
        }
        catch (Exception ex)
        {
            SetStatus("测试页提交失败：" + ex.Message, true);
            ShowTopNotice("测试页未提交成功", ex.Message + "。请检查打印机连接、驱动或打印队列后重试。", error: true);
            MessageBox.Show(this, "测试页没有提交成功：" + ex.Message, "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _busy = false; if (submitted) _guard.End(); else _guard.Abort(); UpdateToolbar(); }
    }

    private async void PrinterSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        try
        {
            var dlg = new PrintDialog();
            if (_selectedPrinter != null)
            {
                try
                {
                    using var server = new System.Printing.LocalPrintServer();
                    using var q = new System.Printing.PrintQueue(server, _selectedPrinter);
                    dlg.PrintQueue = q;
                }
                catch { }
            }
            if (dlg.ShowDialog() == true && dlg.PrintQueue != null)
            {
                string name = dlg.PrintQueue.FullName;
                int idx = _printers.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                if (idx < 0)
                {
                    await RefreshPrintersAsync(false, false);
                    idx = _printers.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                }
                if (idx >= 0)
                {
                    _syncing = true; PrinterCombo.SelectedIndex = idx; _syncing = false;
                    await OnPrinterSelectionChangedAsync(false);
                    SetStatus($"已更新打印机设置：{name}。点“打印”提交任务；份数、范围和颜色使用底栏当前设置。");
                }
            }
        }
        catch (Exception ex) { SetStatus("无法打开打印机设置：" + ex.Message, true); }
    }
}
