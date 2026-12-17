namespace LitePrint.Core;

/// <summary>基于快照的撤销/恢复栈。连续拖动/滚轮由调用方合并为一次 Push。</summary>
public sealed class History
{
    private readonly List<DocumentState> _undo = new();
    private readonly List<DocumentState> _redo = new();
    public int Capacity { get; set; } = 80;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;

    /// <summary>记录一次变更前的状态（before），并清空恢复栈。</summary>
    public void Push(DocumentState before)
    {
        _undo.Add(before.Clone());
        while (_undo.Count > Capacity) _undo.RemoveAt(0);
        _redo.Clear();
    }

    public DocumentState? Undo(DocumentState current)
    {
        if (_undo.Count == 0) return null;
        var state = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(current.Clone());
        while (_redo.Count > Capacity) _redo.RemoveAt(0);
        return state;
    }

    public DocumentState? Redo(DocumentState current)
    {
        if (_redo.Count == 0) return null;
        var state = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(current.Clone());
        while (_undo.Count > Capacity) _undo.RemoveAt(0);
        return state;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    /// <summary>当前状态与所有历史快照仍引用到的 SourceId 集合，用于释放不再需要的位图。</summary>
    public HashSet<string> CollectReferencedSourceIds(DocumentState? current)
    {
        var set = new HashSet<string>();
        void Add(DocumentState s)
        {
            foreach (var f in new[] { s.Top, s.Bottom })
            {
                if (f.Ticket != null) set.Add(f.Ticket.SourceId);
            }
        }
        if (current != null) Add(current);
        foreach (var s in _undo) Add(s);
        foreach (var s in _redo) Add(s);
        return set;
    }
}

/// <summary>比较两份排版状态是否等价（用于判断编辑是否产生实际变化）。</summary>
public static class DocumentStateComparer
{
    private const double Eps = 1e-6;

    public static bool AreEquivalent(DocumentState a, DocumentState b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (!LayoutEquals(a.Layout, b.Layout)) return false;
        return FrameEquals(a.Top, b.Top) && FrameEquals(a.Bottom, b.Bottom);
    }

    internal static bool LayoutEquals(PaperLayout a, PaperLayout b)
    {
        return Near(a.MarginLeftMm, b.MarginLeftMm) && Near(a.MarginRightMm, b.MarginRightMm) &&
               Near(a.MarginTopMm, b.MarginTopMm) && Near(a.MarginBottomMm, b.MarginBottomMm) &&
               Near(a.GapMm, b.GapMm) && a.ShowBorder == b.ShowBorder && a.ShowCutLine == b.ShowCutLine &&
               a.AutoTrim == b.AutoTrim;
    }

    internal static bool FrameEquals(FrameState a, FrameState b)
    {
        if (a.Ticket == null != (b.Ticket == null)) return false;
        if (a.Ticket != null && !TicketEquals(a.Ticket, b.Ticket!)) return false;
        if (a.Texts.Count != b.Texts.Count) return false;
        for (int i = 0; i < a.Texts.Count; i++)
            if (!TextEquals(a.Texts[i], b.Texts[i])) return false;
        return true;
    }

    public static bool TicketEquals(TicketItem a, TicketItem b)
    {
        return a.Id == b.Id && a.SourceId == b.SourceId && a.Kind == b.Kind && a.DisplayName == b.DisplayName &&
               a.PageIndex == b.PageIndex && a.PageCount == b.PageCount &&
               Near(a.WidthMm, b.WidthMm) && Near(a.HeightMm, b.HeightMm) &&
               Near(a.CenterXMm, b.CenterXMm) && Near(a.CenterYMm, b.CenterYMm) &&
               Near(a.RotationDegrees, b.RotationDegrees) &&
               Near(a.CropX, b.CropX) && Near(a.CropY, b.CropY) && Near(a.CropW, b.CropW) && Near(a.CropH, b.CropH) &&
               a.HasReliableSize == b.HasReliableSize && a.SizeConfirmed == b.SizeConfirmed && a.AutoTrimmed == b.AutoTrimmed &&
               Near(a.NaturalWidthMm, b.NaturalWidthMm) && Near(a.NaturalHeightMm, b.NaturalHeightMm);
    }

    public static bool TextEquals(TextItem a, TextItem b)
    {
        return a.Id == b.Id && a.Text == b.Text && Near(a.XMm, b.XMm) && Near(a.YMm, b.YMm) &&
               a.FontFamily == b.FontFamily && Near(a.FontSizePt, b.FontSizePt) && a.ColorHex == b.ColorHex &&
               a.Bold == b.Bold && a.Align == b.Align;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < Eps;
}
