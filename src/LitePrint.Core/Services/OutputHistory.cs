namespace LitePrint.Core;

/// <summary>逐框记录最近成功导出或提交的排版，撤销后按内容判断是否还需提醒。</summary>
public sealed class OutputHistory
{
    private readonly (PaperLayout Layout, FrameState Frame)?[] _last = new (PaperLayout, FrameState)?[2];

    public void Record(DocumentState document, PrintRange range)
    {
        for (int i = 0; i < 2; i++)
        {
            if (!range.Includes(i)) continue;
            var frame = document.Frame(i).Clone();
            _last[i] = (document.Layout.Clone(), frame);
        }
    }

    public bool HasPending(DocumentState document)
    {
        for (int i = 0; i < 2; i++)
        {
            var frame = document.Frame(i);
            if (!frame.HasContent) continue;
            if (_last[i] is not { } output ||
                !DocumentStateComparer.LayoutEquals(output.Layout, document.Layout) ||
                !DocumentStateComparer.FrameEquals(output.Frame, frame)) return true;
        }
        return false;
    }
}
