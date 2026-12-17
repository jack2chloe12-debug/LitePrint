using LitePrint.Core;
using SkiaSharp;
using Xunit;

namespace LitePrint.Tests;

public class ImagePipelineTests
{
    private static void AssertColorNear(SKColor expected, SKColor actual, int tol = 60)
    {
        Assert.True(Math.Abs(expected.Red - actual.Red) <= tol && Math.Abs(expected.Green - actual.Green) <= tol && Math.Abs(expected.Blue - actual.Blue) <= tol,
            $"expected {expected}, actual {actual}");
    }

    [Fact]
    public void PngMetadata_ReadsPhysDpi()
    {
        using var bmp = TestHelpers.MakeBitmap(600, 400, SKColors.White);
        var png = TestHelpers.EncodePng(bmp, withDpi: true, dpi: 300);
        var meta = ImageMetadataReader.Parse(png, 600, 400);
        Assert.True(meta.HasReliableDpi);
        Assert.Equal(300, meta.DpiX!.Value, 1);
        Assert.Equal(300, meta.DpiY!.Value, 1);
        Assert.Equal(600, meta.PixelWidth);
        Assert.Equal(50.8, meta.NaturalWidthMm, 1);
        Assert.Equal(33.87, meta.NaturalHeightMm, 1);
    }

    [Fact]
    public void PngWithoutPhys_HasNoReliableDpi()
    {
        using var bmp = TestHelpers.MakeBitmap(600, 400, SKColors.White);
        var png = TestHelpers.EncodePng(bmp, withDpi: false);
        var meta = ImageMetadataReader.Parse(png, 600, 400);
        Assert.False(meta.HasReliableDpi);
        Assert.Null(meta.DpiX);
    }

    [Fact]
    public void JpegExport_DropsMetadataAndTrailingDataWithoutChangingPixelsOrSource()
    {
        using var bmp = TestHelpers.MakeBitmap(32, 24, SKColors.White);
        using (var canvas = new SKCanvas(bmp))
        using (var paint = new SKPaint { Color = SKColors.Blue })
            canvas.DrawCircle(16, 12, 8, paint);
        var jpeg = TestHelpers.InsertExifJpeg(TestHelpers.EncodeJpeg(bmp), orientation: 1);
        byte[] secret = "private-camera-note"u8.ToArray();
        byte[] source = [0xff, 0xd8, 0xff, 0xfe, 0, (byte)(secret.Length + 2), .. secret, .. jpeg[2..], .. "private-tail"u8];
        var original = source.ToArray();
        using var store = new SourceStore();
        var ticket = new ImportService(store).CreateTicket(source, "photo.jpg", TicketKind.Image, 1, 1,
            autoTrim: false, usableRect: new MmRect(8, 8, 194, 136.5));
        Assert.False(ticket.IsCropped);

        var bytes = TicketBitmap.GetEmbeddableBytes(ticket, store);

        var doc = new DocumentState();
        doc.Top.Ticket = ticket;
        var pdf = PdfExporter.Build(doc, store);
        Assert.Equal(-1, pdf.AsSpan().IndexOf(secret.AsSpan()));
        Assert.Equal(-1, pdf.AsSpan().IndexOf("private-tail"u8));
        Assert.NotNull(bytes);
        Assert.True(bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
        Assert.Equal(-1, bytes.AsSpan().IndexOf("Exif\0\0"u8));
        Assert.Equal(-1, bytes.AsSpan().IndexOf(secret.AsSpan()));
        Assert.Equal(-1, bytes.AsSpan().IndexOf("private-tail"u8));
        using var decoded = SKBitmap.Decode(bytes);
        var cached = store.Get(ticket.SourceId)!;
        Assert.Equal((cached.Width, cached.Height), (decoded.Width, decoded.Height));
        Assert.Equal(cached.Pixels, decoded.Pixels);
        Assert.Equal(original, source);
    }

    [Fact]
    public void JpegExif_Orientation6_ReadsDpiAndRotatesPixels()
    {
        const int block = 32;
        using var bmp = new SKBitmap(block * 3, block * 2, SKColorType.Bgra8888, SKAlphaType.Premul);
        var colors = new SKColor[]
        {
            new(220, 30, 30), new(30, 180, 40), new(30, 60, 220),
            new(230, 210, 30), new(30, 200, 210), new(210, 40, 200)
        };
        using (var c = new SKCanvas(bmp))
        {
            for (int row = 0; row < 2; row++)
                for (int col = 0; col < 3; col++)
                    c.DrawRect(new SKRect(col * block, row * block, (col + 1) * block, (row + 1) * block), new SKPaint { Color = colors[row * 3 + col] });
        }
        var jpeg = TestHelpers.EncodeJpeg(bmp);
        var withExif = TestHelpers.InsertExifJpeg(jpeg, orientation: 6, dpi: 300);
        var meta = ImageMetadataReader.Parse(withExif, bmp.Width, bmp.Height);
        Assert.Equal(6, meta.Orientation);
        Assert.True(meta.HasReliableDpi);
        Assert.Equal(300, meta.DpiX!.Value, 1);

        var loaded = ImageLoader.Load(withExif);
        using var rotated = loaded.Bitmap;
        Assert.Equal(block * 2, rotated.Width);
        Assert.Equal(block * 3, rotated.Height);

        // EXIF 6 = 顺时针旋转 90°：新(0,0) 来自旧左下角
        AssertColorNear(colors[3], rotated.GetPixel(block / 2, block / 2));
        AssertColorNear(colors[0], rotated.GetPixel(block + block / 2, block / 2));
        AssertColorNear(colors[4], rotated.GetPixel(block / 2, block + block / 2));
        AssertColorNear(colors[1], rotated.GetPixel(block + block / 2, block + block / 2));
        AssertColorNear(colors[5], rotated.GetPixel(block / 2, 2 * block + block / 2));
        AssertColorNear(colors[2], rotated.GetPixel(block + block / 2, 2 * block + block / 2));
    }

    [Fact]
    public void JpegExif_Orientation6_CreatedTicketUsesUprightAspectAndSize()
    {
        const int block = 32;
        using var bmp = new SKBitmap(block * 3, block * 2, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var c = new SKCanvas(bmp)) c.Clear(SKColors.White);
        var jpeg = TestHelpers.InsertExifJpeg(TestHelpers.EncodeJpeg(bmp), orientation: 6, dpi: 300);
        using var store = new SourceStore();
        var ticket = new ImportService(store).CreateTicket(jpeg, "exif.jpg", TicketKind.Image, 1, 1, autoTrim: false, usableRect: new MmRect(8, 8, 194, 136.5));
        // 存储 96×64 px @300dpi，摆正后 64×96 px → 5.419 × 8.128 mm（竖向）
        Assert.Equal(64, ticket.SourcePixelWidth);
        Assert.Equal(96, ticket.SourcePixelHeight);
        Assert.Equal(64.0 / 300 * 25.4, ticket.NaturalWidthMm, 2);
        Assert.Equal(96.0 / 300 * 25.4, ticket.NaturalHeightMm, 2);
        Assert.True(ticket.HeightMm > ticket.WidthMm);
        Assert.Equal(ticket.SourcePixelWidth / (double)ticket.SourcePixelHeight, ticket.WidthMm / ticket.HeightMm, 3);
        Assert.Equal(64.0 / (ticket.WidthMm / 25.4), ticket.EffectiveDpi, 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void ApplyOrientation_AllEightExifMappings(int orientation)
    {
        // 3x2 图像，每像素唯一颜色：R=10,20,30 / G=40,50,60 / B=70,80,90
        using var src = new SKBitmap(3, 2, SKColorType.Bgra8888, SKAlphaType.Premul);
        SKColor C(int x, int y) => new((byte)(10 * (x + 1)), (byte)(40 + 10 * (x + 1)), (byte)(70 + 10 * y));
        for (int y = 0; y < 2; y++) for (int x = 0; x < 3; x++) src.SetPixel(x, y, C(x, y));

        using var dst = ImageLoader.ApplyOrientation(src, orientation);
        Assert.Equal(orientation >= 5 ? 2 : 3, dst.Width);
        Assert.Equal(orientation >= 5 ? 3 : 2, dst.Height);

        // 对每个新像素反推它在原图中的位置
        for (int y = 0; y < dst.Height; y++)
        {
            for (int x = 0; x < dst.Width; x++)
            {
                (int ox, int oy) = orientation switch
                {
                    1 => (x, y),
                    2 => (2 - x, y),
                    3 => (2 - x, 1 - y),
                    4 => (x, 1 - y),
                    5 => (y, x),
                    6 => (y, 1 - x),
                    7 => (2 - y, 1 - x),
                    8 => (2 - y, x),
                    _ => (x, y)
                };
                var actual = dst.GetPixel(x, y);
                var expected = C(ox, oy);
                Assert.True(actual == expected, $"orientation {orientation} at ({x},{y}) expected {expected} actual {actual}");
            }
        }
    }
}
