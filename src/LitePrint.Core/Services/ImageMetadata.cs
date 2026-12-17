namespace LitePrint.Core;

public sealed record ImageMetadata(
    int PixelWidth,
    int PixelHeight,
    double? DpiX,
    double? DpiY,
    int Orientation,
    bool HasReliableDpi)
{
    public double NaturalWidthMm => PixelWidth / (HasReliableDpi && DpiX is { } x ? x : 96.0) * 25.4;
    public double NaturalHeightMm => PixelHeight / (HasReliableDpi && DpiY is { } y ? y : 96.0) * 25.4;
    /// <summary>EXIF 5–8 会交换横纵轴；摆正后的物理宽高必须按摆正后的像素与对应 DPI 计算。</summary>
    public bool SwapsAxesWhenUpright => Orientation is >= 5 and <= 8;
    public double UprightNaturalWidthMm => (SwapsAxesWhenUpright ? PixelHeight : PixelWidth) / (HasReliableDpi && (SwapsAxesWhenUpright ? DpiY : DpiX) is { } x ? x : 96.0) * 25.4;
    public double UprightNaturalHeightMm => (SwapsAxesWhenUpright ? PixelWidth : PixelHeight) / (HasReliableDpi && (SwapsAxesWhenUpright ? DpiX : DpiY) is { } y ? y : 96.0) * 25.4;
}

/// <summary>
/// 仅解析 PNG/JPEG 的 DPI 与 EXIF 方向，不依赖解码器。
/// 可靠性规则：PNG pHYs 且 unit=米；JPEG JFIF density units=1(英寸)/2(厘米) 或 EXIF ResolutionUnit=2/3；
/// 没有单位或全 0 的密度只表示宽高比，视为“尺寸未确定”。DPI 超出 50–2400 也视为不可靠。
/// </summary>
public static class ImageMetadataReader
{
    public const int MinReliableDpi = 50;
    public const int MaxReliableDpi = 2400;

    public static bool IsPng(ReadOnlySpan<byte> b) => b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A;
    public static bool IsJpeg(ReadOnlySpan<byte> b) => b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;
    public static bool IsPdf(ReadOnlySpan<byte> b)
    {
        if (b.Length < 5) return false;
        // 允许 PDF 头部前有少量 BOM/空白
        int limit = Math.Min(b.Length - 4, 1024);
        for (int i = 0; i < limit; i++)
        {
            if (b[i] == (byte)'%' && b[i + 1] == (byte)'P' && b[i + 2] == (byte)'D' && b[i + 3] == (byte)'F') return true;
        }
        return false;
    }

    public static ImageMetadata Parse(byte[] bytes, int pixelWidth, int pixelHeight)
    {
        int orientation = 1;
        double? dpiX = null, dpiY = null;
        bool reliable = false;
        try
        {
            if (IsPng(bytes))
            {
                if (TryReadPngPhys(bytes, out var px, out var py, out var unit) && unit == 1 && px > 0 && py > 0)
                {
                    dpiX = px * 0.0254; dpiY = py * 0.0254;
                    reliable = InRange(dpiX.Value) && InRange(dpiY.Value);
                }
            }
            else if (IsJpeg(bytes))
            {
                var segs = ReadJpegSegments(bytes);
                // EXIF 优先（更完整），否则 JFIF
                foreach (var (marker, start, len) in segs)
                {
                    if (marker == 0xE1 && len > 14 && bytes[start] == (byte)'E' && bytes[start + 1] == (byte)'x' && bytes[start + 2] == (byte)'i' && bytes[start + 3] == (byte)'f' && bytes[start + 4] == 0 && bytes[start + 5] == 0)
                    {
                        ParseExif(bytes, start + 6, len - 6, out orientation, out var exifX, out var exifY, out var unit);
                        if (exifX > 0 && exifY > 0 && (unit == 2 || unit == 3))
                        {
                            double k = unit == 3 ? 2.54 : 1.0;
                            dpiX = exifX * k; dpiY = exifY * k;
                            reliable = InRange(dpiX.Value) && InRange(dpiY.Value);
                        }
                    }
                }
                if (!reliable)
                {
                    foreach (var (marker, start, len) in segs)
                    {
                        if (marker == 0xE0 && len >= 12 && bytes[start] == (byte)'J' && bytes[start + 1] == (byte)'F' && bytes[start + 2] == (byte)'I' && bytes[start + 3] == (byte)'F' && bytes[start + 4] == 0)
                        {
                            int units = bytes[start + 7];
                            int xd = (bytes[start + 8] << 8) | bytes[start + 9];
                            int yd = (bytes[start + 10] << 8) | bytes[start + 11];
                            if (xd > 0 && yd > 0 && units == 1)
                            {
                                dpiX = xd; dpiY = yd; reliable = InRange(dpiX.Value) && InRange(dpiY.Value);
                            }
                            else if (xd > 0 && yd > 0 && units == 2)
                            {
                                dpiX = xd * 2.54; dpiY = yd * 2.54; reliable = InRange(dpiX.Value) && InRange(dpiY.Value);
                            }
                            break;
                        }
                    }
                }
            }
        }
        catch
        {
            // 元数据损坏不应阻止导入：按尺寸未确定处理
            reliable = false;
            dpiX = dpiY = null;
        }
        if (orientation < 1 || orientation > 8) orientation = 1;
        return new ImageMetadata(pixelWidth, pixelHeight, reliable ? dpiX : null, reliable ? dpiY : null, orientation, reliable);
    }

    private static bool InRange(double dpi) => dpi >= MinReliableDpi && dpi <= MaxReliableDpi;

    private static bool TryReadPngPhys(byte[] b, out int xppm, out int yppm, out int unit)
    {
        xppm = yppm = unit = 0;
        int pos = 8;
        while (pos + 8 <= b.Length)
        {
            int len = (b[pos] << 24) | (b[pos + 1] << 16) | (b[pos + 2] << 8) | b[pos + 3];
            if (len < 0) return false;
            string type = System.Text.Encoding.ASCII.GetString(b, pos + 4, 4);
            int data = pos + 8;
            if (data + len > b.Length) return false;
            if (type == "pHYs" && len >= 9)
            {
                xppm = (b[data] << 24) | (b[data + 1] << 16) | (b[data + 2] << 8) | b[data + 3];
                yppm = (b[data + 4] << 24) | (b[data + 5] << 16) | (b[data + 6] << 8) | b[data + 7];
                unit = b[data + 8];
                return true;
            }
            if (type == "IDAT" || type == "IEND") return false;
            pos = data + len + 4;
        }
        return false;
    }

    private static List<(byte Marker, int Start, int Len)> ReadJpegSegments(byte[] b)
    {
        var list = new List<(byte, int, int)>();
        int i = 2;
        while (i + 4 <= b.Length)
        {
            if (b[i] != 0xFF) break;
            while (i < b.Length && b[i] == 0xFF) i++;
            if (i >= b.Length) break;
            byte marker = b[i];
            if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) { i++; continue; }
            if (marker == 0xDA || marker == 0xD9) break;
            if (i + 2 >= b.Length) break;
            int len = (b[i + 1] << 8) | b[i + 2];
            int dataStart = i + 3;
            if (len < 2 || dataStart + (len - 2) > b.Length) break;
            if (marker >= 0xE0 && marker <= 0xEF) list.Add((marker, dataStart, len - 2));
            i = dataStart + (len - 2);
        }
        return list;
    }

    private static void ParseExif(byte[] b, int tiffStart, int len, out int orientation, out double xRes, out double yRes, out int unit)
    {
        orientation = 1; xRes = 0; yRes = 0; unit = 0;
        if (len < 8 || tiffStart + len > b.Length) return;
        bool little;
        if (b[tiffStart] == (byte)'I' && b[tiffStart + 1] == (byte)'I') little = true;
        else if (b[tiffStart] == (byte)'M' && b[tiffStart + 1] == (byte)'M') little = false;
        else return;
        if (Read16(b, tiffStart + 2, little) != 42) return;
        uint ifdOff = Read32(b, tiffStart + 4, little);
        if (ifdOff + 2 > len) return;
        int ifd = tiffStart + (int)ifdOff;
        int count = Read16(b, ifd, little);
        for (int i = 0; i < count; i++)
        {
            int e = ifd + 2 + i * 12;
            if (e + 12 > tiffStart + len || e + 12 > b.Length) break;
            int tag = Read16(b, e, little);
            int type = Read16(b, e + 2, little);
            uint cnt = Read32(b, e + 4, little);
            switch (tag)
            {
                case 0x0112:
                    if (type == 3) orientation = (int)Read16(b, e + 8, little);
                    break;
                case 0x011A:
                    xRes = ReadRational(b, e, type, cnt, tiffStart, len, little);
                    break;
                case 0x011B:
                    yRes = ReadRational(b, e, type, cnt, tiffStart, len, little);
                    break;
                case 0x0128:
                    if (type == 3) unit = (int)Read16(b, e + 8, little);
                    break;
            }
        }
    }

    private static double ReadRational(byte[] b, int entry, int type, uint count, int tiffStart, int len, bool little)
    {
        if (type == 5)
        {
            uint off = Read32(b, entry + 8, little);
            if (off + 8 > len) return 0;
            int p = tiffStart + (int)off;
            if (p + 8 > b.Length) return 0;
            uint num = Read32(b, p, little), den = Read32(b, p + 4, little);
            return den == 0 ? 0 : (double)num / den;
        }
        if (type == 3)
        {
            return Read16(b, entry + 8, little);
        }
        if (type == 4)
        {
            return Read32(b, entry + 8, little);
        }
        return 0;
    }

    private static int Read16(byte[] b, int o, bool little)
    {
        if (o < 0 || o + 2 > b.Length) return 0;
        return little ? b[o] | (b[o + 1] << 8) : (b[o] << 8) | b[o + 1];
    }

    private static uint Read32(byte[] b, int o, bool little)
    {
        if (o < 0 || o + 4 > b.Length) return 0;
        return little
            ? (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24))
            : ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
    }
}
