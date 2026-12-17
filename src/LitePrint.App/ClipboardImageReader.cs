using System.IO;
using System.Windows;
using LitePrint.Core;

namespace LitePrint.App;

/// <summary>
/// 从 WPF 剪贴板数据对象读取图片，优先无损 PNG，其次 CF_DIBV5 / CF_DIB。
/// 不依赖 Clipboard.ContainsImage / Clipboard.GetImage：它们对部分 24/32 位 DIB 返回 null，
/// 并把 alpha 字节全 0 的 32 位 BI_RGB 截图当成全透明图。
/// </summary>
public static class ClipboardImageReader
{
    private static readonly string[] PngFormats = ["PNG", "image/png"];
    private static readonly string[] DibV5Formats = ["Format17", "DeviceIndependentBitmapV5"];
    private static readonly string[] DibFormats = [DataFormats.Dib, "DeviceIndependentBitmap"];

    /// <summary>返回可直接交给 ImportService.Probe 的 PNG 字节；没有可识别图片时返回 null。</summary>
    public static byte[]? TryReadPng(IDataObject? data)
    {
        if (data == null) return null;
        foreach (string format in PngFormats)
        {
            byte[]? bytes = TryGetBytes(data, format);
            if (ClipboardImageCodec.IsPng(bytes)) return bytes;
        }
        foreach (string format in DibV5Formats)
        {
            byte[]? png = ClipboardImageCodec.ConvertDibToPng(TryGetBytes(data, format));
            if (png != null) return png;
        }
        foreach (string format in DibFormats)
        {
            byte[]? png = ClipboardImageCodec.ConvertDibToPng(TryGetBytes(data, format));
            if (png != null) return png;
        }
        return null;
    }

    private static byte[]? TryGetBytes(IDataObject data, string format)
    {
        try
        {
            if (!data.GetDataPresent(format, false)) return null;
            return ToBytes(data.GetData(format, false));
        }
        catch
        {
            return null;
        }
    }

    private static byte[]? ToBytes(object? value)
    {
        if (value is byte[] bytes) return bytes;
        if (value is MemoryStream memory) return memory.ToArray();
        if (value is Stream stream && stream.CanRead)
        {
            if (stream.CanSeek) stream.Position = 0;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
        return null;
    }
}