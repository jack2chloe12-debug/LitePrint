using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LitePrint.App.Controls;
using LitePrint.Core;
using SkiaSharp;

// 仅在独立临时工程运行，需引用 LitePrint.App 并启用 WPF。
internal static class Benchmark
{
    [STAThread]
    private static void Main(string[] args)
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        if (args.Length == 0)
        {
            using var bitmap = new SKBitmap(6000, 4000);
            bitmap.Erase(SKColors.White);
            var random = new Random(42);
            var pixels = bitmap.GetPixelSpan();
            for (int y = 400; y < 3600; y++)
            for (int x = 600; x < 5400; x++)
                random.NextBytes(pixels.Slice(y * bitmap.RowBytes + x * 4, 3));
            using var jpg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
            using var file = File.Open("test.jpg", FileMode.CreateNew);
            jpg.SaveTo(file);
            return;
        }

        var bytes = File.ReadAllBytes(args[0]);
        using var store = new SourceStore();
        var service = new ImportService(store);
        var state = new DocumentState();
        var view = new PageView { State = state, Store = store };
        var target = new RenderTargetBitmap(850, 1180, 96, 96, PixelFormats.Pbgra32);
        void Draw()
        {
            view.InvalidateVisual();
            view.Measure(new Size(850, 1180));
            view.Arrange(new Rect(0, 0, 850, 1180));
            view.UpdateLayout();
            target.Render(view);
        }

        Draw();
        long start = GC.GetTotalAllocatedBytes(true);
        var timer = Stopwatch.StartNew();
        void Mark(string label)
        {
            Console.Write($"{label}={timer.Elapsed.TotalMilliseconds:F1} ");
            timer.Restart();
        }

        var probe = service.Probe(bytes);
        var ticket = service.CreateTicket(bytes, "sample", probe.Kind, 1, probe.PageCount, true, new MmRect(8, 8, 194, 136.5));
        state.Top.Ticket = ticket;
        Mark("import");
        Draw();
        Mark("first");
        for (int i = 0; i < 10; i++)
        {
            ticket.CenterXMm += 0.3;
            ticket.WidthMm *= 1.001;
            ticket.HeightMm *= 1.001;
            Draw();
        }
        Mark("move10");
        view.InvalidateBitmaps();
        Draw();
        Mark("commit");
        ticket.RotationDegrees = 12;
        Draw();
        Mark("rotate");
        view.FinalPreview = true;
        view.PrintColorMode = PrintColorMode.Grayscale;
        Draw();
        Mark("gray");
        Console.WriteLine($"peakMiB={Process.GetCurrentProcess().PeakWorkingSet64 / 1048576.0:F1} " +
            $"allocMiB={(GC.GetTotalAllocatedBytes(true) - start) / 1048576.0:F1} bytes={bytes.Length} " +
            $"crop={ticket.CropX},{ticket.CropY},{ticket.CropW},{ticket.CropH}");
        if (view.GetBitmap(ticket, true) == null) throw new InvalidOperationException("灰度预览生成失败");
    }
}
