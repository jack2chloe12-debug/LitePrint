using LitePrint.Core;
using Xunit;

namespace LitePrint.Tests;

/// <summary>上下框互换、文字跨框复制：纸面绝对坐标必须随目标框平移。</summary>
public class FrameTransferTests
{
    private static DocumentState StateWithTopText()
    {
        var s = new DocumentState();
        var top = s.Layout.GetFrameBaseRect(0);
        s.Top.Ticket = new TicketItem { DisplayName = "t.png", WidthMm = 60, HeightMm = 40, CenterXMm = top.CenterX, CenterYMm = top.CenterY };
        s.Top.Texts.Add(new TextItem { Text = "上框备注", XMm = top.X + 12, YMm = top.Y + 20, FontSizePt = 16, Bold = true });
        return s;
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void CopyTicket_ShiftsOnlyCopiedObjects(int from, bool includeTexts)
    {
        var state = StateWithTopText();
        if (from == 1) state.SwapFrames();
        var source = state.Frame(from);
        var target = state.Frame(1 - from);
        var note = new TextItem { Text = "保留", YMm = 25 };
        target.Texts.Add(note);
        double dy = state.Layout.GetFrameBaseRect(1 - from).Y - state.Layout.GetFrameBaseRect(from).Y;
        double original = source.Ticket!.CenterYMm;

        state.CopyTicketToOtherFrame(from, includeTexts);

        Assert.Equal(original, source.Ticket.CenterYMm);
        Assert.Equal(original + dy, target.Ticket!.CenterYMm, 6);
        Assert.NotEqual(source.Ticket.Id, target.Ticket.Id);
        var text = Assert.Single(target.Texts);
        if (includeTexts)
        {
            Assert.Equal(source.Texts[0].YMm + dy, text.YMm, 6);
            Assert.NotEqual(source.Texts[0].Id, text.Id);
        }
        else Assert.Same(note, text);
    }

    [Fact]
    public void SwapFrames_KeepsContentAtSameRelativePosition_InNewFrame()
    {
        var s = StateWithTopText();
        var top0 = s.Layout.GetFrameBaseRect(0);
        var bottom0 = s.Layout.GetFrameBaseRect(1);
        double relX = s.Top.Ticket!.CenterXMm - top0.X;
        double relY = s.Top.Ticket.CenterYMm - top0.Y;
        double textRelY = s.Top.Texts[0].YMm - top0.Y;

        s.SwapFrames();

        Assert.Null(s.Top.Ticket);
        Assert.Empty(s.Top.Texts);
        Assert.NotNull(s.Bottom.Ticket);
        Assert.Equal(top0.X + relX, s.Bottom.Ticket!.CenterXMm, 6);
        Assert.Equal(bottom0.Y + relY, s.Bottom.Ticket.CenterYMm, 6);
        Assert.True(s.Bottom.Ticket.CenterYMm > bottom0.Y && s.Bottom.Ticket.CenterYMm < bottom0.Bottom);
        Assert.Equal(bottom0.Y + textRelY, Assert.Single(s.Bottom.Texts).YMm, 6);
        Assert.True(s.Bottom.Texts[0].YMm > bottom0.Y && s.Bottom.Texts[0].YMm < bottom0.Bottom);
    }

    [Fact]
    public void SwapFrames_Twice_RestoresOriginalCoordinates()
    {
        var s = StateWithTopText();
        var top0 = s.Layout.GetFrameBaseRect(0);
        var bottom0 = s.Layout.GetFrameBaseRect(1);
        s.Bottom.Texts.Add(new TextItem { Text = "下框备注", XMm = bottom0.X + 8, YMm = bottom0.Y + 30 });
        double tx = s.Top.Texts[0].XMm, ty = s.Top.Texts[0].YMm;
        double bx = s.Bottom.Texts[0].XMm, by = s.Bottom.Texts[0].YMm;

        s.SwapFrames();
        s.SwapFrames();

        Assert.Equal(tx, s.Top.Texts[0].XMm, 6);
        Assert.Equal(ty, s.Top.Texts[0].YMm, 6);
        Assert.Equal(bx, s.Bottom.Texts[0].XMm, 6);
        Assert.Equal(by, s.Bottom.Texts[0].YMm, 6);
        Assert.Equal(top0.CenterX, s.Top.Ticket!.CenterXMm, 6);
        Assert.Equal(top0.CenterY, s.Top.Ticket.CenterYMm, 6);
    }

    [Fact]
    public void SwapFrames_UsesCurrentLayoutMargins()
    {
        var s = StateWithTopText();
        s.Layout.MarginTopMm = 15; s.Layout.MarginBottomMm = 20; s.Layout.GapMm = 12;
        var top0 = s.Layout.GetFrameBaseRect(0);
        var bottom0 = s.Layout.GetFrameBaseRect(1);
        double relY = s.Top.Texts[0].YMm - top0.Y;

        s.SwapFrames();

        Assert.Equal(bottom0.Y + relY, s.Bottom.Texts[0].YMm, 6);
    }

    [Fact]
    public void CopyTextToOtherFrame_PlacesCopyInOtherFrame_AndLeavesOriginal()
    {
        var s = StateWithTopText();
        var top0 = s.Layout.GetFrameBaseRect(0);
        var bottom0 = s.Layout.GetFrameBaseRect(1);
        var original = s.Top.Texts[0];
        double relY = original.YMm - top0.Y;

        var copy = s.CopyTextToOtherFrame(0, original.Id);

        Assert.NotNull(copy);
        Assert.NotEqual(original.Id, copy!.Id);
        Assert.Single(s.Top.Texts);
        Assert.Same(original, s.Top.Texts[0]);
        Assert.Single(s.Bottom.Texts);
        Assert.Equal(original.XMm, copy.XMm, 6);
        Assert.Equal(bottom0.Y + relY, copy.YMm, 6);
        Assert.True(copy.YMm > bottom0.Y && copy.YMm < bottom0.Bottom);
        Assert.Equal("上框备注", copy.Text);
        Assert.Equal(16, copy.FontSizePt);
        Assert.True(copy.Bold);
    }

    [Fact]
    public void CopyTextToOtherFrame_FromBottom_ShiftsUp_AndMissingIdReturnsNull()
    {
        var s = new DocumentState();
        var top0 = s.Layout.GetFrameBaseRect(0);
        var bottom0 = s.Layout.GetFrameBaseRect(1);
        var t = new TextItem { Text = "下框文字", XMm = 40, YMm = bottom0.Y + 25 };
        s.Bottom.Texts.Add(t);

        var copy = s.CopyTextToOtherFrame(1, t.Id);

        Assert.NotNull(copy);
        Assert.Equal(top0.Y + 25, copy!.YMm, 6);
        Assert.Single(s.Top.Texts);
        Assert.Null(s.CopyTextToOtherFrame(0, Guid.NewGuid()));
        Assert.Single(s.Top.Texts);
    }
}
