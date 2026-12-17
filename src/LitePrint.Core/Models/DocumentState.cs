namespace LitePrint.Core;

public sealed class FrameState
{
    public TicketItem? Ticket { get; set; }
    public List<TextItem> Texts { get; set; } = new();

    public bool HasContent => Ticket != null || Texts.Count > 0;

    public FrameState Clone()
    {
        var copy = new FrameState { Ticket = Ticket?.Clone(), Texts = new List<TextItem>(Texts.Count) };
        foreach (var t in Texts) copy.Texts.Add(t.Clone());
        return copy;
    }
}

/// <summary>整份排版的快照：布局 + 上下两框。用于撤销/恢复、导出与打印。</summary>
public sealed class DocumentState
{
    public PaperLayout Layout { get; set; } = new();
    public FrameState Top { get; set; } = new();
    public FrameState Bottom { get; set; } = new();

    public FrameState Frame(int index) => index == 0 ? Top : Bottom;

    public bool HasAnyContent => Top.HasContent || Bottom.HasContent;

    public bool RangeHasContent(PrintRange range)
    {
        return range switch
        {
            PrintRange.TopOnly => Top.HasContent,
            PrintRange.BottomOnly => Bottom.HasContent,
            _ => Top.HasContent || Bottom.HasContent
        };
    }

    public DocumentState Clone()
    {
        return new DocumentState
        {
            Layout = Layout.Clone(),
            Top = Top.Clone(),
            Bottom = Bottom.Clone()
        };
    }

    /// <summary>
    /// 上下框互换：内容随框一起平移（按两框基准矩形的位置差），保持相对各自打印框的位置不变。
    /// 文字与票据的坐标都是纸面绝对坐标，直接交换两个 FrameState 会让内容留在原框位置。
    /// </summary>
    public void SwapFrames()
    {
        var top = Layout.GetFrameBaseRect(0);
        var bottom = Layout.GetFrameBaseRect(1);
        double dx = bottom.X - top.X, dy = bottom.Y - top.Y;
        ShiftFrame(Top, dx, dy);
        ShiftFrame(Bottom, -dx, -dy);
        (Top, Bottom) = (Bottom, Top);
    }

    public void CopyTicketToOtherFrame(int fromFrame, bool includeTexts)
    {
        var source = Frame(fromFrame);
        if (source.Ticket == null) return;
        var copy = includeTexts ? source.Clone() : new FrameState { Ticket = source.Ticket.Clone() };
        copy.Ticket!.Id = Guid.NewGuid();
        foreach (var text in copy.Texts) text.Id = Guid.NewGuid();
        var from = Layout.GetFrameBaseRect(fromFrame);
        var to = Layout.GetFrameBaseRect(1 - fromFrame);
        ShiftFrame(copy, to.X - from.X, to.Y - from.Y);
        var target = Frame(1 - fromFrame);
        target.Ticket = copy.Ticket;
        if (includeTexts) target.Texts = copy.Texts;
    }

    private static void ShiftFrame(FrameState frame, double dx, double dy)
    {
        if (frame.Ticket is { } t) { t.CenterXMm += dx; t.CenterYMm += dy; }
        foreach (var text in frame.Texts) { text.XMm += dx; text.YMm += dy; }
    }

    /// <summary>把 fromFrame 里 textId 的文字复制到另一框的相同相对位置，返回副本；找不到返回 null。</summary>
    public TextItem? CopyTextToOtherFrame(int fromFrame, Guid textId)
    {
        var text = Frame(fromFrame).Texts.FirstOrDefault(x => x.Id == textId);
        if (text == null) return null;
        var from = Layout.GetFrameBaseRect(fromFrame);
        var to = Layout.GetFrameBaseRect(1 - fromFrame);
        var copy = text.Clone();
        copy.Id = Guid.NewGuid();
        copy.XMm += to.X - from.X;
        copy.YMm += to.Y - from.Y;
        Frame(1 - fromFrame).Texts.Add(copy);
        return copy;
    }
}

public enum PrintRange { All = 0, TopOnly = 1, BottomOnly = 2 }
public enum PrintColorMode { Color = 0, Grayscale = 1 }

public static class PrintRangeExtensions
{
    public static bool Includes(this PrintRange range, int frame) => range switch
    {
        PrintRange.All => true,
        PrintRange.TopOnly => frame == 0,
        PrintRange.BottomOnly => frame == 1,
        _ => true
    };

    public static string DisplayName(this PrintRange range) => range switch
    {
        PrintRange.TopOnly => "仅上框",
        PrintRange.BottomOnly => "仅下框",
        _ => "全部（上框+下框）"
    };
}
