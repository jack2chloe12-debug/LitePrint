using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LitePrint.App.Controls;
using LitePrint.Core;

namespace LitePrint.App;

// 0.2.0：低分屏响应式布局、抽屉/浮层、选中对象胶囊工具条、就地文字编辑、磁吸与右键菜单。
public partial class MainWindow
{
    private bool _isNarrow;
    private bool _refitPending;
    private int _contextFrame = -1;
    private const double SnapThresholdMm = 2.0;

    // ---------- 响应式 ----------

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged || e.HeightChanged) UpdateResponsiveLayout();
    }

    private void UpdateResponsiveLayout()
    {
        if (SidebarBorder == null) return;
        double w = ActualWidth;
        _isNarrow = w < WideBreakpoint;
        if (!_isNarrow) _sidebarOverlayOpen = false; // 浮层只属于窄屏；放大后回归停靠状态
        bool locked = _finalPreview;

        // 属性栏：宽屏停靠（可收起）；窄屏自动隐藏，主动打开时以 320px 浮层盖在画布右侧。
        bool dockOpen = !_isNarrow && _sidebarOpen && !locked;
        bool overlayOpen = _isNarrow && _sidebarOverlayOpen && !locked;
        SidebarColumn.Width = new GridLength(dockOpen ? DockSidebarWidth : 0);
        SidebarBorder.Width = _isNarrow ? OverlaySidebarWidth : DockSidebarWidth;
        SidebarBorder.Visibility = dockOpen || overlayOpen ? Visibility.Visible : Visibility.Collapsed;
        SidebarBorder.Margin = _isNarrow ? new Thickness(0, 10, 10, 10) : new Thickness(0);
        SidebarBorder.BorderThickness = _isNarrow ? new Thickness(1, 1, 1, 3) : new Thickness(1, 0, 0, 0);
        SidebarBorder.CornerRadius = _isNarrow ? new CornerRadius(14) : new CornerRadius(0);
        Panel.SetZIndex(SidebarBorder, _isNarrow ? 20 : 0);
        SidebarToggleButton.Content = _isNarrow ? "属性" : (dockOpen ? "属性 ▾" : "属性 ▸");
        SidebarToggleButton.ToolTip = _isNarrow ? "打开属性面板（浮层，可关闭）" : (dockOpen ? "收起右侧属性面板" : "展开右侧属性面板");
        CollapseSidebarButton.Content = _isNarrow ? "关闭 ✕" : "收起 ›";
        CollapseSidebarButton.ToolTip = _isNarrow ? "关闭属性浮层" : "收起属性面板";

        // 页面与版式：独立浮层抽屉，默认隐藏。
        LayoutDrawer.Visibility = _layoutDrawerOpen && !locked ? Visibility.Visible : Visibility.Collapsed;
        LayoutDrawer.Width = Math.Min(336, Math.Max(280, w - 56));
        LayoutToggleButton.Content = _layoutDrawerOpen ? "⚙ 版式 ▾" : "⚙ 版式";

        // 窄屏把缩放收成画布右下角悬浮胶囊；宽屏放在底栏。
        bool narrowZoom = w < NarrowZoomBreakpoint;
        FloatingZoomPill.Visibility = narrowZoom && !locked ? Visibility.Visible : Visibility.Collapsed;
        BottomZoomPanel.Visibility = narrowZoom ? Visibility.Collapsed : Visibility.Visible;

        // 极窄宽度隐藏品牌文字，保证顶栏动作不被裁切。
        BrandTitle.Visibility = w < 860 ? Visibility.Collapsed : Visibility.Visible;

        FinalPreviewBanner.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;

        ScheduleRefit();
        PositionOverlays();
    }

    /// <summary>窗口 / 视口尺寸变化会分多次触发；合并到布局完成后再按最新视口重新适应，避免用旧视口算出过小比例。</summary>
    private void ScheduleRefit()
    {
        if (_refitPending) return;
        _refitPending = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _refitPending = false;
            if (_fitPreview && PreviewScroll.ViewportWidth > 80 && PreviewScroll.ViewportHeight > 80) ApplyFitZoom();
            PositionOverlays();
        }), DispatcherPriority.Loaded);
    }

    // ---------- 抽屉与浮层 ----------

    private void ToggleSidebar()
    {
        if (_busy || _finalPreview) return;
        _layoutDrawerOpen = false;
        if (_isNarrow)
        {
            _sidebarOverlayOpen = !_sidebarOverlayOpen;
            if (_sidebarOverlayOpen) _sidebarOpen = true; // 记住用户希望看到属性栏
        }
        else
        {
            _sidebarOpen = !_sidebarOpen;
        }
        UpdateResponsiveLayout();
    }

    private void SetSidebarOpen(bool open)
    {
        if (_isNarrow) _sidebarOverlayOpen = open; else _sidebarOpen = open;
        UpdateResponsiveLayout();
    }

    private void SetSidebarOverlay(bool open)
    {
        _sidebarOverlayOpen = open;
        UpdateResponsiveLayout();
    }

    private void SetLayoutDrawer(bool open)
    {
        if (_busy || _finalPreview) { _layoutDrawerOpen = false; UpdateResponsiveLayout(); return; }
        _layoutDrawerOpen = open;
        if (open)
        {
            _sidebarOverlayOpen = false;
            FillLayoutPanel();
        }
        UpdateResponsiveLayout();
    }

    /// <summary>悬浮工具条「精调」：确保属性栏可见（窄屏显示为浮层），不改选中对象。</summary>
    private void OpenDetailSidebar()
    {
        if (_busy || _finalPreview) return;
        _layoutDrawerOpen = false;
        if (_isNarrow) _sidebarOverlayOpen = true; else _sidebarOpen = true;
        UpdateResponsiveLayout();
    }

    // ---------- 浮层定位 ----------

    private static Rect HostRect(Point origin, Point topLeft, Size size)
        => new(origin.X + topLeft.X, origin.Y + topLeft.Y, size.Width, size.Height);

    private void PositionOverlays()
    {
        if (SidebarBorder == null || !IsLoaded) return;
        double hostW = PreviewOverlayHost.ActualWidth, hostH = PreviewOverlayHost.ActualHeight;
        if (hostW <= 0 || hostH <= 0) return;
        var origin = Page.TranslatePoint(new Point(0, 0), PreviewOverlayHost);
        double dip = Page.DipPerMm;
        bool editing = !_finalPreview && !_busy;
        bool dragging = _drag != DragMode.None;

        PositionFloatingToolbar(editing, dragging, origin, hostW, hostH, dip);
        PositionFrameChips(editing && !dragging && !_inlineEditing, origin, hostW, hostH, dip);
        if (_inlineEditing) PositionInlineEditor();
    }

    private void PositionFloatingToolbar(bool editing, bool dragging, Point origin, double hostW, double hostH, double dip)
    {
        if (FloatingToolbar == null) return;
        var ticket = SelectedTicket;
        var text = SelectedText;
        bool show = editing && !dragging && !_inlineEditing && _selFrame is 0 or 1 && (ticket != null || text != null);
        TicketPill.Visibility = ticket != null ? Visibility.Visible : Visibility.Collapsed;
        TextPill.Visibility = ticket == null && text != null ? Visibility.Visible : Visibility.Collapsed;
        FloatingToolbar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        // 同步文字胶囊状态（加粗 / 对齐 / 颜色点）。
        if (text != null)
        {
            PillBoldButton.Background = text.Bold ? (Brush)FindResource("BlueSoftBrush") : (Brush)FindResource("SurfaceBrush");
            PillBoldButton.Foreground = text.Bold ? (Brush)FindResource("BlueBrush") : (Brush)FindResource("InkBrush");
            PillAlignButton.Content = text.Align switch { TextAlign.Center => "居中", TextAlign.Right => "右对齐", _ => "左对齐" };
            foreach (var dot in _pillColorDots)
            {
                bool sel = dot.Tag is string hx && string.Equals(hx, text.ColorHex, StringComparison.OrdinalIgnoreCase);
                dot.BorderBrush = sel ? (Brush)FindResource("InkBrush") : Brushes.Transparent;
            }
        }

        double left, top, right, bottom;
        if (ticket != null)
        {
            var cs = ticket.GetCorners();
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var c in cs)
            {
                var p = Page.MmToDip(c);
                minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
            }
            left = origin.X + minX; right = origin.X + maxX; top = origin.Y + minY; bottom = origin.Y + maxY;
        }
        else if (text != null)
        {
            var b = TextLayout.GetBounds(text);
            var tl = Page.MmToDip(b.X, b.Y);
            left = origin.X + tl.X; top = origin.Y + tl.Y;
            right = left + b.Width * dip; bottom = top + b.Height * dip;
        }
        else return;

        // Measure 会包含 Margin：先清零再量，避免重复调用时位置漂移。
        FloatingToolbar.Margin = new Thickness(0);
        FloatingToolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = FloatingToolbar.DesiredSize.Width, h = FloatingToolbar.DesiredSize.Height;
        double x = (left + right) / 2 - w / 2;
        double y = top - h - 10;
        if (y < 6) y = bottom + 10; // 靠近顶部时自动反转到对象下方
        x = Math.Clamp(x, 8, Math.Max(8, hostW - w - 8));
        y = Math.Clamp(y, 6, Math.Max(6, hostH - h - 6));
        FloatingToolbar.Margin = new Thickness(x, y, 0, 0);
    }

    private void PositionFrameChips(bool show, Point origin, double hostW, double hostH, double dip)
    {
        var layout = _state.Layout;
        var r0 = layout.GetFrameBaseRect(0);
        var r1 = layout.GetFrameBaseRect(1);
        bool verticalOk = r1.Y - r0.Bottom >= 2.0; // 间距过小时分隔带按钮会盖住内容，改从「版式」抽屉操作

        TopClearChip.Visibility = show && _state.Top.HasContent ? Visibility.Visible : Visibility.Collapsed;
        if (TopClearChip.Visibility == Visibility.Visible)
        {
            var p = Page.MmToDip(r0.Right, r0.Y);
            TopClearChip.Margin = new Thickness(Math.Min(hostW - 32, origin.X + p.X - 30), origin.Y + p.Y + 6, 0, 0);
        }
        BottomClearChip.Visibility = show && _state.Bottom.HasContent ? Visibility.Visible : Visibility.Collapsed;
        if (BottomClearChip.Visibility == Visibility.Visible)
        {
            var p = Page.MmToDip(r1.Right, r1.Y);
            BottomClearChip.Margin = new Thickness(Math.Min(hostW - 32, origin.X + p.X - 30), origin.Y + p.Y + 6, 0, 0);
        }

        SwapDividerChip.Visibility = show && _state.HasAnyContent && verticalOk ? Visibility.Visible : Visibility.Collapsed;
        if (SwapDividerChip.Visibility == Visibility.Visible)
        {
            SwapDividerChip.Margin = new Thickness(0);
            SwapDividerChip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = SwapDividerChip.DesiredSize.Width, h = SwapDividerChip.DesiredSize.Height;
            double midY = (r0.Bottom + r1.Y) / 2.0;
            var p = Page.MmToDip(PaperLayout.A4WidthMm / 2.0, midY);
            double x = Math.Clamp(origin.X + p.X - w / 2, 8, Math.Max(8, hostW - w - 8));
            double y = Math.Clamp(origin.Y + p.Y - h / 2, 6, Math.Max(6, hostH - h - 6));
            SwapDividerChip.Margin = new Thickness(x, y, 0, 0);
        }
    }

    // ---------- 拖动吸附 ----------

    /// <summary>把对象中心磁吸到纸张水平中轴或所在打印框中心（阈值 ±2 mm）；Alt 关闭。返回是否吸附。</summary>
    private bool SnapCenterPoint(ref double cx, ref double cy, int frame, bool alt)
    {
        if (alt || frame is not (0 or 1)) return false;
        var r = _state.Layout.GetFrameBaseRect(frame);
        bool snapped = false;
        if (Math.Abs(cx - PaperLayout.A4WidthMm / 2.0) <= SnapThresholdMm)
        { cx = PaperLayout.A4WidthMm / 2.0; Page.SnapGuideXMm = cx; snapped = true; }
        else if (Math.Abs(cx - r.CenterX) <= SnapThresholdMm)
        { cx = r.CenterX; Page.SnapGuideXMm = cx; snapped = true; }
        if (Math.Abs(cy - r.CenterY) <= SnapThresholdMm)
        { cy = r.CenterY; Page.SnapGuideYMm = cy; snapped = true; }
        return snapped;
    }

    /// <summary>旋转吸附：非 Alt 时把角度吸到最近的 90° 倍数（±3° 内）。</summary>
    private static double SnapRotationAngle(double angle, bool alt, out bool snapped)
    {
        snapped = false;
        if (alt) return angle;
        double nearest = Math.Round(angle / 90.0) * 90.0;
        if (Math.Abs(angle - nearest) <= 3.0) { snapped = true; return nearest; }
        return angle;
    }

    // ---------- 文字胶囊快捷操作 ----------

    private void SetSelectedTextColor(string hex)
    {
        if (_finalPreview || _busy) return;
        var t = SelectedText; if (t == null) return;
        if (string.Equals(t.ColorHex, hex, StringComparison.OrdinalIgnoreCase)) return;
        Mutate(() => t.ColorHex = hex, "已更改文字颜色。");
        _settings.TextColorHex = hex;
    }

    private void AdjustSelectedFontSize(double delta)
    {
        if (_finalPreview || _busy) return;
        var t = SelectedText; if (t == null) return;
        double next = Math.Clamp(Math.Round((t.FontSizePt + delta) * 100.0) / 100.0, 6, 96);
        if (Math.Abs(next - t.FontSizePt) < 0.001) return;
        Mutate(() => t.FontSizePt = next, $"字号：{next:0.#} pt。");
        _settings.TextFontSizePt = next;
    }

    private void ToggleSelectedTextBold()
    {
        if (_finalPreview || _busy) return;
        var t = SelectedText; if (t == null) return;
        bool next = !t.Bold;
        Mutate(() => t.Bold = next, next ? "已加粗文字。" : "已取消文字加粗。");
        _settings.TextBold = next;
    }

    private void CycleSelectedTextAlign()
    {
        if (_finalPreview || _busy) return;
        var t = SelectedText; if (t == null) return;
        var next = (TextAlign)(((int)t.Align + 1) % 3);
        Mutate(() => t.Align = next, "对齐方式：" + (next == TextAlign.Center ? "居中" : next == TextAlign.Right ? "右对齐" : "左对齐") + "。");
        _settings.TextAlign = (int)next;
    }

    // ---------- 就地文字编辑 ----------

    private TextItem? CurrentInlineText()
        => _inlineEditing && _inlineFrame is 0 or 1
            ? _state.Frame(_inlineFrame).Texts.FirstOrDefault(t => t.Id == _inlineTextId)
            : null;

    private void BeginInlineTextEdit(int frame, Guid textId)
    {
        if (_finalPreview || _busy) return;
        CommitInlineTextEdit(false);
        var tx = frame is 0 or 1 ? _state.Frame(frame).Texts.FirstOrDefault(t => t.Id == textId) : null;
        if (tx == null) return;
        _inlineEditing = true;
        _inlineFrame = frame;
        _inlineTextId = textId;
        _inlineBefore = _state.Clone();
        _inlineOriginalText = tx.Text;
        InlineTextBox.Text = tx.Text;
        InlineEditorHost.Visibility = Visibility.Visible;
        PositionInlineEditor();
        PositionOverlays();
        SetStatus("正在就地编辑文字：Enter 确认，Shift+Enter 换行，Esc 取消。");
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_inlineEditing && CurrentInlineText() != null)
            {
                InlineTextBox.Focus();
                InlineTextBox.SelectAll();
            }
        }), DispatcherPriority.Input);
    }

    private static FontFamily InlineFamily(string family) => family switch
    {
        "等线" => new FontFamily("DengXian"),
        "黑体" => new FontFamily("SimHei"),
        "楷体" => new FontFamily("KaiTi"),
        "仿宋" => new FontFamily("FangSong"),
        "Arial" => new FontFamily("Arial"),
        _ => new FontFamily("DengXian"),
    };

    private void PositionInlineEditor()
    {
        if (!_inlineEditing) { InlineEditorHost.Visibility = Visibility.Collapsed; return; }
        var tx = CurrentInlineText();
        if (tx == null) { CommitInlineTextEdit(false); return; }
        double dip = Page.DipPerMm;
        InlineTextBox.FontFamily = InlineFamily(tx.FontFamily);
        InlineTextBox.FontSize = Math.Max(6, tx.FontSizePt * 25.4 / 72.0 * dip);
        InlineTextBox.FontWeight = tx.Bold ? FontWeights.Bold : FontWeights.Normal;
        try { InlineTextBox.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(tx.ColorHex)); }
        catch { InlineTextBox.Foreground = Brushes.Black; }
        var b = TextLayout.GetBounds(tx);
        var tl = Page.MmToDip(b.X, b.Y);
        var origin = Page.TranslatePoint(new Point(0, 0), PreviewOverlayHost);
        double wDip = Math.Max(6, b.Width * dip) + 20;
        InlineTextBox.Width = Math.Max(120, wDip);
        double hostW = PreviewOverlayHost.ActualWidth, hostH = PreviewOverlayHost.ActualHeight;
        double x = Math.Clamp(origin.X + tl.X - 4, 4, Math.Max(4, hostW - 140));
        double y = Math.Clamp(origin.Y + tl.Y - 4, 4, Math.Max(4, hostH - 44));
        InlineEditorHost.Margin = new Thickness(x, y, 0, 0);
    }

    private void InlineTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_inlineEditing) return;
        var tx = CurrentInlineText();
        if (tx == null) return;
        if (tx.Text == InlineTextBox.Text) return;
        tx.Text = InlineTextBox.Text;
        Page.InvalidateVisual();
        PositionInlineEditor();
        UpdateSummary();
    }

    private void InlineTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_inlineEditing) CommitInlineTextEdit(false);
    }

    /// <summary>结束就地编辑：Enter / 失焦提交；cancel=true 或 Esc 恢复原文。空文本提交时移除该文字对象。</summary>
    private void CommitInlineTextEdit(bool cancel = false)
    {
        if (!_inlineEditing) return;
        var before = _inlineBefore;
        int frame = _inlineFrame;
        Guid id = _inlineTextId;
        string original = _inlineOriginalText;
        bool hadFocus = InlineEditorHost.IsKeyboardFocusWithin;
        _inlineEditing = false;
        _inlineFrame = -1;
        _inlineTextId = Guid.Empty;
        _inlineBefore = null;
        InlineEditorHost.Visibility = Visibility.Collapsed;
        var tx = frame is 0 or 1 ? _state.Frame(frame).Texts.FirstOrDefault(t => t.Id == id) : null;
        if (cancel && tx != null) tx.Text = original;
        bool changed = before != null && !DocumentStateComparer.AreEquivalent(before, _state);
        if (changed)
        {
            if (!cancel && tx != null && string.IsNullOrEmpty(tx.Text))
            {
                _state.Frame(frame).Texts.Remove(tx);
                NormalizeSelection();
            }
            if (before != null) _history.Push(before);
            RefreshAll();
            SetStatus(cancel ? "已取消本次文字编辑。" : "已更新文字（可按 Ctrl+Z 撤销）。");
        }
        else
        {
            RefreshPanels();
            Page.InvalidateVisual();
            PositionOverlays();
        }
        if (hadFocus) Page.Focus();
    }

    // ---------- 右键菜单 ----------

    private void Page_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _contextFrame = -1;
        if (_busy || _finalPreview) { e.Handled = true; return; }
        if (_inlineEditing) CommitInlineTextEdit(false);
        var mm = Page.DipToMm(e.GetPosition(Page));
        for (int f = 1; f >= 0; f--)
        {
            var tx = HitText(mm, f, 1.5);
            if (tx != null) { Select(f, true, tx.Id); _contextFrame = f; return; }
        }
        var hit = HitTicket(mm);
        if (hit is { } h) { Select(h.Frame, false, Guid.Empty); _contextFrame = h.Frame; return; }
        _contextFrame = FrameAt(mm);
        if (_selFrame >= 0) Select(-1, false, Guid.Empty);
    }

    private void Page_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_busy || _finalPreview) { e.Handled = true; return; }
        Page.ContextMenu = BuildPageContextMenu();
    }

    private ContextMenu BuildPageContextMenu()
    {
        var cm = new ContextMenu();
        void Add(string header, Action action, bool enabled = true)
        {
            var mi = new MenuItem { Header = header, IsEnabled = enabled };
            mi.Click += (_, _) => action();
            cm.Items.Add(mi);
        }
        void Sep() { if (cm.Items.Count > 0) cm.Items.Add(new Separator()); }

        if (SelectedText is { } tx)
        {
            Add("就地编辑文字", () => BeginInlineTextEdit(_selFrame, tx.Id));
            Add("复制文字到另一框", CopyTextToOtherFrame);
            Sep();
            Add("字号 +1 pt", () => AdjustSelectedFontSize(1));
            Add(tx.Bold ? "取消加粗" : "加粗", ToggleSelectedTextBold);
            Add("切换对齐方式", CycleSelectedTextAlign);
            Sep();
            Add("删除文字", DeleteSelectedText);
        }
        else if (SelectedTicket is { } tk)
        {
            Add("顺时针旋转 90°", () => RotateTicket(90));
            Add("适应框", FitTicketFrame);
            Add("裁剪…", OpenCrop);
            Add("复制到另一框…", CopyTicketToOtherFrame);
            Add("替换票据…", () => _ = ReplaceTicketAsync());
            Sep();
            Add("打开属性精调", OpenDetailSidebar);
            Add("删除票据", DeleteSelectedTicket);
        }
        else
        {
            int frame = _contextFrame;
            if (frame is 0 or 1)
            {
                string name = frame == 0 ? "上框" : "下框";
                Add($"导入文件到{name}…", () => _ = ImportIntoFrameAsync(frame));
                Add($"粘贴图片到{name}", () => _ = PasteAsync(frame));
                if (_state.Frame(frame).HasContent)
                {
                    Sep();
                    Add($"清空{name}", () => ClearFrame(frame));
                }
                Sep();
            }
            Add("粘贴（Ctrl+V）", () => _ = PasteAsync());
            Add("上下框互换", SwapFrames, _state.HasAnyContent);
            Add("页面与版式…", () => SetLayoutDrawer(true));
            Add("全部清空", ClearAll, _state.HasAnyContent);
            Sep();
            Add("打印测试页", () => _ = PrintTestPageAsync(), _selectedPrinter != null);
        }
        return cm;
    }
}
