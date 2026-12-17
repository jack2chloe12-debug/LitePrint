using System.Buffers.Binary;
using System.Numerics;
using LitePrint.Core;
using SkiaSharp;
using Xunit;

namespace LitePrint.Tests;

public class ClipboardImageCodecTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dib32_BiRgb_ZeroAlpha_BecomesOpaqueUpright(bool topDown)
    {
        const int w = 7, h = 5;
        SKColor ColorAt(int x, int y) => new((byte)(20 + x * 30), (byte)(40 + y * 35), (byte)(180 - x * 20), 0);
        var dib = BuildDib(w, h, 32, topDown, colorAt: ColorAt);

        var png = ClipboardImageCodec.ConvertDibToPng(dib);

        Assert.NotNull(png);
        Assert.True(ClipboardImageCodec.IsPng(png));
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(w, bmp.Width);
        Assert.Equal(h, bmp.Height);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var expected = ColorAt(x, y);
            expected = new SKColor(expected.Red, expected.Green, expected.Blue, 255);
            AssertColor(expected, bmp.GetPixel(x, y));
        }
    }

    [Theory]
    [InlineData(40)]
    [InlineData(52)]
    [InlineData(56)]
    [InlineData(108)]
    [InlineData(124)]
    public void Dib32_BiRgb_AllSupportedHeaders_ConvertOpaque(int headerSize)
    {
        var dib = BuildDib(4, 3, 32, topDown: false, headerSize: headerSize, colorAt: (x, y) => new SKColor((byte)(30 * x), (byte)(50 * y), 160, 0));
        var png = ClipboardImageCodec.ConvertDibToPng(dib);
        Assert.NotNull(png);
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(4, bmp.Width);
        Assert.Equal(3, bmp.Height);
        AssertColor(new SKColor(90, 100, 160, 255), bmp.GetPixel(3, 2));
        AssertColor(new SKColor(0, 0, 160, 255), bmp.GetPixel(0, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dib24_BiRgb_IgnoresRowPadding_AndKeepsOrientation(bool topDown)
    {
        const int w = 3, h = 2; // 每行 9 字节，需补 3 字节到 12
        SKColor ColorAt(int x, int y) => new((byte)(30 + x * 60), (byte)(80 + y * 70), (byte)(210 - x * 40), 0);
        var dib = BuildDib(w, h, 24, topDown, colorAt: ColorAt);

        var png = ClipboardImageCodec.ConvertDibToPng(dib);

        Assert.NotNull(png);
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(w, bmp.Width);
        Assert.Equal(h, bmp.Height);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var c = ColorAt(x, y);
            AssertColor(new SKColor(c.Red, c.Green, c.Blue, 255), bmp.GetPixel(x, y));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dib16_BiRgb555_DecodesChannels(bool topDown)
    {
        const int w = 4, h = 2;
        SKColor ColorAt(int x, int y) => x switch
        {
            0 => new SKColor(255, 0, 0),
            1 => new SKColor(0, 255, 0),
            2 => new SKColor(0, 0, 255),
            _ => y == 0 ? new SKColor(128, 128, 128) : new SKColor(255, 255, 255),
        };
        var dib = BuildDib(w, h, 16, topDown, colorAt: ColorAt);

        var png = ClipboardImageCodec.ConvertDibToPng(dib);

        Assert.NotNull(png);
        using var bmp = SKBitmap.Decode(png);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            AssertColor(new SKColor(ColorAt(x, y).Red, ColorAt(x, y).Green, ColorAt(x, y).Blue, 255), bmp.GetPixel(x, y), tolerance: 9);
    }

    [Fact]
    public void Dib16_Bitfields565_DecodesChannels()
    {
        uint[] masks = [0xF800u, 0x07E0u, 0x001Fu];
        var dib = BuildDib(4, 2, 16, topDown: true, compression: 3, masks: masks, colorAt: (x, y) => new SKColor((byte)(x * 85), (byte)(y * 255), 120));

        var png = ClipboardImageCodec.ConvertDibToPng(dib);

        Assert.NotNull(png);
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(4, bmp.Width);
        Assert.Equal(2, bmp.Height);
        for (int y = 0; y < 2; y++)
        for (int x = 0; x < 4; x++)
            AssertColor(new SKColor((byte)(x * 85), (byte)(y * 255), 120, 255), bmp.GetPixel(x, y), tolerance: 9);
    }

    [Theory]
    [InlineData(40, 6u)] // BITMAPINFOHEADER + 4 个紧跟在头后的掩码（BI_ALPHABITFIELDS）
    [InlineData(108, 3u)] // BITMAPV4HEADER 自带 alpha 掩码
    [InlineData(124, 6u)] // BITMAPV5HEADER
    public void Dib32_Bitfields_WithRealAlpha_PreservesTransparency(int headerSize, uint compression)
    {
        uint[] masks = [0x00FF0000u, 0x0000FF00u, 0x000000FFu, 0xFF000000u];
        SKColor ColorAt(int x, int y) => x switch
        {
            0 => new SKColor(230, 80, 40, 255),
            1 => new SKColor(200, 100, 50, 128),
            2 => new SKColor(10, 20, 30, 0),
            _ => new SKColor(255, 255, 255, 255),
        };
        var dib = BuildDib(4, 1, 32, topDown: false, compression: compression, masks: masks, headerSize: headerSize, colorAt: ColorAt);

        var png = ClipboardImageCodec.ConvertDibToPng(dib);

        Assert.NotNull(png);
        using var bmp = SKBitmap.Decode(png);
        AssertColor(ColorAt(0, 0), bmp.GetPixel(0, 0));
        var half = bmp.GetPixel(1, 0);
        Assert.InRange(half.Alpha, 126, 130);
        AssertColor(new SKColor(200, 100, 50, half.Alpha), half, tolerance: 3, checkAlpha: false);
        Assert.Equal(0, bmp.GetPixel(2, 0).Alpha);
        AssertColor(ColorAt(3, 0), bmp.GetPixel(3, 0));
    }

    [Fact]
    public void Dib32_Bitfields_AllZeroAlpha_BecomesOpaque()
    {
        uint[] masks = [0x00FF0000u, 0x0000FF00u, 0x000000FFu, 0xFF000000u];
        var dib = BuildDib(3, 1, 32, compression: 6, masks: masks, colorAt: (x, y) => new SKColor((byte)(40 + x * 70), 120, 200, 0));

        var png = ClipboardImageCodec.ConvertDibToPng(dib);

        Assert.NotNull(png);
        using var bmp = SKBitmap.Decode(png);
        for (int x = 0; x < 3; x++)
            AssertColor(new SKColor((byte)(40 + x * 70), 120, 200, 255), bmp.GetPixel(x, 0));
    }

    [Fact]
    public void Dib32_Bitfields_V2Header_DoesNotReadAlphaMaskFromPixelData()
    {
        // BITMAPV2INFOHEADER（52 字节）只有 3 个颜色掩码，偏移 52 起已是像素。
        uint[] masks = [0x00FF0000u, 0x0000FF00u, 0x000000FFu];
        var dib = BuildDib(2, 1, 32, compression: 3, masks: masks, headerSize: 52,
            colorAt: (x, y) => new SKColor((byte)(230 - x * 30), 80, 40, 255));

        var png = ClipboardImageCodec.ConvertDibToPng(dib);

        Assert.NotNull(png);
        using var bmp = SKBitmap.Decode(png);
        AssertColor(new SKColor(230, 80, 40, 255), bmp.GetPixel(0, 0));
        AssertColor(new SKColor(200, 80, 40, 255), bmp.GetPixel(1, 0));
    }

    [Fact]
    public void ConvertedClipboardPng_ImportsAsImageTicket()
    {
        const int w = 48, h = 32;
        var dib = BuildDib(w, h, 32, topDown: false, colorAt: (x, y) => new SKColor((byte)(x * 5 % 250), (byte)(y * 7 % 250), 140, 0));
        var png = ClipboardImageCodec.ConvertDibToPng(dib);
        Assert.NotNull(png);

        using var store = new SourceStore();
        var service = new ImportService(store);
        Assert.Equal(TicketKind.Image, service.Probe(png).Kind);
        var ticket = service.CreateTicket(png, "剪贴板图片", TicketKind.Image, 1, 1, autoTrim: false, usableRect: new MmRect(8, 8, 194, 136.5), fromClipboard: true);
        Assert.Equal(w, ticket.SourcePixelWidth);
        Assert.Equal(h, ticket.SourcePixelHeight);
        Assert.Equal("剪贴板图片", ticket.DisplayName);
    }

    [Fact]
    public void IsPng_ValidatesFullSignature()
    {
        var blank = TestHelpers.EncodePng(TestHelpers.MakeBitmap(2, 2, SKColors.White));
        Assert.True(ClipboardImageCodec.IsPng(blank));
        Assert.False(ClipboardImageCodec.IsPng(null));
        Assert.False(ClipboardImageCodec.IsPng([]));
        Assert.False(ClipboardImageCodec.IsPng(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A }));
        var broken = (byte[])blank.Clone();
        broken[7] = 0x00;
        Assert.False(ClipboardImageCodec.IsPng(broken));
        Assert.False(ClipboardImageCodec.IsPng([0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0]));
    }

    [Fact]
    public void ConvertDibToPng_RejectsMalformedOrUnsupportedData()
    {
        var valid = BuildDib(4, 3, 32);
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(null));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng([]));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(valid.AsSpan(0, 39).ToArray()));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(valid.AsSpan(0, valid.Length - 1).ToArray()));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt32(valid, 4, 0)));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt32(valid, 4, 100000)));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt32(valid, 8, 0)));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt32(valid, 8, int.MinValue)));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt16(valid, 12, 2)));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt16(valid, 14, 8)));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt32(valid, 16, 1))); // RLE 不支持，交回系统回退
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt32(valid, 0, 64)));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(BuildDib(4, 3, 32, compression: 6, masks: [0x00FF0000u, 0x0000FF00u, 0x000000FFu, 0x00000001u]))); // alpha 与蓝色重叠
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(BuildDib(4, 3, 32, compression: 3, masks: [0x00F000F0u, 0x0000FF00u, 0x0000000Fu]))); // 掩码位段不连续
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(BuildDib(4, 3, 32, compression: 3, masks: [0u, 0x0000FF00u, 0x000000FFu])));
        Assert.Null(ClipboardImageCodec.ConvertDibToPng(WithInt32(BuildDib(3, 2, 24), 16, 3))); // 24 位 bitfields 不支持
    }

    private static void AssertColor(SKColor expected, SKColor actual, int tolerance = 0, bool checkAlpha = true)
    {
        bool ok = Math.Abs(expected.Red - actual.Red) <= tolerance
            && Math.Abs(expected.Green - actual.Green) <= tolerance
            && Math.Abs(expected.Blue - actual.Blue) <= tolerance
            && (!checkAlpha || Math.Abs(expected.Alpha - actual.Alpha) <= tolerance);
        Assert.True(ok, $"expected {expected}, actual {actual}, tolerance {tolerance}");
    }

    private static byte[] WithInt32(byte[] source, int offset, int value)
    {
        var copy = (byte[])source.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }

    private static byte[] WithInt16(byte[] source, int offset, short value)
    {
        var copy = (byte[])source.Clone();
        BinaryPrimitives.WriteInt16LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }

    private static byte[] BuildDib(
        int width, int height, int bitCount, bool topDown = false, uint compression = 0,
        uint[]? masks = null, int headerSize = 40, Func<int, int, SKColor>? colorAt = null)
    {
        colorAt ??= (x, y) => new SKColor((byte)(30 + x * 35), (byte)(70 + y * 45), (byte)(170 - x * 25), 255);
        int bytesPerPixel = bitCount / 8;
        int stride = ((width * bytesPerPixel + 3) / 4) * 4;
        int rowCount = Math.Abs(height);
        uint[]? actualMasks = null;
        if (compression != 0)
        {
            actualMasks = masks ?? (bitCount == 16
                ? [0xF800u, 0x07E0u, 0x001Fu, 0x0000u]
                : [0x00FF0000u, 0x0000FF00u, 0x000000FFu, compression == 6 ? 0xFF000000u : 0u]);
        }
        int maskBytes = headerSize == 40 && compression != 0 ? actualMasks!.Length * 4 : 0;
        if (headerSize >= 52 && compression != 0 && headerSize < 40 + actualMasks!.Length * 4) throw new ArgumentException("header too small");
        int pixelOffset = headerSize + maskBytes;
        uint rMask = 0, gMask = 0, bMask = 0, aMask = 0;
        if (actualMasks != null)
        {
            rMask = actualMasks[0]; gMask = actualMasks[1]; bMask = actualMasks[2]; aMask = actualMasks.Length > 3 ? actualMasks[3] : 0;
        }
        var dib = new byte[pixelOffset + stride * rowCount];
        var span = dib.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(span, headerSize);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(8), topDown ? -height : height);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(12), 1);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(14), (short)bitCount);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(16), compression);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(20), (uint)(stride * rowCount));
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(24), 2835);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(28), 2835);
        if (actualMasks != null)
        {
            for (int i = 0; i < actualMasks.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(40 + i * 4), actualMasks[i]);
        }
        for (int y = 0; y < rowCount; y++)
        {
            int sourceRow = topDown ? y : rowCount - 1 - y;
            int rowBase = pixelOffset + sourceRow * stride;
            for (int x = 0; x < width; x++)
            {
                var c = colorAt(x, y);
                int o = rowBase + x * bytesPerPixel;
                if (bitCount == 24)
                {
                    span[o] = c.Blue; span[o + 1] = c.Green; span[o + 2] = c.Red;
                }
                else if (compression == 0 && bitCount == 32)
                {
                    span[o] = c.Blue; span[o + 1] = c.Green; span[o + 2] = c.Red; span[o + 3] = c.Alpha;
                }
                else
                {
                    uint packed = compression == 0
                        ? PackChannel(c.Red, 0x7C00u) | PackChannel(c.Green, 0x03E0u) | PackChannel(c.Blue, 0x001Fu)
                        : PackChannel(c.Red, rMask) | PackChannel(c.Green, gMask) | PackChannel(c.Blue, bMask) | PackChannel(c.Alpha, aMask);
                    if (bytesPerPixel == 2) BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(o, 2), (ushort)packed);
                    else BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(o, 4), packed);
                }
            }
            int used = width * bytesPerPixel;
            if (used < stride) span.Slice(rowBase + used, stride - used).Fill(0xA5); // 行填充字节必须被忽略
        }
        return dib;
    }

    private static uint PackChannel(byte value, uint mask)
    {
        if (mask == 0) return 0;
        int shift = BitOperations.TrailingZeroCount(mask);
        int bits = BitOperations.PopCount(mask);
        if (bits >= 32) return ((uint)value) << shift;
        uint max = (1u << bits) - 1;
        uint v = (uint)Math.Round(value * max / 255.0);
        return (v << shift) & mask;
    }
}