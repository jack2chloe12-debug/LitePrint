using System.Buffers.Binary;
using System.Numerics;
using SkiaSharp;

namespace LitePrint.Core;

/// <summary>
/// 把剪贴板里的 DIB（CF_DIB / CF_DIBV5）解码成 PNG 字节，并校验 PNG 签名。
/// 不直接信任系统剪贴板位图的 alpha：很多截图以 BI_RGB + alpha=0 写入 DIB，
/// 按透明处理会得到一张全透明的“空白图”；这里把未实际使用的 alpha 视为不透明。
/// </summary>
public static class ClipboardImageCodec
{
    // shortcut: 单张剪贴板图像上限 1 亿像素，超限返回 null 交回系统剪贴板路径，避免畸形 DIB 头触发超大分配。
    private const long MaxPixels = 100_000_000;
    private const int MaxDimension = 32768;

    /// <summary>是否带合法 PNG 文件签名（至少 8 字节）。</summary>
    public static bool IsPng(byte[]? bytes) =>
        bytes is { Length: >= 8 }
        && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
        && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;

    /// <summary>
    /// 将未压缩的 16/24/32 位 DIB 转为 32 位 BGRA PNG；不支持的格式或损坏数据返回 null。
    /// 支持自上而下（负高度）、自下而上、BITMAPINFOHEADER/V2/V3/V4/V5 头部，
    /// BI_RGB、BI_BITFIELDS、BI_ALPHABITFIELDS 压缩方式。
    /// </summary>
    public static byte[]? ConvertDibToPng(byte[]? dib)
    {
        if (dib is not { Length: >= 40 }) return null;
        var span = dib.AsSpan();
        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(span);
        if (headerSize is not (40 or 52 or 56 or 108 or 124) || headerSize > dib.Length) return null;

        int width = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(4));
        int rawHeight = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(8));
        if (width <= 0 || rawHeight == 0) return null;
        bool topDown = rawHeight < 0;
        long heightLong = Math.Abs((long)rawHeight);
        if (width > MaxDimension || heightLong > MaxDimension || (long)width * heightLong > MaxPixels) return null;
        int height = (int)heightLong;
        if (BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(12)) != 1) return null;
        int bitCount = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(14));
        if (bitCount is not (16 or 24 or 32)) return null;
        uint compression = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16));
        if (compression is not (0 or 3 or 6)) return null;

        uint rMask, gMask, bMask, aMask = 0;
        int pixelOffset;
        if (compression == 0)
        {
            pixelOffset = headerSize;
            if (bitCount == 24) { rMask = 0x00FF0000; gMask = 0x0000FF00; bMask = 0x000000FF; }
            else if (bitCount == 16) { rMask = 0x7C00; gMask = 0x03E0; bMask = 0x001F; } // BI_RGB 16 位默认 5-5-5
            else { rMask = 0x00FF0000; gMask = 0x0000FF00; bMask = 0x000000FF; } // BGRX，alpha 字节未使用
        }
        else
        {
            if (bitCount == 24) return null;
            if (headerSize == 40)
            {
                int maskCount = compression == 6 ? 4 : 3;
                pixelOffset = 40 + maskCount * 4;
                if (dib.Length < pixelOffset) return null;
            }
            else
            {
                if (headerSize < 52) return null;
                if (compression == 6 && headerSize < 56) return null;
                pixelOffset = headerSize;
                if (dib.Length < 56) return null;
            }
            rMask = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(40));
            gMask = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(44));
            bMask = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(48));
            // V3 及以上的头部（≥56 字节）才自带 alpha 掩码；V2（52 字节）之后紧跟像素数据，不能把像素当掩码读。
            // 40 字节头部只有 BI_ALPHABITFIELDS 会在头部后额外带第 4 个 alpha 掩码。
            if (headerSize >= 56 || (headerSize == 40 && compression == 6))
                aMask = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(52));
        }

        uint limit = bitCount == 16 ? 0xFFFFu : 0xFFFFFFFFu;
        if (rMask == 0 || gMask == 0 || bMask == 0 || rMask > limit || gMask > limit || bMask > limit) return null;
        if ((rMask & gMask) != 0 || (rMask & bMask) != 0 || (gMask & bMask) != 0) return null;
        if (aMask != 0 && ((aMask & (rMask | gMask | bMask)) != 0 || aMask > limit)) return null;
        var red = MakeChannel(rMask);
        var green = MakeChannel(gMask);
        var blue = MakeChannel(bMask);
        Channel? alpha = aMask == 0 ? null : MakeChannel(aMask);
        if (red is null || green is null || blue is null || (aMask != 0 && alpha is null)) return null;

        int stride = ((width * bitCount + 31) / 32) * 4;
        long required = (long)pixelOffset + (long)stride * height;
        if (required > dib.Length) return null;

        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (bitmap.GetPixels() == IntPtr.Zero) return null;
        var pixels = SkiaCompat.GetWritablePixels(bitmap);
        int rowBytes = bitmap.RowBytes;
        bool anyAlpha = false;
        for (int y = 0; y < height; y++)
        {
            int sourceRow = topDown ? y : height - 1 - y;
            int rowStart = pixelOffset + sourceRow * stride;
            var row = pixels.Slice(y * rowBytes, width * 4);
            for (int x = 0; x < width; x++)
            {
                uint raw;
                if (bitCount == 24)
                {
                    int o = rowStart + x * 3;
                    raw = (uint)(span[o] | (span[o + 1] << 8) | (span[o + 2] << 16));
                }
                else if (bitCount == 16)
                {
                    raw = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(rowStart + x * 2, 2));
                }
                else
                {
                    raw = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(rowStart + x * 4, 4));
                }
                byte a = alpha is { } ac ? (byte)ReadChannel(ac, raw) : (byte)255;
                if (a != 0) anyAlpha = true;
                int d = x * 4;
                row[d] = ReadChannel(blue.Value, raw);
                row[d + 1] = ReadChannel(green.Value, raw);
                row[d + 2] = ReadChannel(red.Value, raw);
                row[d + 3] = a;
            }
        }

        if (alpha is not null)
        {
            // 截图工具常写 0 alpha 但 RGB 是完整不透明像素：整图没有任何非零 alpha 时按不透明处理。
            if (!anyAlpha)
            {
                for (int y = 0; y < height; y++)
                {
                    var row = pixels.Slice(y * rowBytes, width * 4);
                    for (int x = 0; x < width; x++) row[x * 4 + 3] = 255;
                }
            }
            else
            {
                // 真实带透明通道的位图需从直通色转为预乘 alpha。
                for (int y = 0; y < height; y++)
                {
                    var row = pixels.Slice(y * rowBytes, width * 4);
                    for (int x = 0; x < width; x++)
                    {
                        int d = x * 4;
                        int a = row[d + 3];
                        if (a == 255) continue;
                        row[d] = (byte)((row[d] * a + 127) / 255);
                        row[d + 1] = (byte)((row[d + 1] * a + 127) / 255);
                        row[d + 2] = (byte)((row[d + 2] * a + 127) / 255);
                    }
                }
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data?.ToArray();
    }

    private readonly record struct Channel(uint Mask, int Shift, int Bits);

    private static Channel? MakeChannel(uint mask)
    {
        if (mask == 0) return null;
        int shift = BitOperations.TrailingZeroCount(mask);
        int bits = BitOperations.PopCount(mask);
        uint compact = mask >> shift;
        if ((compact & (compact + 1)) != 0) return null; // 只支持连续位段
        return new Channel(mask, shift, bits);
    }

    private static byte ReadChannel(Channel channel, uint pixel)
    {
        uint value = (pixel & channel.Mask) >> channel.Shift;
        if (channel.Bits == 8) return (byte)value;
        if (channel.Bits > 8) return (byte)(value >> (channel.Bits - 8));
        uint max = (1u << channel.Bits) - 1;
        return (byte)((value * 255u + max / 2) / max);
    }
}