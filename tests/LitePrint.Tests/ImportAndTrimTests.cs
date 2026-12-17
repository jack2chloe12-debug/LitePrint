using LitePrint.Core;
using SkiaSharp;
using Xunit;

namespace LitePrint.Tests;

public class ImportAndTrimTests
{
    private static readonly MmRect TopUsable = new(8, 8, 194, 136.5);
    private static ImportService Svc(SourceStore? store = null) => new(store ?? new SourceStore());

    [Fact]
    public void Trim_CroppedStrideAndPremultipliedAlpha_KeepOutlyingInk()
    {
        using var store = new SourceStore();
        var bitmap = TestHelpers.MakeBitmap(240, 220, new SKColor(255, 255, 255, 128));
        var ticket = new TicketItem { SourceId = store.Add(bitmap), CropX = 40.0 / 240,
            CropY = 20.0 / 220, CropW = 200.0 / 240, CropH = 200.0 / 220 };
        bitmap.SetPixel(40, 20, new SKColor(0, 0, 0, 15));
        bitmap.SetPixel(90, 70, SKColors.Black);
        bitmap.SetPixel(189, 70, SKColors.Black);
        bitmap.SetPixel(120, 169, new SKColor(0, 0, 0, 16));
        using var crop = TicketBitmap.Get(ticket, store, out bool dispose);
        Assert.True(dispose);
        Assert.NotNull(crop);
        Assert.Equal((0.19, 0.19, 0.62, 0.62), WhitespaceTrimmer.Detect(crop, 100));
    }

    [Fact]
    public void WhitespaceTrimmer_TrimsConservativelyWithPadding()
    {
        using var bmp = TestHelpers.MakeBitmap(600, 800, SKColors.White);
        using (var c = new SKCanvas(bmp))
            c.DrawRect(new SKRect(150, 200, 450, 560), new SKPaint { Color = new SKColor(0x11, 0x18, 0x27) });
        var r = WhitespaceTrimmer.Detect(bmp, dpi: 100);
        Assert.NotNull(r);
        var (x, y, w, h) = r!.Value;
        // 内容像素范围：x 150..449, y 200..559；dpi=100 时 padding=ceil(3/25.4*100)=12px
        Assert.Equal(138.0 / 600, x, 3);
        Assert.Equal(188.0 / 800, y, 3);
        Assert.Equal(324.0 / 600, w, 3);
        Assert.Equal(384.0 / 800, h, 3);
        // 检测结果必须包含全部内容像素并保留安全余量
        Assert.True(x * 600 <= 150 && (x + w) * 600 >= 450);
        Assert.True(y * 800 <= 200 && (y + h) * 800 >= 560);
    }

    [Fact]
    public void WhitespaceTrimmer_SkipsEdgeWhoseTrimExceedsThirtyPercent()
    {
        // 内容偏上：底部白边约 33.5% > 30% 上限 → 该边保留不裁（保守策略）
        using var bmp = TestHelpers.MakeContentBitmap(600, 800);
        var r = WhitespaceTrimmer.Detect(bmp, dpi: 100);
        Assert.NotNull(r);
        var (x, y, w, h) = r!.Value;
        Assert.Equal(138.0 / 600, x, 3);
        Assert.Equal(148.0 / 800, y, 3);
        Assert.Equal(324.0 / 600, w, 3);
        Assert.Equal((800 - 148.0) / 800, h, 3);
        Assert.Equal(1.0, y + h, 6);
    }

    [Fact]
    public void WhitespaceTrimmer_AllWhite_ReturnsNull()
    {
        using var bmp = TestHelpers.MakeBitmap(300, 300, SKColors.White);
        Assert.Null(WhitespaceTrimmer.Detect(bmp, 150));
    }

    [Fact]
    public void WhitespaceTrimmer_FullContent_ReturnsNull()
    {
        using var bmp = TestHelpers.MakeBitmap(300, 300, new SKColor(20, 20, 20));
        Assert.Null(WhitespaceTrimmer.Detect(bmp, 150));
    }

    [Fact]
    public void WhitespaceTrimmer_FaintContent_IsNotTrimmedAway()
    {
        using var bmp = TestHelpers.MakeBitmap(400, 400, SKColors.White);
        using (var c = new SKCanvas(bmp))
        {
            // 很淡的线（灰 250）也算内容，必须保留在裁剪框内
            using var p = new SKPaint { Color = new SKColor(250, 250, 250), StrokeWidth = 2 };
            c.DrawRect(new SKRect(100, 100, 300, 300), p);
        }
        var r = WhitespaceTrimmer.Detect(bmp, 150);
        if (r is { } v)
        {
            Assert.True(v.X * 400 <= 100 && (v.X + v.W) * 400 >= 300);
            Assert.True(v.Y * 400 <= 100 && (v.Y + v.H) * 400 >= 300);
        }
    }

    [Fact]
    public void Probe_RejectsUnsupportedBytes()
    {
        var ex = Assert.Throws<ImportException>(() => Svc().Probe(new byte[] { 1, 2, 3, 4 }));
        Assert.Contains("不支持", ex.Message);
    }

    [Fact]
    public void Probe_RejectsEmptyBytes()
    {
        Assert.Throws<ImportException>(() => Svc().Probe(Array.Empty<byte>()));
    }

    [Fact]
    public void Probe_ReadsPdfPageCount()
    {
        var pdf = TestHelpers.MakePdf(3);
        var probe = Svc().Probe(pdf);
        Assert.Equal(TicketKind.Pdf, probe.Kind);
        Assert.Equal(3, probe.PageCount);
    }

    [Fact]
    public void Probe_EncryptedPdf_GivesClearMessage()
    {
        var pdf = TestHelpers.MakePdf(1, encrypt: true);
        var ex = Assert.Throws<ImportException>(() => Svc().Probe(pdf));
        Assert.Contains("加密", ex.Message);
    }

    [Fact]
    public void CreateTicket_Pdf_UsesRequestedPage_AndKeepsA4Size()
    {
        var pdf = TestHelpers.MakePdf(3);
        using var store = new SourceStore();
        var ticket = Svc(store).CreateTicket(pdf, "sample.pdf", TicketKind.Pdf, pageIndexOneBased: 2, pageCount: 3, autoTrim: false, usableRect: TopUsable);
        Assert.Equal(2, ticket.PageIndex);
        Assert.Equal(3, ticket.PageCount);
        Assert.True(ticket.HasReliableSize);
        Assert.True(ticket.SizeConfirmed);
        Assert.Equal(210, ticket.NaturalWidthMm, 1);
        Assert.Equal(297, ticket.NaturalHeightMm, 1);
        Assert.False(string.IsNullOrEmpty(ticket.SourceId));
        Assert.True(store.Contains(ticket.SourceId));
        Assert.True(ticket.WidthMm > 0 && ticket.HeightMm > 0);
        // 适应打印框内并居中
        var b = ticket.GetBoundsMm();
        Assert.InRange(b.X, 8, 202);
        Assert.InRange(b.Y, 8, 144.5);
        Assert.Equal(TopUsable.CenterX, b.CenterX, 1);
        Assert.Equal(TopUsable.CenterY, b.CenterY, 1);
        Assert.True(ticket.WidthMm > 90 && ticket.HeightMm > 90);
    }

    [Fact]
    public void CreateTicket_ImageWithDpi_AutoTrim_ThenFit()
    {
        using var bmp = TestHelpers.MakeContentBitmap(600, 800);
        var png = TestHelpers.EncodePng(bmp, withDpi: true, dpi: 300);
        using var store = new SourceStore();
        var ticket = Svc(store).CreateTicket(png, "note.png", TicketKind.Image, 1, 1, autoTrim: true, usableRect: TopUsable);
        Assert.True(ticket.HasReliableSize);
        Assert.True(ticket.SizeConfirmed);
        Assert.True(ticket.AutoTrimmed);
        Assert.True(ticket.IsCropped);
        Assert.Equal(50.8, ticket.NaturalWidthMm, 1);
        Assert.Equal(67.73, ticket.NaturalHeightMm, 1);
        Assert.Equal(300, ticket.RenderDpi, 1);
        var b = ticket.GetBoundsMm();
        // 已裁剪并等比适应到框内（内缩 2mm）
        Assert.True(b.X >= 10 - 1e-6 && b.Right <= 200 + 1e-6);
        Assert.True(b.Y >= 10 - 1e-6 && b.Bottom <= 142.5 + 1e-6);
        Assert.True(ticket.WidthMm > 50);
        Assert.Equal(132.5, b.Height, 1);
        Assert.Equal(ticket.WidthMm / ticket.HeightMm, ticket.CroppedNaturalWidthMm / ticket.CroppedNaturalHeightMm, 3);
        Assert.NotNull(ticket.ScalePercent);
    }

    [Fact]
    public void CreateTicket_ImageWithoutDpi_IsSizeUnconfirmed()
    {
        using var bmp = TestHelpers.MakeContentBitmap(600, 800);
        var png = TestHelpers.EncodePng(bmp, withDpi: false);
        using var store = new SourceStore();
        var ticket = Svc(store).CreateTicket(png, "screenshot.png", TicketKind.Image, 1, 1, autoTrim: false, usableRect: TopUsable);
        Assert.False(ticket.HasReliableSize);
        Assert.False(ticket.SizeConfirmed);
        Assert.Null(ticket.ScalePercent);
        Assert.Equal(600, ticket.SourcePixelWidth);
        Assert.Equal(800, ticket.SourcePixelHeight);
        // 输入 mm 后尺寸确认
        ticket.SetBoundingSize(100, null);
        Assert.True(ticket.SizeConfirmed);
        Assert.Equal(100, ticket.GetBoundsMm().Width, 6);
    }

    [Fact]
    public void CreateTicket_AutoTrimDisabled_KeepsWholeImage()
    {
        using var bmp = TestHelpers.MakeContentBitmap(600, 800);
        var png = TestHelpers.EncodePng(bmp, withDpi: true, dpi: 300);
        using var store = new SourceStore();
        var ticket = Svc(store).CreateTicket(png, "note.png", TicketKind.Image, 1, 1, autoTrim: false, usableRect: TopUsable);
        Assert.False(ticket.AutoTrimmed);
        Assert.False(ticket.IsCropped);
        Assert.Equal(50.8, ticket.NaturalWidthMm, 1);
        Assert.Equal(67.73, ticket.NaturalHeightMm, 1);
    }
}
