using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LitePrint.App.Controls;
using LitePrint.App.Dialogs;
using LitePrint.App.Services;
using LitePrint.Core;

namespace LitePrint.App;

public partial class MainWindow : Window
{
    private readonly SourceStore _store = new();
    private readonly History _history = new();
    private readonly ImportService _import;
    private readonly SettingsService _settingsService = new();
    private readonly SubmissionGuard _guard = new();
    private AppSettings _settings = new();
    private DocumentState _state = new();

    private readonly List<PrinterInfo> _printers = new();
    private string? _selectedPrinter;
    private MmRect? _printableArea;
    private string? _printerProblem;
    private PrintRange _range = PrintRange.All;
    private PrintColorMode _colorMode = PrintColorMode.Color;
    private int _copies = 1;
    private readonly OutputHistory _outputs = new();
    private bool _busy;
    private bool _syncing;
    private bool _finalPreview;
    private bool _fitPreview = true;
    private double _zoom = 100;

    // 当前选中对象
    private int _selFrame = -1;
    private bool _selIsText;
    private Guid _selTextId;

    // 交互状态
    private DragMode _drag = DragMode.None;
    private DocumentState? _dragBefore;
    private DocumentState? _wheelBefore;
    private DocumentState? _textEditBefore;
    private readonly DispatcherTimer _wheelTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private MmPoint _dragStartMm;
    private int _dragCorner;
    private double _dragStartCenterX, _dragStartCenterY, _dragStartRotation, _dragStartAngle, _dragAnchorX, _dragAnchorY, _dragDiagLen;
    private double _dragTextStartX, _dragTextStartY;
    private bool _textToolActive;

    // 响应式布局 / 抽屉（0.2.0）
    private const double WideBreakpoint = 1180;
    private const double NarrowZoomBreakpoint = 920;
    private const double DockSidebarWidth = 350;
    private const double OverlaySidebarWidth = 320;
    private bool _sidebarOpen = true;
    private bool _sidebarOverlayOpen;
    private bool _layoutDrawerOpen;

    // 就地文字编辑（0.2.0）
    private bool _inlineEditing;
    private int _inlineFrame = -1;
    private Guid _inlineTextId = Guid.Empty;
    private DocumentState? _inlineBefore;
    private string _inlineOriginalText = string.Empty;
    private readonly List<Button> _pillColorDots = new();

    private static readonly string[] ColorNames = { "墨黑", "玫红", "蓝", "青绿", "琥珀", "紫" };
    private static readonly string[] ColorHexes = { "#111827", "#BE123C", "#2563EB", "#0F766E", "#B45309", "#6D28D9" };

    public MainWindow()
    {
        InitializeComponent();
        _import = new ImportService(_store);
        _settings = _settingsService.Load();
        _settings.ApplyToLayout(_state.Layout);
        InitControls();
        WireEvents();
        ApplyWindowSettings();
        Page.State = _state;
        Page.Store = _store;
        RefreshAll();
    }

    private void InitControls()
    {
        _syncing = true;
        try
        {
            PrinterCombo.DisplayMemberPath = "DisplayName";
            RangeCombo.Items.Add("全部（上框 + 下框）");
            RangeCombo.Items.Add("仅上框");
            RangeCombo.Items.Add("仅下框");
            RangeCombo.SelectedIndex = 0;
            ColorComboPrint.Items.Add("彩色");
            ColorComboPrint.Items.Add("黑白");
            ColorComboPrint.SelectedIndex = 0;
            CopiesBox.Text = "1";
            FontCombo.DisplayMemberPath = "DisplayName";
            FontCombo.ItemsSource = FontCatalog.All;
            AlignCombo.Items.Add("左对齐");
            AlignCombo.Items.Add("居中");
            AlignCombo.Items.Add("右对齐");
            ColorCombo.Items.Clear();
            foreach (var n in ColorNames) ColorCombo.Items.Add(n);
            InitPillColorDots();
        }
        finally { _syncing = false; }
    }

    private void InitPillColorDots()
    {
        PillColorDots.Children.Clear();
        _pillColorDots.Clear();
        for (int i = 0; i < ColorHexes.Length; i++)
        {
            string hex = ColorHexes[i];
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var b = new Button
            {
                Style = (Style)FindResource("ColorDotButton"),
                Background = new SolidColorBrush(color),
                ToolTip = "文字颜色：" + ColorNames[i],
                Tag = hex,
            };
            b.Click += (_, _) => SetSelectedTextColor(hex);
            _pillColorDots.Add(b);
            PillColorDots.Children.Add(b);
        }
    }

    private void ApplyWindowSettings()
    {
        var s = _settings;
        // 小屏 / 低分辨率适配：启动尺寸不超过工作区，保留标题栏与底栏可达。
        var wa = SystemParameters.WorkArea;
        double maxW = Math.Max(MinWidth, wa.Width - 24);
        double maxH = Math.Max(MinHeight, wa.Height - 24);
        double targetW = Math.Min(1280, maxW);
        double targetH = Math.Min(820, maxH);
        if (s.WindowWidth is { } w && s.WindowHeight is { } h && w >= MinWidth && h >= MinHeight)
        {
            targetW = Math.Min(w, maxW);
            targetH = Math.Min(h, maxH);
        }
        Width = Math.Max(MinWidth, targetW);
        Height = Math.Max(MinHeight, targetH);
        if (s.WindowLeft is { } l && s.WindowTop is { } t)
        {
            double nl = Math.Clamp(l, wa.Left, Math.Max(wa.Left, wa.Right - Width));
            double nt = Math.Clamp(t, wa.Top, Math.Max(wa.Top, wa.Bottom - Height));
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = nl; Top = nt;
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    // ---------- 状态刷新 ----------

    private void RefreshAll()
    {
        Page.State = _state;
        Page.Store = _store;
        Page.SelFrame = _selFrame;
        Page.SelIsText = _selIsText;
        Page.SelTextId = _selTextId;
        Page.Range = _range;
        Page.PrintableArea = _printableArea;
        Page.FinalPreview = _finalPreview;
        Page.PrintColorMode = _colorMode;
        Page.TextToolActive = _textToolActive;
        Page.InvalidateVisual();
        RefreshPanels();
        UpdateToolbar();
        UpdatePrintableInfo();
        UpdateSummary();
        PositionOverlays();
    }

    private void UpdateToolbar()
    {
        WorkspaceGrid.IsEnabled = !_busy;
        bool editable = !_busy && !_finalPreview;
        UndoButton.IsEnabled = _history.CanUndo && editable;
        RedoButton.IsEnabled = _history.CanRedo && editable;
        bool any = _state.RangeHasContent(_range);
        ExportButton.IsEnabled = any && !_busy;
        PrintButton.IsEnabled = any && !_busy && _selectedPrinter != null;
        ImportButton.IsEnabled = editable;
        ClearAllButton.IsEnabled = _state.HasAnyContent && editable;
        SwapFramesButton.IsEnabled = _state.HasAnyContent && editable;
        ClearTopButton.IsEnabled = _state.Top.HasContent && editable;
        ClearBottomButton.IsEnabled = _state.Bottom.HasContent && editable;
        MorePasteItem.IsEnabled = editable;
        MoreSwapItem.IsEnabled = SwapFramesButton.IsEnabled;
        MoreClearAllItem.IsEnabled = ClearAllButton.IsEnabled;
        MoreTestPageItem.IsEnabled = !_busy && _selectedPrinter != null;
        LayoutToggleButton.IsEnabled = !_busy;
        SidebarToggleButton.IsEnabled = !_busy;
        MoreButton.IsEnabled = !_busy;
        TextToolToggle.IsChecked = _textToolActive;
        TextToolToggle.IsEnabled = editable;
        FinalPreviewCheck.IsChecked = _finalPreview;
        FinalPreviewCheck.IsEnabled = !_busy;
        PrintButton.ToolTip = _selectedPrinter == null ? "请先在底部选择打印机"
            : _finalPreview ? "按最终预览效果输出，提交前仍会确认（Ctrl+P）" : "检查并确认后提交打印（Ctrl+P）";
    }

    private void UpdatePrintableInfo()
    {
        if (_selectedPrinter == null) PrintableInfoText.Text = "未选择打印机";
        else if (_printableArea is { } pa) PrintableInfoText.Text = $"可打印区域：左 {pa.X:0.#} · 上 {pa.Y:0.#} · {pa.Width:0.#} × {pa.Height:0.#} mm";
        else PrintableInfoText.Text = "未读取到打印机边距：按整页可打印处理";
    }

    private void UpdateSummary()
    {
        if (_busy) return;
        StatusText.Text = BuildSummary();
        StatusDot.Background = (Brush)FindResource("AccentBrush");
    }

    private string BuildSummary()
    {
        string D(FrameState f)
        {
            if (f.Ticket != null)
            {
                string extra = f.Ticket.Kind == TicketKind.Pdf && f.Ticket.PageCount > 1 ? $"（第 {f.Ticket.PageIndex}/{f.Ticket.PageCount} 页）" : "";
                return f.Ticket.DisplayName + extra + (f.Texts.Count > 0 ? $" + {f.Texts.Count} 条文字" : "");
            }
            return f.Texts.Count > 0 ? $"{f.Texts.Count} 条文字" : "空";
        }
        return $"上框：{D(_state.Top)}　｜　下框：{D(_state.Bottom)}　｜　范围：{_range.DisplayName()}　｜　预览 {_zoom:0}%　｜　A4 纵向";
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusDot.Background = (Brush)FindResource(error ? "RoseBrush" : "AccentBrush");
    }

    // ---------- 选择与历史 ----------

    private TicketItem? SelectedTicket => _selFrame is 0 or 1 && !_selIsText ? _state.Frame(_selFrame).Ticket : null;
    private TextItem? SelectedText => _selFrame is 0 or 1 && _selIsText ? _state.Frame(_selFrame).Texts.FirstOrDefault(t => t.Id == _selTextId) : null;

    private void Select(int frame, bool isText, Guid textId)
    {
        FlushWheel();
        CommitTextEdit();
        CommitInlineTextEdit();
        _selFrame = frame; _selIsText = isText; _selTextId = textId;
        Page.SelFrame = _selFrame; Page.SelIsText = _selIsText; Page.SelTextId = _selTextId;
        Page.InvalidateVisual();
        RefreshPanels();
        UpdateToolbar();
        UpdateSummary();
        PositionOverlays();
    }

    private void WithTicket(Action<TicketItem> action)
    {
        var t = SelectedTicket;
        if (t == null) return;
        action(t);
    }

    private void WithText(Action<TextItem> action)
    {
        var t = SelectedText;
        if (t == null) return;
        action(t);
    }

    /// <summary>提交一次可撤销的修改：克隆 before → 执行修改 → 有实际变化才入历史并刷新。</summary>
    private bool Mutate(Action change, string? status = null)
    {
        if (_busy || _finalPreview) return false; // 最终预览自动锁定：任何编辑都不能改变已确认的输出。
        FlushWheel();
        CommitTextEdit();
        CommitInlineTextEdit();
        var before = _state.Clone();
        change();
        if (DocumentStateComparer.AreEquivalent(before, _state)) { RefreshPanels(); return false; }
        _history.Push(before);
        PruneSources();
        RefreshAll();
        if (status != null) SetStatus(status);
        return true;
    }

    private void Undo()
    {
        if (_busy || _finalPreview) return;
        FlushWheel(); CommitTextEdit();
        var s = _history.Undo(_state);
        if (s == null) { SetStatus("没有可撤销的操作。"); return; }
        _state = s;
        NormalizeSelection();
        RefreshAll();
        SetStatus("已撤销。");
    }

    private void Redo()
    {
        if (_busy || _finalPreview) return;
        FlushWheel(); CommitTextEdit();
        var s = _history.Redo(_state);
        if (s == null) { SetStatus("没有可恢复的操作。"); return; }
        _state = s;
        NormalizeSelection();
        RefreshAll();
        SetStatus("已恢复。");
    }

    private void NormalizeSelection()
    {
        if (_selFrame is 0 or 1)
        {
            var f = _state.Frame(_selFrame);
            if (_selIsText)
            {
                if (!f.Texts.Any(t => t.Id == _selTextId)) { _selFrame = -1; _selIsText = false; _selTextId = Guid.Empty; }
            }
            else if (f.Ticket == null) { _selFrame = -1; _selIsText = false; _selTextId = Guid.Empty; }
        }
        Page.SelFrame = _selFrame; Page.SelIsText = _selIsText; Page.SelTextId = _selTextId;
    }

    private void PruneSources()
    {
        var keep = _history.CollectReferencedSourceIds(_state);
        _store.Prune(keep);
        Page.InvalidateBitmaps();
    }

    private void FlushWheel()
    {
        if (!_wheelTimer.IsEnabled && _wheelBefore == null) return;
        _wheelTimer.Stop();
        var before = _wheelBefore;
        _wheelBefore = null;
        if (before == null) return;
        if (!DocumentStateComparer.AreEquivalent(before, _state))
        {
            _history.Push(before);
            UpdateToolbar();
        }
    }

    private void CommitTextEdit()
    {
        if (_textEditBefore == null) return;
        var before = _textEditBefore;
        _textEditBefore = null;
        if (!DocumentStateComparer.AreEquivalent(before, _state))
        {
            _history.Push(before);
            UpdateToolbar();
        }
    }

    // ---------- 工具状态 ----------

    private void SetTextTool(bool on)
    {
        if (on && (_finalPreview || _busy)) return;
        _textToolActive = on;
        Page.TextToolActive = on;
        TextToolToggle.IsChecked = on;
        Page.Cursor = on ? Cursors.Cross : null;
        Page.InvalidateVisual();
        if (on) SetStatus("文字工具：在上框或下框内点击要放置文字的位置（Esc 取消）。");
        else UpdateSummary();
    }

    private void SetFinalPreview(bool on)
    {
        if (on)
        {
            CommitInlineTextEdit();
            CommitTextEdit();
            FlushWheel();
            if (_drag != DragMode.None) FinishDrag(false);
            if (_textToolActive) SetTextTool(false);
            ClearDragHover();
            _layoutDrawerOpen = false;
            _sidebarOverlayOpen = false;
        }
        _finalPreview = on;
        FinalPreviewCheck.IsChecked = on;
        Page.FinalPreview = on;
        Page.IsHitTestVisible = !on;
        UpdateResponsiveLayout();
        RefreshAll();
        if (on) SetStatus("最终预览已自动锁定编辑：这里看到的就是将印出的效果。点“打印”直接按此效果输出；取消勾选“最终预览”或点右侧“返回编辑”可继续编辑。");
        else SetStatus("已返回编辑，可继续调整。");
    }

    private void SetZoom(double percent, bool fit)
    {
        _fitPreview = fit;
        _zoom = Math.Clamp(percent, PageView.MinZoom, PageView.MaxZoom);
        Page.SetZoom(_zoom);
        ZoomLabel.Text = $"{_zoom:0}%";
        FloatingZoomLabel.Text = $"{_zoom:0}%";
        UpdateSummary();
        Dispatcher.BeginInvoke(new Action(PositionOverlays), DispatcherPriority.Loaded);
    }

    private void ApplyFitZoom()
    {
        const double padding = 36; // 纸张外页面留白（内容 Grid Margin 18 × 2）
        double availW = PreviewScroll.ViewportWidth - padding, availH = PreviewScroll.ViewportHeight - padding;
        if (availW <= 80 || availH <= 80)
        {
            double dock = _sidebarOpen && !_isNarrow && !_finalPreview ? DockSidebarWidth : 0;
            availW = Math.Max(240, ActualWidth - dock - 16 - 24 - padding);
            availH = Math.Max(240, ActualHeight - 52 - 44 - 38 - 20 - 34 - padding);
        }
        double wDip = PaperLayout.A4WidthMm * 96.0 / 25.4 + PageView.PagePaddingDip * 2;
        double hDip = PaperLayout.A4HeightMm * 96.0 / 25.4 + PageView.PagePaddingDip * 2;
        double z = Math.Min(availW / wDip, availH / hDip) * 100.0;
        SetZoom(Math.Floor(z), true);
    }

    // ---------- 打印机 ----------

    private async Task RefreshPrintersAsync(bool selectSaved, bool announce)
    {
        IReadOnlyList<PrinterInfo> list;
        try { list = await Task.Run(PrinterService.GetPrinters); }
        catch { list = Array.Empty<PrinterInfo>(); }
        _printers.Clear();
        _printers.AddRange(list);
        _syncing = true;
        try
        {
            PrinterCombo.ItemsSource = null;
            PrinterCombo.ItemsSource = _printers;
            string? want = _selectedPrinter;
            if (selectSaved && !string.IsNullOrEmpty(_settings.LastPrinter)) want = _settings.LastPrinter;
            int idx = _printers.FindIndex(p => string.Equals(p.Name, want, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) idx = _printers.FindIndex(p => p.IsDefault);
            if (idx < 0 && _printers.Count > 0) idx = 0;
            PrinterCombo.SelectedIndex = idx;
        }
        finally { _syncing = false; }
        await OnPrinterSelectionChangedAsync(announce);
    }

    private async Task OnPrinterSelectionChangedAsync(bool announce)
    {
        var info = PrinterCombo.SelectedItem as PrinterInfo;
        _selectedPrinter = info?.Name;
        _printerProblem = PrinterService.CheckPrinterUsable(info);
        _printableArea = null;
        if (_selectedPrinter != null)
        {
            string name = _selectedPrinter;
            MmRect? area = null;
            try { area = await Task.Run(() => PrinterService.GetPrintableArea(name)); } catch { }
            if (_selectedPrinter != name) return;
            _printableArea = area;
        }
        RefreshAll();
        if (announce)
        {
            if (_printerProblem != null) SetStatus(_printerProblem, true);
            else if (_selectedPrinter != null) SetStatus("已选择打印机：" + _selectedPrinter + "。");
        }
    }

    private void PrinterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        _ = OnPrinterSelectionChangedAsync(false);
    }

    private void RangeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        _range = (PrintRange)Math.Max(0, RangeCombo.SelectedIndex);
        RefreshAll();
    }

    private void ColorComboPrint_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        _colorMode = ColorComboPrint.SelectedIndex == 1 ? PrintColorMode.Grayscale : PrintColorMode.Color;
        RefreshAll();
    }

    private void ApplyCopies()
    {
        if (_syncing) return;
        if (int.TryParse(CopiesBox.Text.Trim(), out int c) && c >= 1 && c <= 99)
        {
            _copies = c;
            CopiesBox.Text = c.ToString(CultureInfo.InvariantCulture);
            if (_finalPreview) RefreshPanels();
        }
        else
        {
            CopiesBox.Text = _copies.ToString(CultureInfo.InvariantCulture);
            SetStatus("份数请输入 1–99 之间的整数。", true);
        }
    }

    // ---------- 键盘 ----------

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_busy) return;
        bool editingText = Keyboard.FocusedElement is TextBoxBase;
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control);
        if (_inlineEditing && ReferenceEquals(Keyboard.FocusedElement, InlineTextBox))
        {
            // 就地编辑：Enter 提交，Shift+Enter 换行，Esc 取消；其余按键交给文本框。
            if (e.Key == Key.Escape) { CommitInlineTextEdit(true); e.Handled = true; }
            else if (e.Key == Key.Enter && !mods.HasFlag(ModifierKeys.Shift)) { CommitInlineTextEdit(false); e.Handled = true; }
            return;
        }
        if (e.Key == Key.Escape)
        {
            if (editingText) { Page.Focus(); e.Handled = true; return; }
            if (_drag != DragMode.None) { FinishDrag(false); e.Handled = true; return; }
            if (_textToolActive) { SetTextTool(false); e.Handled = true; return; }
            if (_layoutDrawerOpen) { SetLayoutDrawer(false); e.Handled = true; return; }
            if (_isNarrow && _sidebarOverlayOpen) { SetSidebarOverlay(false); e.Handled = true; return; }
            if (_selFrame >= 0) { Select(-1, false, Guid.Empty); e.Handled = true; }
            return;
        }
        if (editingText) return;
        if (_finalPreview)
        {
            // 最终预览已锁定编辑：只响应打印/导出，编辑类快捷键一律忽略。
            if (ctrl && e.Key == Key.P) { _ = PrintAsync(); e.Handled = true; }
            else if (ctrl && e.Key == Key.S) { _ = ExportPdfAsync(); e.Handled = true; }
            return;
        }
        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.O: _ = ImportFromDialogAsync(); e.Handled = true; return;
                case Key.V: _ = PasteAsync(); e.Handled = true; return;
                case Key.C: CopySelectedToOtherFrame(); e.Handled = true; return;
                case Key.P: _ = PrintAsync(); e.Handled = true; return;
                case Key.S: _ = ExportPdfAsync(); e.Handled = true; return;
                case Key.Z: if (mods.HasFlag(ModifierKeys.Shift)) Redo(); else Undo(); e.Handled = true; return;
                case Key.Y: Redo(); e.Handled = true; return;
            }
            return;
        }
        switch (e.Key)
        {
            case Key.Delete: DeleteSelected(); e.Handled = true; return;
            case Key.Left:
            case Key.Right:
            case Key.Up:
            case Key.Down:
                Nudge(e.Key, mods.HasFlag(ModifierKeys.Shift));
                e.Handled = true;
                return;
        }
    }

    private void Nudge(Key key, bool large)
    {
        double step = large ? 5.0 : 0.5;
        double dx = key == Key.Left ? -step : key == Key.Right ? step : 0;
        double dy = key == Key.Up ? -step : key == Key.Down ? step : 0;
        if (SelectedTicket is { } t) Mutate(() => { t.CenterXMm += dx; t.CenterYMm += dy; });
        else if (SelectedText is { } tx) Mutate(() => { tx.XMm += dx; tx.YMm += dy; });
    }

    // ---------- 窗口事件 ----------

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_settings.FirstRunCompleted)
        {
            var w = new FirstRunWindow(this);
            w.ShowDialog();
            _settings.FirstRunCompleted = true;
            try { _settingsService.Save(CaptureSettings()); } catch { }
        }
        RefreshAll();
        UpdateResponsiveLayout();
        await RefreshPrintersAsync(true, announce: false);
        if (_printers.Count == 0) SetStatus("未检测到打印机：仍可编辑并导出 PDF；连接或安装打印机后点“刷新”。");
        else if (_printerProblem != null) SetStatus(_printerProblem, true);
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            UpdateResponsiveLayout();
            if (_fitPreview) ApplyFitZoom();
            PositionOverlays();
        }), DispatcherPriority.Loaded);
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_busy)
        {
            e.Cancel = true;
            SetStatus("正在处理任务，请稍后再关闭。", true);
            return;
        }
        FlushWheel();
        CommitTextEdit();
        CommitInlineTextEdit();
        if (_outputs.HasPending(_state))
        {
            int r = ChoiceDialog.Ask(this, "还有未导出、未打印的排版", "关闭后当前排版会丢失（不会保存票据内容或路径）。", ("导出全部 PDF 后关闭", null), ("直接关闭", null), ("取消", null));
            if (r == 0) { e.Cancel = true; _ = ExportThenCloseAsync(); return; }
            if (r != 1) { e.Cancel = true; return; }
        }
        try { _settingsService.Save(CaptureSettings()); } catch { }
    }

    private async Task ExportThenCloseAsync()
    {
        if (await ExportPdfAsync(PrintRange.All)) Close();
    }

    // ---------- 小工具 ----------

    private AppSettings CaptureSettings()
    {
        var s = _settings.Clone();
        s.LastPrinter = _selectedPrinter ?? s.LastPrinter;
        s.CaptureFromLayout(_state.Layout);
        s.WindowMaximized = WindowState == WindowState.Maximized;
        Rect b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (b.Width >= MinWidth && b.Height >= MinHeight && !double.IsNaN(b.Left) && !double.IsInfinity(b.Left))
        {
            s.WindowLeft = b.Left; s.WindowTop = b.Top; s.WindowWidth = b.Width; s.WindowHeight = b.Height;
        }
        s.LayoutMode = "A4-Portrait-Dual";
        s.PaperOrientation = "Portrait";
        return s;
    }

    private static bool TryNum(string? s, out double v)
    {
        string t = (s ?? "").Trim();
        return double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out v)
            || double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.005;

    private static string FriendlyError(Exception ex) => ex switch
    {
        ImportException => ex.Message,
        FileNotFoundException => "找不到文件",
        UnauthorizedAccessException => "没有读取权限",
        IOException => "无法读取文件：" + ex.Message,
        _ => ex.Message,
    };

    private enum DragMode { None, MoveTicket, ScaleTicket, RotateTicket, MoveText }
}
