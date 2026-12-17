using LitePrint.Core;
using Xunit;

namespace LitePrint.Tests;

public class OutputHistoryTests
{
    [Theory]
    [InlineData(PrintRange.TopOnly, PrintRange.BottomOnly)]
    [InlineData(PrintRange.BottomOnly, PrintRange.TopOnly)]
    public void PartialOutput_LeavesOtherFramePending(PrintRange first, PrintRange other)
    {
        var outputs = new OutputHistory();
        var doc = new DocumentState();
        Assert.False(outputs.HasPending(doc));
        doc.Top.Texts.Add(new TextItem { Text = "A" });
        doc.Bottom.Texts.Add(new TextItem { Text = "B" });
        outputs.Record(doc, first);
        Assert.True(outputs.HasPending(doc));
        outputs.Record(doc, other);
        Assert.False(outputs.HasPending(doc));
        doc.Top.Texts[0].Text = "C";
        outputs.Record(doc, PrintRange.BottomOnly);
        Assert.True(outputs.HasPending(doc));
        doc.Top.Texts[0].Text = "A";
        Assert.False(outputs.HasPending(doc));
        doc.Layout.GapMm += 1;
        outputs.Record(doc, first);
        Assert.True(outputs.HasPending(doc));
        outputs.Record(doc, PrintRange.All);
        Assert.False(outputs.HasPending(doc));
    }
}
