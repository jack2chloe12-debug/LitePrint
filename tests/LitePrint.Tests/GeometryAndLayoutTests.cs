using LitePrint.Core;
using Xunit;

namespace LitePrint.Tests;

public class GeometryAndLayoutTests
{
    private const double Eps = 1e-6;

    [Fact]
    public void DefaultLayout_IsA4PortraitDualFrame()
    {
        var layout = new PaperLayout();
        var top = layout.GetFrameBaseRect(0);
        var bottom = layout.GetFrameBaseRect(1);
        Assert.Equal(210, layout.PaperWidthMm);
        Assert.Equal(297, layout.PaperHeightMm);
        Assert.Equal(new MmRect(8, 8, 194, 136.5), top);
        Assert.Equal(new MmRect(8, 152.5, 194, 136.5), bottom);
        Assert.Equal(bottom.Y, top.Bottom + layout.GapMm, 6);
        Assert.False(layout.ShowBorder);
        Assert.False(layout.ShowCutLine);
    }

    [Fact]
    public void UsableRect_IntersectsWithPrintableArea()
    {
        var layout = new PaperLayout();
        var printable = new MmRect(10, 12, 190, 275);
        var top = layout.GetUsableRect(0, printable);
        var bottom = layout.GetUsableRect(1, printable);
        Assert.Equal(10, top.X, 6);
        Assert.Equal(12, top.Y, 6);
        Assert.Equal(190, top.Width, 6);
        Assert.Equal(144.5 - 12, top.Height, 6);
        Assert.Equal(10, bottom.X, 6);
        Assert.Equal(152.5, bottom.Y, 6);
        Assert.Equal(287 - 152.5, bottom.Height, 6);
        Assert.Equal(layout.GetFrameBaseRect(0), layout.GetUsableRect(0, null));
    }

    [Fact]
    public void UsableRect_NoIntersection_IsEmpty()
    {
        var layout = new PaperLayout { MarginLeftMm = 20, MarginRightMm = 20 };
        var r = layout.GetUsableRect(0, new MmRect(0, 0, 10, 297));
        Assert.True(r.IsEmpty || r.Width < 0.01);
    }

    [Fact]
    public void LayoutReset_RestoresDefaults()
    {
        var layout = new PaperLayout { MarginLeftMm = 20, MarginTopMm = 15, GapMm = 30 };
        layout.ResetDefaults();
        Assert.Equal(8, layout.MarginLeftMm);
        Assert.Equal(8, layout.MarginTopMm);
        Assert.Equal(8, layout.GapMm);
    }

    [Fact]
    public void FitToRect_PreservesAspectAndCenters()
    {
        var t = new TicketItem { WidthMm = 100, HeightMm = 50 };
        t.FitToRect(new MmRect(20, 20, 100, 100));
        Assert.Equal(100, t.WidthMm, 6);
        Assert.Equal(50, t.HeightMm, 6);
        Assert.Equal(70, t.CenterXMm, 6);
        Assert.Equal(70, t.CenterYMm, 6);
        var b = t.GetBoundsMm();
        Assert.Equal(20, b.X, 6);
        Assert.Equal(45, b.Y, 6);
    }

    [Fact]
    public void Rotate90_SwapsBounds_AndKeepsCenter()
    {
        var t = new TicketItem { WidthMm = 100, HeightMm = 50, CenterXMm = 50, CenterYMm = 40, RotationDegrees = 90 };
        var b = t.GetBoundsMm();
        Assert.Equal(50, b.Width, 6);
        Assert.Equal(100, b.Height, 6);
        Assert.Equal(50, b.CenterX, 6);
        Assert.Equal(40, b.CenterY, 6);
        Assert.Equal(270, Units.NormalizeAngle(-90), 6);
        Assert.Equal(90, Units.NormalizeAngle(450), 6);
        t.SetRotation(-90);
        Assert.Equal(270, t.RotationDegrees, 6);
    }

    [Fact]
    public void ScaleAround_KeepsAnchorPointFixed()
    {
        var t = new TicketItem { WidthMm = 100, HeightMm = 50, CenterXMm = 50, CenterYMm = 50 };
        var anchor = new MmPoint(30, 30);
        double localX = (anchor.X - t.CenterXMm) / t.WidthMm;
        double localY = (anchor.Y - t.CenterYMm) / t.HeightMm;
        t.ScaleAround(anchor, 2.0);
        Assert.Equal(200, t.WidthMm, 6);
        Assert.Equal(100, t.HeightMm, 6);
        Assert.Equal(70, t.CenterXMm, 6);
        Assert.Equal(70, t.CenterYMm, 6);
        Assert.Equal(anchor.X, t.CenterXMm + localX * t.WidthMm, 6);
        Assert.Equal(anchor.Y, t.CenterYMm + localY * t.HeightMm, 6);
    }

    [Fact]
    public void ScaleAround_ClampsAtMinimumSize()
    {
        var t = new TicketItem { WidthMm = 2, HeightMm = 2, CenterXMm = 50, CenterYMm = 50 };
        t.ScaleAround(new MmPoint(50, 50), 0.01);
        Assert.True(t.WidthMm >= 1.0 - 1e-9);
    }

    [Fact]
    public void SetBoundingSize_LinksWidthAndHeight()
    {
        var t = new TicketItem { WidthMm = 100, HeightMm = 50, CenterXMm = 50, CenterYMm = 50, NaturalWidthMm = 100, NaturalHeightMm = 50 };
        t.SetBoundingSize(120, null);
        Assert.Equal(120, t.WidthMm, 6);
        Assert.Equal(60, t.HeightMm, 6);
        t.SetBoundingSize(null, 30);
        Assert.Equal(60, t.WidthMm, 6);
        Assert.Equal(30, t.HeightMm, 6);
    }

    [Fact]
    public void SetBoundingSize_AfterRotation_UsesBoundingBox()
    {
        var t = new TicketItem { WidthMm = 100, HeightMm = 50, CenterXMm = 50, CenterYMm = 50, RotationDegrees = 90 };
        t.SetBoundingSize(100, null); // 旋转 90° 后外接宽 50 → 放大 2 倍
        Assert.Equal(200, t.WidthMm, 6);
        Assert.Equal(100, t.HeightMm, 6);
        Assert.Equal(100, t.GetBoundsMm().Width, 6);
    }

    [Fact]
    public void ApplyCrop_KeepsDensityAndPosition()
    {
        var t = new TicketItem
        {
            WidthMm = 100, HeightMm = 50, CenterXMm = 50, CenterYMm = 50,
            NaturalWidthMm = 200, NaturalHeightMm = 100, SourcePixelWidth = 2000, SourcePixelHeight = 1000
        };
        double dpiBefore = t.EffectiveDpi;
        t.ApplyCrop(0.25, 0.25, 0.5, 0.5);
        Assert.Equal(50, t.WidthMm, 6);
        Assert.Equal(25, t.HeightMm, 6);
        Assert.Equal(50, t.CenterXMm, 6);
        Assert.Equal(50, t.CenterYMm, 6);
        Assert.Equal(dpiBefore, t.EffectiveDpi, 6);
        Assert.True(t.IsCropped);
        Assert.Equal(100, t.CroppedNaturalWidthMm, 6);
    }

    [Fact]
    public void ApplyCrop_OffCenter_MovesCenter_AndRestoreReturns()
    {
        var t = new TicketItem
        {
            WidthMm = 100, HeightMm = 50, CenterXMm = 50, CenterYMm = 50,
            NaturalWidthMm = 200, NaturalHeightMm = 100
        };
        t.ApplyCrop(0.5, 0, 0.5, 1);
        Assert.Equal(75, t.CenterXMm, 6);
        Assert.Equal(50, t.WidthMm, 6);
        Assert.Equal(50, t.CenterYMm, 6);
        t.RestoreOriginalContent();
        Assert.Equal(50, t.CenterXMm, 6);
        Assert.Equal(100, t.WidthMm, 6);
        Assert.False(t.IsCropped);
    }

    [Fact]
    public void ApplyCrop_WithRotation_MovesAlongRotatedAxis()
    {
        var t = new TicketItem
        {
            WidthMm = 100, HeightMm = 50, CenterXMm = 50, CenterYMm = 50, RotationDegrees = 90,
            NaturalWidthMm = 200, NaturalHeightMm = 100
        };
        t.ApplyCrop(0.5, 0, 0.5, 1); // 保留右半：局部 +25mm → 旋转 90° 后向下 +25mm
        Assert.Equal(50, t.CenterXMm, 6);
        Assert.Equal(75, t.CenterYMm, 6);
        Assert.Equal(50, t.WidthMm, 6);
        Assert.Equal(50, t.HeightMm, 6);
    }

    [Fact]
    public void ResetToOriginalSize_UnreliableImage_ReturnsFalse()
    {
        var t = new TicketItem { HasReliableSize = false, SizeConfirmed = false, NaturalWidthMm = 100, NaturalHeightMm = 50, WidthMm = 50, HeightMm = 25 };
        Assert.Null(t.ScalePercent);
        Assert.False(t.ResetToOriginalSize(new MmRect(8, 8, 194, 136.5)));
        t.SetBoundingSize(80, null);
        Assert.True(t.SizeConfirmed);
    }

    [Fact]
    public void ScalePercent_UsesCroppedNaturalWidth()
    {
        var t = new TicketItem { HasReliableSize = true, NaturalWidthMm = 200, NaturalHeightMm = 100, WidthMm = 100, HeightMm = 50 };
        Assert.Equal(50, t.ScalePercent!.Value, 6);
        t.ApplyCrop(0, 0, 0.5, 1); // 裁剪后自然宽 100mm、纸面宽 50mm，仍为 50% 缩放
        Assert.Equal(50, t.ScalePercent!.Value, 6);
        Assert.Equal(50, t.WidthMm, 6);
    }

    [Fact]
    public void FitWidth_FitHeight_KeepAspect()
    {
        var t = new TicketItem { WidthMm = 100, HeightMm = 50 };
        var rect = new MmRect(0, 0, 80, 200);
        t.FitWidth(rect);
        Assert.Equal(80, t.WidthMm, 6);
        Assert.Equal(40, t.HeightMm, 6);
        t.FitHeight(rect);
        Assert.Equal(400, t.WidthMm, 6);
        Assert.Equal(200, t.HeightMm, 6);
    }
}