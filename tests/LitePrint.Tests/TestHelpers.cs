using System.Buffers.Binary;
using System.Text;
using LitePrint.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;

namespace LitePrint.Tests;

internal static class TestHelpers
{
    public static string NewTempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "lp-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    public static SKBitmap MakeBitmap(int w, int h, SKColor color)
    {
        var b = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var c = new SKCanvas(b);
        c.Clear(color);
        return b;
    }

    public static byte[] EncodePng(SKBitmap bmp, bool withDpi = false, double dpi = 300)
    {
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = data.ToArray();
        return withDpi ? InsertPngPhys(bytes, dpi) : bytes;
    }

    public static byte[] EncodeJpeg(SKBitmap bmp, int quality = 96)
    {
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, quality);
        return data.ToArray();
    }

    public static byte[] InsertPngPhys(byte[] png, double dpi)
    {
        uint ppm = (uint)Math.Round(dpi / 0.0254);
        var chunk = new byte[21];
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(0), 9);
        Encoding.ASCII.GetBytes("pHYs").CopyTo(chunk, 4);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8), ppm);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(12), ppm);
        chunk[16] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(17), Crc32(chunk.AsSpan(4, 13)));
        int insertAt = 8 + 12 + 13;
        var result = new byte[png.Length + chunk.Length];
        png.AsSpan(0, insertAt).CopyTo(result);
        chunk.CopyTo(result, insertAt);
        png.AsSpan(insertAt).CopyTo(result.AsSpan(insertAt + chunk.Length));
        return result;
    }

    public static byte[] InsertExifJpeg(byte[] jpeg, int orientation, double dpi = 300)
    {
        var tiff = new List<byte>();
        tiff.AddRange(Encoding.ASCII.GetBytes("Exif\0\0"));
        var body = new List<byte>();
        body.AddRange(new byte[] { 0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00 });
        const int entries = 4;
        int ifdSize = 2 + entries * 12 + 4;
        int valueOffset = 8 + ifdSize;
        body.AddRange(ShortLE(entries));
        body.AddRange(Entry(0x0112, 3, 1, (uint)orientation));
        body.AddRange(Entry(0x011A, 5, 1, (uint)valueOffset));
        body.AddRange(Entry(0x011B, 5, 1, (uint)(valueOffset + 8)));
        body.AddRange(Entry(0x0128, 3, 1, 2));
        body.AddRange(new byte[4]);
        uint dpi100 = (uint)Math.Round(dpi * 100);
        body.AddRange(UIntLE(dpi100));
        body.AddRange(UIntLE(100));
        body.AddRange(UIntLE(dpi100));
        body.AddRange(UIntLE(100));
        tiff.AddRange(body);
        var tiffBytes = tiff.ToArray();

        int segLen = 2 + tiffBytes.Length;
        var app1 = new byte[2 + segLen];
        app1[0] = 0xFF; app1[1] = 0xE1;
        app1[2] = (byte)(segLen >> 8); app1[3] = (byte)(segLen & 0xFF);
        tiffBytes.CopyTo(app1, 4);

        var result = new byte[jpeg.Length + app1.Length];
        jpeg.AsSpan(0, 2).CopyTo(result);
        app1.CopyTo(result, 2);
        jpeg.AsSpan(2).CopyTo(result.AsSpan(2 + app1.Length));
        return result;
    }

    private static byte[] Entry(ushort tag, ushort type, uint count, uint value)
    {
        var e = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(0), tag);
        BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(e.AsSpan(4), count);
        BinaryPrimitives.WriteUInt32LittleEndian(e.AsSpan(8), value);
        return e;
    }

    private static byte[] ShortLE(int v) => new[] { (byte)(v & 0xFF), (byte)((v >> 8) & 0xFF) };
    private static byte[] UIntLE(uint v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        return b;
    }

    private static readonly uint[] CrcTable = BuildCrcTable();
    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    public static byte[] MakePdf(int pageCount = 1, double widthMm = 210, double heightMm = 297, bool encrypt = false, int rotateFirstPage = 0)
    {
        PdfExporter.EnsureFontResolver();
        using var doc = new PdfDocument();
        for (int i = 0; i < pageCount; i++)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromMillimeter(widthMm);
            page.Height = XUnit.FromMillimeter(heightMm);
            if (i == 0 && rotateFirstPage != 0) page.Rotate = rotateFirstPage;
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawRectangle(XBrushes.White, 0, 0, Units.MmToPt(widthMm), Units.MmToPt(heightMm));
            var font = new XFont("等线", 22, XFontStyleEx.Bold);
            gfx.DrawString("测试第" + (i + 1) + "页", font, XBrushes.Black, Units.MmToPt(20), Units.MmToPt(30), XStringFormats.TopLeft);
            gfx.DrawRectangle(new XSolidBrush(XColor.FromArgb(15, 118, 110)), Units.MmToPt(20), Units.MmToPt(60), Units.MmToPt(60), Units.MmToPt(25));
        }
        if (encrypt) doc.SecuritySettings.UserPassword = "secret";
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    /// <summary>合成：白底，左上角一块深色内容（用于白边检测/裁剪测试）。</summary>
    public static SKBitmap MakeContentBitmap(int w = 600, int h = 800)
    {
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.White);
        using var paint = new SKPaint { Color = new SKColor(0x11, 0x18, 0x27), IsAntialias = false };
        c.DrawRect(new SKRect(w * 0.25f, h * 0.20f, w * 0.75f, h * 0.65f), paint);
        using var red = new SKPaint { Color = new SKColor(0xDC, 0x26, 0x26) };
        c.DrawRect(new SKRect(w * 0.3f, h * 0.25f, w * 0.45f, h * 0.35f), red);
        return bmp;
    }
}
