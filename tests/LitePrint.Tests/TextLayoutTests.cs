using LitePrint.Core;
using Xunit;

namespace LitePrint.Tests;

public class TextLayoutTests
{
    [Fact]
    public void SplitLines_HandlesCrLfLfCr()
    {
        Assert.Equal(new[] { "a", "b", "c" }, TextLayout.SplitLines("a\r\nb\nc"));
        Assert.Equal(new[] { "a", "b" }, TextLayout.SplitLines("a\rb"));
        Assert.Empty(TextLayout.SplitLines(""));
        Assert.Empty(TextLayout.SplitLines(null));
    }

    [Fact]
    public void Measure_MultilineHeightAndWidth()
    {
        var item = new TextItem { Text = "第一行\n第二行更长一些", FontSizePt = 12 };
        var layout = TextLayout.Measure(item);
        Assert.Equal(2, layout.Lines.Count);
        double emMm = 12 * 25.4 / 72;
        Assert.Equal(emMm * 1.35, layout.LineHeightMm, 6);
        Assert.Equal(layout.LineHeightMm * 2, layout.HeightMm, 6);
        Assert.True(layout.WidthMm > 10);
        Assert.Equal(layout.Lines[1].WidthMm, layout.WidthMm, 6);
        Assert.Equal(0, layout.Lines[0].XOffsetMm, 6);
    }

    [Fact]
    public void Measure_AlignOffsets()
    {
        var left = new TextItem { Text = "A\nBBBB", Align = TextAlign.Left };
        var center = new TextItem { Text = "A\nBBBB", Align = TextAlign.Center };
        var right = new TextItem { Text = "A\nBBBB", Align = TextAlign.Right };
        var lm = TextLayout.Measure(left);
        var cm = TextLayout.Measure(center);
        var rm = TextLayout.Measure(right);
        double w0 = lm.Lines[0].WidthMm, wMax = lm.WidthMm;
        Assert.True(wMax > w0);
        Assert.Equal(0, lm.Lines[0].XOffsetMm, 6);
        Assert.Equal((wMax - w0) / 2, cm.Lines[0].XOffsetMm, 6);
        Assert.Equal(wMax - w0, rm.Lines[0].XOffsetMm, 6);
        Assert.Equal(wMax, cm.WidthMm, 6);
    }

    [Fact]
    public void Measure_BoldWiderOrEqual_AndFontSizeScales()
    {
        double regular = TextLayout.MeasureLine("测试文字 ABC", "等线", false, 12);
        double bold = TextLayout.MeasureLine("测试文字 ABC", "等线", true, 12);
        double big = TextLayout.MeasureLine("测试文字 ABC", "等线", false, 24);
        Assert.True(regular > 10 && regular < 60);
        Assert.True(bold >= regular - 0.01);
        Assert.Equal(regular * 2, big, 2);
    }

    [Fact]
    public void FontCatalog_ResolvesKnownFamilies_AndFallbacks()
    {
        Assert.Equal("等线", FontCatalog.Resolve(null).Family);
        Assert.Equal("等线", FontCatalog.Resolve("不存在的字体").Family);
        Assert.Equal("黑体", FontCatalog.Resolve("黑体").Family);
        Assert.True(File.Exists(FontCatalog.GetFontFile("等线", false)));
        Assert.True(File.Exists(FontCatalog.GetFontFile("等线", true)));
        var (asc, desc) = FontCatalog.GetVerticalMetrics("等线", false);
        Assert.InRange(asc, 0.6, 1.2);
        Assert.InRange(desc, 0.05, 0.5);
    }

    [Fact]
    public void ContainsPoint_UsesMeasuredBounds()
    {
        var item = new TextItem { Text = "备注", XMm = 20, YMm = 30, FontSizePt = 12 };
        var b = TextLayout.GetBounds(item);
        Assert.True(TextLayout.ContainsPoint(item, new MmPoint(b.CenterX, b.CenterY)));
        Assert.False(TextLayout.ContainsPoint(item, new MmPoint(b.Right + 5, b.CenterY)));
    }
}