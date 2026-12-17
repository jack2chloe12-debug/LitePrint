using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LitePrint.App.Dialogs;
using LitePrint.App.Controls;
using LitePrint.Core;

namespace LitePrint.App;

public partial class MainWindow
{
    private TicketItem? _dragTicketBase;

    private sealed record ImportSource(string Name, byte[] Bytes, string? SourcePath, bool FromClipboard, ImportProbe Probe, int PageIndex);

    // ---------- 事件挂接 ----------

    private void WireEvents()
    {
        Loaded += Window_Loaded;
        Closing += Window_Closing;
        Closed += (_, _) => _store.Dispose();
        PreviewKeyDown += Window_PreviewKeyDown;
        DragEnter += Window_DragEnter;
        DragOver += Window_DragOver;
        DragLeave += Window_DragLeave;
        Drop += Window_Drop;

        ImportButton.Click += (_, _) => _ = ImportFromDialogAsync();
        UndoButton.Click += (_, _) => Undo();
        RedoButton.Click += (_, _) => Redo();
        TextToolToggle.Click += (_, _) => SetTextTool(TextToolToggle.IsChecked == true);
        // Checked/Unchecked 也接上：UIA TogglePattern 只改 IsChecked、不触发 Click。
        TextToolToggle.Checked += (_, _) => { if (!_textToolActive) SetTextTool(true); };
        TextToolToggle.Unchecked += (_, _) => { if (_textToolActive) SetTextTool(false); };
        ExportButton.Click += (_, _) => _ = ExportPdfAsync();
        PrintButton.Click += (_, _) => _ = PrintAsync();

        // 顶栏抽屉 / 更多菜单
        SidebarToggleButton.Click += (_, _) => ToggleSidebar();
        CollapseSidebarButton.Click += (_, _) => SetSidebarOpen(false);
        LayoutToggleButton.Click += (_, _) => SetLayoutDrawer(!_layoutDrawerOpen);
        CloseLayoutDrawerButton.Click += (_, _) => SetLayoutDrawer(false);
        OpenLayoutFromEmptyButton.Click += (_, _) => SetLayoutDrawer(true);
        MorePasteItem.Click += (_, _) => _ = PasteAsync();
        MoreSwapItem.Click += (_, _) => SwapFrames();
        MoreClearAllItem.Click += (_, _) => ClearAll();
        MoreTestPageItem.Click += (_, _) => _ = PrintTestPageAsync();
        TopNoticeDismissButton.Click += (_, _) => DismissTopNotice();

        // 画布悬浮胶囊工具条
        PillRotateButton.Click += (_, _) => RotateTicket(90);
        PillFitButton.Click += (_, _) => FitTicketFrame();
        PillCropButton.Click += (_, _) => OpenCrop();
        PillCopyButton.Click += (_, _) => CopyTicketToOtherFrame();
        PillReplaceButton.Click += (_, _) => _ = ReplaceTicketAsync();
        PillDeleteButton.Click += (_, _) => DeleteSelectedTicket();
        PillDetailButton.Click += (_, _) => OpenDetailSidebar();
        PillFontMinusButton.Click += (_, _) => AdjustSelectedFontSize(-1);
        PillFontPlusButton.Click += (_, _) => AdjustSelectedFontSize(1);
        PillBoldButton.Click += (_, _) => ToggleSelectedTextBold();
        PillAlignButton.Click += (_, _) => CycleSelectedTextAlign();
        PillCopyTextButton.Click += (_, _) => CopyTextToOtherFrame();
        PillDeleteTextButton.Click += (_, _) => DeleteSelectedText();
        PillTextDetailButton.Click += (_, _) => OpenDetailSidebar();

        // 框角清空 / 分隔带互换浮层按钮
        TopClearChip.Click += (_, _) => ClearFrame(0);
        BottomClearChip.Click += (_, _) => ClearFrame(1);
        SwapDividerChip.Click += (_, _) => SwapFrames();

        // 窗口尺度与浮层位置
        SizeChanged += Window_SizeChanged;
        InlineTextBox.TextChanged += InlineTextBox_TextChanged;
        InlineTextBox.LostKeyboardFocus += InlineTextBox_LostKeyboardFocus;

        Page.MouseLeftButtonDown += Page_MouseLeftButtonDown;
        Page.MouseMove += Page_MouseMove;
        Page.MouseLeftButtonUp += Page_MouseLeftButtonUp;
        Page.PreviewMouseWheel += Page_PreviewMouseWheel;
        Page.LostMouseCapture += Page_LostMouseCapture;
        Page.MouseLeave += Page_MouseLeave;
        Page.PreviewMouseRightButtonDown += Page_PreviewMouseRightButtonDown;
        Page.ContextMenuOpening += Page_ContextMenuOpening;
        PreviewScroll.SizeChanged += (_, _) => { UpdateResponsiveLayout(); PositionOverlays(); };
        PreviewScroll.ScrollChanged += (_, _) => PositionOverlays();
        FinalPreviewCheck.Click += (_, _) => SetFinalPreview(FinalPreviewCheck.IsChecked == true);
        FinalPreviewCheck.Checked += (_, _) => { if (!_finalPreview) SetFinalPreview(true); };
        FinalPreviewCheck.Unchecked += (_, _) => { if (_finalPreview) SetFinalPreview(false); };
        ReturnToEditButton.Click += (_, _) => SetFinalPreview(false);

        WidthBox.LostKeyboardFocus += (_, _) => ApplyWidth(WidthBox);
        WidthBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyWidth(WidthBox); Page.Focus(); e.Handled = true; } };
        HeightBox.LostKeyboardFocus += (_, _) => ApplyHeight(HeightBox);
        HeightBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyHeight(HeightBox); Page.Focus(); e.Handled = true; } };
        ScaleBox.LostKeyboardFocus += (_, _) => ApplyScale(ScaleBox);
        ScaleBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyScale(ScaleBox); Page.Focus(); e.Handled = true; } };
        AngleBox.LostKeyboardFocus += (_, _) => ApplyAngle(AngleBox);
        AngleBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyAngle(AngleBox); Page.Focus(); e.Handled = true; } };

        FitFrameButton.Click += (_, _) => FitTicketFrame();
        FitWidthButton.Click += (_, _) => FitTicketWidth();
        FitHeightButton.Click += (_, _) => FitTicketHeight();
        OriginalSizeButton.Click += (_, _) => OriginalSizeTicket();
        RotateCcwButton.Click += (_, _) => RotateTicket(-90);
        RotateCwButton.Click += (_, _) => RotateTicket(90);
        Rotate180Button.Click += (_, _) => RotateTicket(180);
        RotateResetButton.Click += (_, _) => ResetTicketRotation();
        CropButton.Click += (_, _) => OpenCrop();
        RestoreCropButton.Click += (_, _) => RestoreTicketContent();
        AlignLeftButton.Click += (_, _) => AlignTicket(0);
        AlignCenterHButton.Click += (_, _) => AlignTicket(1);
        AlignRightButton.Click += (_, _) => AlignTicket(2);
        AlignTopButton.Click += (_, _) => AlignTicket(3);
        AlignCenterVButton.Click += (_, _) => AlignTicket(4);
        AlignBottomButton.Click += (_, _) => AlignTicket(5);
        CopyTicketButton.Click += (_, _) => CopyTicketToOtherFrame();
        ReplaceTicketButton.Click += (_, _) => _ = ReplaceTicketAsync();
        DeleteTicketButton.Click += (_, _) => DeleteSelectedTicket();

        TextContentBox.TextChanged += TextContentBox_TextChanged;
        FontCombo.SelectionChanged += FontCombo_SelectionChanged;
        FontSizeBox.LostKeyboardFocus += (_, _) => ApplyFontSize(FontSizeBox);
        FontSizeBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyFontSize(FontSizeBox); Page.Focus(); e.Handled = true; } };
        ColorCombo.SelectionChanged += ColorCombo_SelectionChanged;
        AlignCombo.SelectionChanged += AlignCombo_SelectionChanged;
        BoldCheck.Click += BoldCheck_Click;
        BoldCheck.Checked += BoldCheck_Click;
        BoldCheck.Unchecked += BoldCheck_Click;
        CopyTextButton.Click += (_, _) => CopyTextToOtherFrame();
        DeleteTextButton.Click += (_, _) => DeleteSelectedText();

        ApplyMarginsButton.Click += (_, _) => ApplyMargins();
        ResetMarginsButton.Click += (_, _) => ResetMargins();
        foreach (var box in new[] { MLBox, MRBox, MTBox, MBBox, GapBox })
        {
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyMargins(); Page.Focus(); e.Handled = true; } };
        }
        AutoTrimCheck.Click += LayoutCheck_Click;
        ShowBorderCheck.Click += LayoutCheck_Click;
        ShowCutLineCheck.Click += LayoutCheck_Click;
        foreach (var cb in new[] { AutoTrimCheck, ShowBorderCheck, ShowCutLineCheck })
        {
            cb.Checked += LayoutCheck_Click;
            cb.Unchecked += LayoutCheck_Click;
        }
        ShowCheckPromptCheck.Click += ShowCheckPromptCheck_Click;
        ShowCheckPromptCheck.Checked += ShowCheckPromptCheck_Click;
        ShowCheckPromptCheck.Unchecked += ShowCheckPromptCheck_Click;
        SwapFramesButton.Click += (_, _) => SwapFrames();
        ClearTopButton.Click += (_, _) => ClearFrame(0);
        ClearBottomButton.Click += (_, _) => ClearFrame(1);
        ClearAllButton.Click += (_, _) => ClearAll();

        PrinterCombo.SelectionChanged += PrinterCombo_SelectionChanged;
        RefreshPrintersButton.Click += async (_, _) =>
        {
            if (_busy) return;
            await RefreshPrintersAsync(false, true);
            if (_printers.Count == 0) SetStatus("未检测到打印机：仍可编辑并导出 PDF；连接或安装打印机后点“刷新”。");
        };
        PrinterSettingsButton.Click += PrinterSettingsButton_Click;
        CopiesBox.LostKeyboardFocus += (_, _) => ApplyCopies();
        CopiesBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyCopies(); Page.Focus(); e.Handled = true; } };
        RangeCombo.SelectionChanged += RangeCombo_SelectionChanged;
        ColorComboPrint.SelectionChanged += ColorComboPrint_SelectionChanged;
        ZoomOutButton.Click += (_, _) => ZoomStep(1 / 1.15);
        ZoomInButton.Click += (_, _) => ZoomStep(1.15);
        FitWindowButton.Click += (_, _) => ApplyFitZoom();
        FloatZoomOutButton.Click += (_, _) => ZoomStep(1 / 1.15);
        FloatZoomInButton.Click += (_, _) => ZoomStep(1.15);
        FloatFitButton.Click += (_, _) => ApplyFitZoom();
        _wheelTimer.Tick += WheelTimer_Tick;
    }

    // ---------- 画布鼠标交互 ----------

    private static double Dist(MmPoint a, MmPoint b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private int FrameAt(MmPoint mm)
    {
        for (int f = 0; f < 2; f++)
        {
            var r = _state.Layout.GetFrameBaseRect(f);
            if (mm.X >= r.X && mm.X <= r.Right && mm.Y >= r.Y && mm.Y <= r.Bottom) return f;
        }
        return -1;
    }

    private TextItem? HitText(MmPoint mm, int frame, double tolMm)
    {
        var f = _state.Frame(frame);
        for (int i = f.Texts.Count - 1; i >= 0; i--)
        {
            var t = f.Texts[i];
            if (string.IsNullOrWhiteSpace(t.Text)) continue;
            if (TextLayout.ContainsPoint(t, mm, tolMm)) return t;
        }
        return null;
    }

    private (int Frame, TicketItem Ticket)? HitTicket(MmPoint mm)
    {
        for (int f = 1; f >= 0; f--)
        {
            var t = _state.Frame(f).Ticket;
            if (t != null && t.ContainsPoint(mm)) return (f, t);
        }
        return null;
    }

    private void Page_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_busy || _finalPreview) return;
        // 0) 空框内的「导入文件 / 粘贴图片」按钮
        if (e.ClickCount == 1 && Page.TryHitEmptyButton(e.GetPosition(Page), out int btnFrame, out bool pasteButton))
        {
            if (pasteButton) _ = PasteAsync(btnFrame); else _ = ImportIntoFrameAsync(btnFrame);
            e.Handled = true;
            return;
        }
        if (_inlineEditing) CommitInlineTextEdit(false);
        Page.Focus();
        var mm = Page.DipToMm(e.GetPosition(Page));
        if (e.ClickCount == 2)
        {
            if (_drag != DragMode.None) FinishDrag(true);
            HandleDoubleClick(mm);
            e.Handled = true;
            return;
        }
        if (_textToolActive) { PlaceTextAt(mm); e.Handled = true; return; }

        // 1) 已选票据的手柄：旋转 / 四角等比缩放
        if (SelectedTicket is { } sel)
        {
            double tol = 8.0 / Page.DipPerMm;
            if (Dist(mm, sel.GetRotateHandleMm()) <= tol)
            {
                _dragBefore = _state.Clone();
                _dragStartRotation = sel.RotationDegrees;
                _dragStartCenterX = sel.CenterXMm; _dragStartCenterY = sel.CenterYMm;
                _dragStartAngle = Math.Atan2(mm.Y - sel.CenterYMm, mm.X - sel.CenterXMm) * 180.0 / Math.PI;
                _drag = DragMode.RotateTicket;
                Page.CaptureMouse();
                PositionOverlays();
                e.Handled = true;
                SetStatus("拖动旋转手柄：围绕票据中心自由旋转；接近 90° 倍数 ±3° 会自动吸附（按住 Alt 临时关闭；Esc 取消本次拖动）。");
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                if (Dist(mm, sel.GetCorner(i)) <= tol)
                {
                    var opp = sel.GetCorner((i + 2) % 4);
                    _dragBefore = _state.Clone();
                    _dragTicketBase = sel.Clone();
                    _dragCorner = i;
                    _dragAnchorX = opp.X; _dragAnchorY = opp.Y;
                    _dragDiagLen = Math.Max(0.001, Dist(mm, opp));
                    _drag = DragMode.ScaleTicket;
                    Page.CaptureMouse();
                    PositionOverlays();
                    e.Handled = true;
                    SetStatus("拖动角点：以对角为锚点等比例缩放（Esc 取消本次拖动）。");
                    return;
                }
            }
        }

        // 2) 文字（后绘制的在上层）
        for (int f = 1; f >= 0; f--)
        {
            var tx = HitText(mm, f, 1.5);
            if (tx != null)
            {
                if (_selFrame != f || !_selIsText || _selTextId != tx.Id) Select(f, true, tx.Id);
                _dragBefore = _state.Clone();
                _dragStartMm = mm;
                _dragTextStartX = tx.XMm; _dragTextStartY = tx.YMm;
                _drag = DragMode.MoveText;
                Page.CaptureMouse();
                PositionOverlays();
                e.Handled = true;
                return;
            }
        }

        // 3) 票据
        var hit = HitTicket(mm);
        if (hit is { } h)
        {
            if (_selFrame != h.Frame || _selIsText) Select(h.Frame, false, Guid.Empty);
            var t = h.Ticket;
            _dragBefore = _state.Clone();
            _dragStartMm = mm;
            _dragStartCenterX = t.CenterXMm; _dragStartCenterY = t.CenterYMm;
            _drag = DragMode.MoveTicket;
            Page.CaptureMouse();
            PositionOverlays();
            e.Handled = true;
            return;
        }

        // 4) 空白处：取消选择
        if (_selFrame >= 0) Select(-1, false, Guid.Empty);
    }

    private void Page_MouseMove(object sender, MouseEventArgs e)
    {
        if (_busy) return;
        var mm = Page.DipToMm(e.GetPosition(Page));
        if (_drag == DragMode.None) { UpdateHoverCursor(mm); return; }
        if (!Page.IsMouseCaptured) return;
        switch (_drag)
        {
            case DragMode.MoveTicket:
                {
                    var t = SelectedTicket; if (t == null) { FinishDrag(false); return; }
                    double nx = _dragStartCenterX + (mm.X - _dragStartMm.X);
                    double ny = _dragStartCenterY + (mm.Y - _dragStartMm.Y);
                    Page.SnapGuideXMm = null; Page.SnapGuideYMm = null;
                    bool snapped = SnapCenterPoint(ref nx, ref ny, _selFrame, Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
                    t.CenterXMm = nx; t.CenterYMm = ny;
                    UpdateLiveFields(); Page.InvalidateVisual();
                    SetStatus($"移动中：中心 X {t.CenterXMm:0.0} · Y {t.CenterYMm:0.0} mm{(snapped ? " · 已吸附居中" : "")}（按住 Alt 可临时关闭吸附，Esc 取消本次拖动）");
                    break;
                }
            case DragMode.ScaleTicket:
                {
                    var t = SelectedTicket; if (t == null || _dragTicketBase == null) { FinishDrag(false); return; }
                    var anchor = new MmPoint(_dragAnchorX, _dragAnchorY);
                    double factor = Math.Max(0.02, Dist(mm, anchor) / _dragDiagLen);
                    var probe = _dragTicketBase.Clone();
                    probe.ScaleAround(anchor, factor);
                    t.WidthMm = probe.WidthMm; t.HeightMm = probe.HeightMm;
                    t.CenterXMm = probe.CenterXMm; t.CenterYMm = probe.CenterYMm;
                    UpdateLiveFields(); Page.InvalidateVisual();
                    SetStatus($"缩放中：{t.WidthMm:0.0} × {t.HeightMm:0.0} mm" + (t.ScalePercent is { } sp ? $" · {sp:0.#}%" : ""));
                    break;
                }
            case DragMode.RotateTicket:
                {
                    var t = SelectedTicket; if (t == null) { FinishDrag(false); return; }
                    double ang = Math.Atan2(mm.Y - _dragStartCenterY, mm.X - _dragStartCenterX) * 180.0 / Math.PI;
                    double next = SnapRotationAngle(_dragStartRotation + (ang - _dragStartAngle), Keyboard.Modifiers.HasFlag(ModifierKeys.Alt), out bool rotSnapped);
                    t.SetRotation(next);
                    UpdateLiveFields(); Page.InvalidateVisual();
                    SetStatus($"旋转中：{t.RotationDegrees:0.#}°{(rotSnapped ? " · 已吸附 90° 倍数" : "")}（按住 Alt 可临时关闭吸附，Esc 取消本次拖动）");
                    break;
                }
            case DragMode.MoveText:
                {
                    var tx = SelectedText; if (tx == null) { FinishDrag(false); return; }
                    // 文字以可见文字块的中心参与居中吸附（X/Y 是文字块左上角，不是中心）。
                    var tb = TextLayout.GetBounds(tx);
                    double offX = tb.CenterX - tx.XMm, offY = tb.CenterY - tx.YMm;
                    double cx = _dragTextStartX + offX + (mm.X - _dragStartMm.X);
                    double cy = _dragTextStartY + offY + (mm.Y - _dragStartMm.Y);
                    Page.SnapGuideXMm = null; Page.SnapGuideYMm = null;
                    bool snappedText = SnapCenterPoint(ref cx, ref cy, _selFrame, Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
                    tx.XMm = cx - offX; tx.YMm = cy - offY;
                    Page.InvalidateVisual();
                    SetStatus($"移动文字：中心 X {cx:0.0} · Y {cy:0.0} mm{(snappedText ? " · 已吸附居中" : "")}（按住 Alt 可临时关闭吸附，Esc 取消本次拖动）");
                    break;
                }
        }
        e.Handled = true;
    }

    private void Page_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag != DragMode.None) { FinishDrag(true); e.Handled = true; }
    }

    private void Page_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_drag != DragMode.None) FinishDrag(true);
    }

    private void Page_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_drag == DragMode.None && !_textToolActive && Page.Cursor != Cursors.Arrow) Page.Cursor = Cursors.Arrow;
    }

    private void FinishDrag(bool commit)
    {
        if (_drag == DragMode.None) return;
        var before = _dragBefore; var mode = _drag;
        _drag = DragMode.None; _dragBefore = null; _dragTicketBase = null;
        Page.SnapGuideXMm = null; Page.SnapGuideYMm = null;
        if (Page.IsMouseCaptured) Page.ReleaseMouseCapture();
        if (before == null) { PositionOverlays(); return; }
        if (!commit)
        {
            if (!DocumentStateComparer.AreEquivalent(before, _state))
            {
                _state = before;
                NormalizeSelection();
                RefreshAll();
                SetStatus("已取消本次拖动，恢复到拖动前的状态。");
            }
            else { RefreshPanels(); Page.InvalidateVisual(); PositionOverlays(); }
            return;
        }
        if (DocumentStateComparer.AreEquivalent(before, _state)) { RefreshPanels(); Page.InvalidateVisual(); PositionOverlays(); return; }
        _history.Push(before);
        PruneSources();
        RefreshAll();
        SetStatus(mode switch
        {
            DragMode.MoveTicket => "已移动票据（可按 Ctrl+Z 撤销）。",
            DragMode.ScaleTicket => "已等比例缩放票据（可按 Ctrl+Z 撤销）。",
            DragMode.RotateTicket => "已旋转票据（可按 Ctrl+Z 撤销）。",
            DragMode.MoveText => "已移动文字（可按 Ctrl+Z 撤销）。",
            _ => "已完成。",
        });
    }

    private void UpdateHoverCursor(MmPoint mm)
    {
        if (_textToolActive) { if (Page.Cursor != Cursors.Cross) Page.Cursor = Cursors.Cross; return; }
        if (!_finalPreview && Page.TryHitEmptyButton(Page.MmToDip(mm), out _, out _))
        {
            if (!ReferenceEquals(Page.Cursor, Cursors.Hand)) Page.Cursor = Cursors.Hand;
            return;
        }
        Cursor c = Cursors.Arrow;
        if (SelectedTicket is { } sel)
        {
            double tol = 8.0 / Page.DipPerMm;
            if (Dist(mm, sel.GetRotateHandleMm()) <= tol) c = Cursors.Hand;
            else
            {
                for (int i = 0; i < 4; i++)
                    if (Dist(mm, sel.GetCorner(i)) <= tol) { c = Cursors.SizeNWSE; break; }
            }
        }
        if (c == Cursors.Arrow)
        {
            bool hit = false;
            for (int f = 1; f >= 0 && !hit; f--)
            {
                if (HitText(mm, f, 1.5) != null) hit = true;
                else if (_state.Frame(f).Ticket?.ContainsPoint(mm) == true) hit = true;
            }
            c = hit ? Cursors.SizeAll : Cursors.Arrow;
        }
        if (!ReferenceEquals(Page.Cursor, c)) Page.Cursor = c;
    }

    private void HandleDoubleClick(MmPoint mm)
    {
        for (int f = 1; f >= 0; f--)
        {
            var tx = HitText(mm, f, 1.5);
            if (tx != null)
            {
                Select(f, true, tx.Id);
                BeginInlineTextEdit(f, tx.Id);
                return;
            }
        }
        if (HitTicket(mm) != null) return;
        int frame = FrameAt(mm);
        if (frame >= 0 && _state.Frame(frame).Ticket == null) _ = ImportIntoFrameAsync(frame);
    }

    private void PlaceTextAt(MmPoint mm)
    {
        int frame = FrameAt(mm);
        if (frame < 0) { SetStatus("请在打印框（上框或下框）内点击放置文字。", true); return; }
        string hex = ColorHexes.FirstOrDefault(h => string.Equals(h, _settings.TextColorHex, StringComparison.OrdinalIgnoreCase)) ?? ColorHexes[0];
        var text = new TextItem
        {
            Text = "双击编辑文字",
            XMm = Math.Clamp(mm.X, 0, PaperLayout.A4WidthMm - 6),
            YMm = Math.Clamp(mm.Y, 0, PaperLayout.A4HeightMm - 4),
            FontFamily = FontCatalog.Resolve(_settings.TextFontFamily).Family,
            FontSizePt = _settings.TextFontSizePt,
            ColorHex = hex,
            Bold = _settings.TextBold,
            Align = (TextAlign)Math.Clamp(_settings.TextAlign, 0, 2),
        };
        SetTextTool(false);
        if (Mutate(() => _state.Frame(frame).Texts.Add(text)))
        {
            Select(frame, true, text.Id);
            BeginInlineTextEdit(frame, text.Id);
            SetStatus("已添加文字：直接输入内容，Enter 确认，Shift+Enter 换行，Esc 取消。");
        }
    }

    // ---------- 滚轮 ----------

    private void Page_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_busy || _finalPreview) return;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        int notches = e.Delta / 120;
        if (notches == 0) notches = e.Delta > 0 ? 1 : -1;
        if (ctrl || SelectedTicket == null)
        {
            double target = Math.Clamp(_zoom * Math.Pow(1.12, notches), PageView.MinZoom, PageView.MaxZoom);
            if (Math.Abs(target - _zoom) > 0.01) ZoomPreviewAt(target, e.GetPosition(Page));
            e.Handled = true;
            return;
        }
        var t = SelectedTicket;
        var anchor = Page.DipToMm(e.GetPosition(Page));
        if (_wheelBefore == null) _wheelBefore = _state.Clone();
        _wheelTimer.Stop();
        _wheelTimer.Start();
        t.ScaleAround(anchor, Math.Pow(1.1, notches));
        UpdateLiveFields();
        Page.InvalidateVisual();
        SetStatus($"滚轮缩放：{(t.ScalePercent is { } sp ? sp.ToString("0.#") + "%" : "尺寸未确定")}（{t.WidthMm:0.0} × {t.HeightMm:0.0} mm，以鼠标位置为锚点；停止滚动后合并为一步撤销）");
        e.Handled = true;
    }

    private void WheelTimer_Tick(object? sender, EventArgs e)
    {
        _wheelTimer.Stop();
        var before = _wheelBefore;
        _wheelBefore = null;
        if (before == null) return;
        if (!DocumentStateComparer.AreEquivalent(before, _state))
        {
            _history.Push(before);
            PruneSources();
            RefreshAll();
            if (SelectedTicket is { } t)
                SetStatus($"已缩放到 {(t.ScalePercent is { } sp ? sp.ToString("0.#") + "%" : "尺寸未确定")}（{t.WidthMm:0.0} × {t.HeightMm:0.0} mm）。连续滚轮缩放已合并为一步撤销。");
        }
        else RefreshPanels();
    }

    private void ZoomPreviewAt(double newZoom, Point pagePoint)
    {
        _fitPreview = false;
        var oldInScroll = Page.TranslatePoint(pagePoint, PreviewScroll);
        var mmAnchor = Page.DipToMm(pagePoint);
        SetZoom(newZoom, false);
        Page.UpdateLayout();
        var newInScroll = Page.TranslatePoint(Page.MmToDip(mmAnchor), PreviewScroll);
        PreviewScroll.ScrollToHorizontalOffset(PreviewScroll.HorizontalOffset + (newInScroll.X - oldInScroll.X));
        PreviewScroll.ScrollToVerticalOffset(PreviewScroll.VerticalOffset + (newInScroll.Y - oldInScroll.Y));
    }

    private void ZoomStep(double factor)
    {
        double target = Math.Clamp(Math.Round(_zoom * factor), PageView.MinZoom, PageView.MaxZoom);
        if (Math.Abs(target - _zoom) < 0.01) return;
        SetZoom(target, false);
    }

    // ---------- 导入 ----------

    private int PreferredFrameForSingle()
    {
        if (!_state.Top.HasContent) return 0;
        if (!_state.Bottom.HasContent) return 1;
        if (_selFrame is 0 or 1) return _selFrame;
        return 0;
    }

    private async Task ImportFromDialogAsync()
    {
        if (_busy || _finalPreview) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入票据（PDF / JPG / PNG，一次最多两份）",
            Filter = "支持的票据 (*.pdf;*.jpg;*.jpeg;*.png)|*.pdf;*.jpg;*.jpeg;*.png|所有文件 (*.*)|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        await ImportFilesAsync(null, dlg.FileNames);
    }

    private async Task ImportIntoFrameAsync(int frame)
    {
        if (_busy || _finalPreview) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"导入到{(frame == 0 ? "上框" : "下框")}（PDF / JPG / PNG）",
            Filter = "支持的票据 (*.pdf;*.jpg;*.jpeg;*.png)|*.pdf;*.jpg;*.jpeg;*.png|所有文件 (*.*)|*.*",
            Multiselect = false,
        };
        if (dlg.ShowDialog(this) != true) return;
        await ImportFilesAsync(frame, dlg.FileNames);
    }

    private async Task ImportFilesAsync(int? targetFrame, IReadOnlyList<string> paths)
    {
        if (_busy || _finalPreview) return;
        if (paths.Count == 0) return;
        if (paths.Count > 2)
        {
            MessageBox.Show(this, $"一次最多导入两份文件（当前选择了 {paths.Count} 份）。请重新选择。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Information);
            SetStatus("一次最多导入两份文件。", true);
            return;
        }
        FlushWheel(); CommitTextEdit(); CommitInlineTextEdit();
        _busy = true;
        UpdateToolbar();
        SetStatus("正在读取文件…");
        try { await ReadFilesAsync(targetFrame, paths); }
        finally { _busy = false; UpdateToolbar(); }
    }

    private async Task ReadFilesAsync(int? targetFrame, IReadOnlyList<string> paths)
    {
        var loaded = new List<(string Path, byte[] Bytes, string Name)>();
        foreach (var p in paths)
        {
            try
            {
                string name = System.IO.Path.GetFileName(p);
                if (string.IsNullOrWhiteSpace(name)) name = p;
                byte[] bytes = await Task.Run(() => File.ReadAllBytes(p));
                loaded.Add((p, bytes, name));
            }
            catch (Exception ex)
            {
                SetStatus("导入失败：" + FriendlyError(ex) + "。现有排版没有变化。", true);
                MessageBox.Show(this, $"「{p}」读取失败：{FriendlyError(ex)}\n\n现有排版没有变化。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        var probes = new List<ImportProbe>();
        foreach (var f in loaded)
        {
            try { probes.Add(await Task.Run(() => _import.Probe(f.Bytes))); }
            catch (Exception ex)
            {
                SetStatus($"「{f.Name}」无法导入：{FriendlyError(ex)}。现有排版没有变化。", true);
                MessageBox.Show(this, $"「{f.Name}」无法导入：{FriendlyError(ex)}\n\n现有排版没有变化。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        int[] frames;
        if (loaded.Count == 2) frames = new[] { 0, 1 };
        else if (targetFrame is 0 or 1) frames = new[] { targetFrame.Value };
        else frames = new[] { PreferredFrameForSingle() };

        var sources = new List<ImportSource>();
        for (int i = 0; i < loaded.Count; i++)
        {
            var probe = probes[i];
            int page = 1;
            if (probe.Kind == TicketKind.Pdf && probe.PageCount > 1)
            {
                var picker = new PdfPagePickerWindow(this, loaded[i].Bytes, loaded[i].Name, probe.PageCount);
                if (picker.ShowDialog() != true)
                {
                    SetStatus("已取消选择 PDF 页码，本次没有导入，现有排版没有变化。");
                    return;
                }
                page = picker.SelectedPage;
            }
            sources.Add(new ImportSource(loaded[i].Name, loaded[i].Bytes, loaded[i].Path, false, probe, page));
        }
        await CommitImportAsync(sources, frames);
    }

    private async Task<bool> CommitImportAsync(IReadOnlyList<ImportSource> sources, int[] frames)
    {
        CommitInlineTextEdit();
        var occupied = new List<string>();
        for (int i = 0; i < sources.Count; i++)
        {
            var existing = _state.Frame(frames[i]).Ticket;
            if (existing != null) occupied.Add($"{(frames[i] == 0 ? "上框" : "下框")}已有「{existing.DisplayName}」");
        }
        if (occupied.Count > 0)
        {
            int r = ChoiceDialog.Ask(this, "替换已有票据", string.Join("；", occupied) + "。导入的新票据会替换它们（框内文字保留，可用 Ctrl+Z 撤销）。", ("替换", null), ("取消", null));
            if (r != 0) { SetStatus("已取消导入，现有排版没有变化。"); return false; }
        }
        var plan = new List<(ImportSource Src, int Frame, MmRect Usable, bool AutoTrim)>();
        for (int i = 0; i < sources.Count; i++)
            plan.Add((sources[i], frames[i], _state.Layout.GetUsableRect(frames[i], _printableArea), _state.Layout.AutoTrim));
        SetStatus("正在导入…");
        double pixelsPerMm = Page.ScreenPixelsPerMm;
        var previews = new List<(PageView.PreviewKey Key, BitmapSource Image)>();
        var tickets = new List<TicketItem>();
        try
        {
            await Task.Run(() =>
            {
                foreach (var p in plan)
                {
                    try
                    {
                        var t = _import.CreateTicket(p.Src.Bytes, p.Src.Name, p.Src.Probe.Kind, p.Src.PageIndex, p.Src.Probe.PageCount, p.AutoTrim, p.Usable, p.Src.FromClipboard, p.Src.SourcePath);
                        var key = PageView.GetPreviewKey(t, false, pixelsPerMm);
                        var image = PageView.CreateBitmap(t, _store, key) ?? throw new ImportException("无法生成预览");
                        previews.Add((key, image));
                        tickets.Add(t);
                    }
                    catch (Exception ex)
                    {
                        throw new ImportException($"「{p.Src.Name}」{FriendlyError(ex)}");
                    }
                }
            });
        }
        catch (Exception ex)
        {
            PruneSources();
            SetStatus("导入失败：" + FriendlyError(ex) + "。现有排版没有变化。", true);
            MessageBox.Show(this, "导入没有完成：" + FriendlyError(ex) + "\n\n现有排版没有变化，请检查文件后重试。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        var before = _state.Clone();
        for (int i = 0; i < tickets.Count; i++) _state.Frame(frames[i]).Ticket = tickets[i];
        _history.Push(before);
        PruneSources();
        foreach (var preview in previews) Page.CacheBitmap(preview.Key, preview.Image);
        _selFrame = frames[0]; _selIsText = false; _selTextId = Guid.Empty;
        RefreshAll();
        var parts = new List<string>();
        for (int i = 0; i < tickets.Count; i++)
        {
            string pageInfo = "";
            if (sources[i].Probe.Kind == TicketKind.Pdf)
                pageInfo = sources[i].Probe.PageCount > 1 ? $"（共 {sources[i].Probe.PageCount} 页，已选第 {sources[i].PageIndex} 页）" : "（PDF，1 页）";
            parts.Add($"{(frames[i] == 0 ? "上框" : "下框")} ← {tickets[i].DisplayName}{pageInfo}");
        }
        string status = "已导入：" + string.Join("；", parts) + "。";
        if (tickets.Any(t => !t.HasReliableSize && !t.SizeConfirmed))
            status += " 图片未带可靠 DPI，物理尺寸未确定：请在右侧输入宽度或高度（mm）确认实际尺寸。";
        SetStatus(status);
        return true;
    }

    private async Task PasteAsync(int? targetFrame = null)
    {
        if (_busy || _finalPreview) return;
        string[]? files = null;
        byte[]? clipboardImageBytes = null;
        BitmapSource? image = null;
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var list = Clipboard.GetFileDropList();
                if (list != null) files = list.Cast<string>().Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            }
            else
            {
                // 直接读剪贴板原始格式：PNG 优先，其次 CF_DIBV5 / CF_DIB。
                // Clipboard.GetImage 会把 alpha 全 0 的 32 位截图当成全透明，且对 24 位/自上而下 DIB 返回 null。
                clipboardImageBytes = ClipboardImageReader.TryReadPng(Clipboard.GetDataObject());
                if (clipboardImageBytes == null && Clipboard.ContainsImage())
                {
                    image = Clipboard.GetImage();
                    image?.Freeze();
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus("无法读取剪贴板：" + ex.Message, true);
            return;
        }
        if (files is { Length: > 0 })
        {
            if (files.Length > 2)
            {
                MessageBox.Show(this, $"剪贴板里有 {files.Length} 个文件，一次最多导入两份。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Information);
                SetStatus("一次最多导入两份文件。", true);
                return;
            }
            await ImportFilesAsync(targetFrame, files);
            return;
        }
        if (clipboardImageBytes != null || image != null)
        {
            FlushWheel(); CommitTextEdit(); CommitInlineTextEdit();
            _busy = true;
            UpdateToolbar();
            SetStatus("正在读取剪贴板图片…");
            try
            {
                if (clipboardImageBytes == null)
                {
                    var source = image!;
                    clipboardImageBytes = await Task.Run(() =>
                    {
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(source));
                        using var ms = new MemoryStream();
                        enc.Save(ms);
                        return ms.ToArray();
                    });
                }
                await ImportClipboardBytesAsync(clipboardImageBytes, targetFrame);
            }
            catch (Exception ex) { SetStatus("无法读取剪贴板：" + ex.Message, true); }
            finally { _busy = false; UpdateToolbar(); }
            return;
        }
        SetStatus("剪贴板里没有可导入的图片或文件（支持截图、PNG / JPG 图片与 PDF 文件）。", true);
    }

    private async Task ImportClipboardBytesAsync(byte[] bytes, int? targetFrame = null)
    {
        ImportProbe probe;
        try { probe = _import.Probe(bytes); }
        catch (Exception ex)
        {
            SetStatus("剪贴板图片无法导入：" + FriendlyError(ex), true);
            MessageBox.Show(this, "剪贴板图片无法导入：" + FriendlyError(ex), "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        int frame = targetFrame is 0 or 1 ? targetFrame.Value : PreferredFrameForSingle();
        var src = new ImportSource("剪贴板图片", bytes, null, true, probe, 1);
        await CommitImportAsync(new[] { src }, new[] { frame });
    }

    // ---------- 拖放 ----------

    private void UpdateDragHover(DragEventArgs e)
    {
        string[]? files = null;
        try
        {
            if (!_busy && !_finalPreview && e.Data.GetDataPresent(DataFormats.FileDrop)) files = e.Data.GetData(DataFormats.FileDrop) as string[];
        }
        catch { files = null; }
        if (files == null || files.Length == 0 || files.Length > 2)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            ClearDragHover();
            return;
        }
        int frame = FrameAt(Page.DipToMm(e.GetPosition(Page)));
        if (Page.DragHoverFrame != frame) { Page.DragHoverFrame = frame; Page.InvalidateVisual(); }
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void Window_DragEnter(object sender, DragEventArgs e) => UpdateDragHover(e);
    private void Window_DragOver(object sender, DragEventArgs e) => UpdateDragHover(e);
    private void Window_DragLeave(object sender, DragEventArgs e) => ClearDragHover();

    private void ClearDragHover()
    {
        if (Page.DragHoverFrame != -1) { Page.DragHoverFrame = -1; Page.InvalidateVisual(); }
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        ClearDragHover();
        e.Handled = true;
        if (_busy || _finalPreview) return;
        string[]? files = null;
        try { if (e.Data.GetDataPresent(DataFormats.FileDrop)) files = e.Data.GetData(DataFormats.FileDrop) as string[]; }
        catch { files = null; }
        if (files == null || files.Length == 0) return;
        if (files.Length > 2)
        {
            MessageBox.Show(this, "一次最多导入两份文件。请重新拖入 1–2 个 PDF / JPG / PNG 文件。", "轻印 LitePrint", MessageBoxButton.OK, MessageBoxImage.Information);
            SetStatus("一次最多导入两份文件。", true);
            return;
        }
        int frame = FrameAt(Page.DipToMm(e.GetPosition(Page)));
        await ImportFilesAsync(frame >= 0 ? frame : null, files);
    }
}
