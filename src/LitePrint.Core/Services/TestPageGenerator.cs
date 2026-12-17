using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace LitePrint.Core;

/// <summary>打印机测试/校准页：检查进纸方向、可打印区域与纸面尺寸。由应用直接发送到打印机。</summary>
public static class TestPageGenerator
{
    public static byte[] BuildTestPage()
    {
        PdfExporter.EnsureFontResolver();
        using var doc = new PdfDocument();
        doc.Info.Title = "LitePrint 打印机测试页";
        doc.Info.Creator = "LitePrint";
        var page = doc.AddPage();
        page.Width = XUnit.FromMillimeter(PaperLayout.A4WidthMm);
        page.Height = XUnit.FromMillimeter(PaperLayout.A4HeightMm);
        using (var gfx = XGraphics.FromPdfPage(page))
        {
            gfx.DrawRectangle(XBrushes.White, 0, 0, Mm(210), Mm(297));
            var ink = new XSolidBrush(XColor.FromArgb(0x11, 0x18, 0x27));
            var muted = new XSolidBrush(XColor.FromArgb(0x64, 0x74, 0x8B));
            var accent = new XSolidBrush(XColor.FromArgb(0x0F, 0x76, 0x6E));
            var linePen = new XPen(XColor.FromArgb(0x11, 0x18, 0x27), Mm(0.25));
            var thinPen = new XPen(XColor.FromArgb(0x64, 0x74, 0x8B), Mm(0.18));
            var cutPen = new XPen(XColor.FromArgb(0x64, 0x74, 0x8B), Mm(0.2)) { DashPattern = new double[] { 4, 3 } };

            var title = new XFont("等线", 18, XFontStyleEx.Bold);
            var sub = new XFont("等线", 9.5, XFontStyleEx.Regular);
            var label = new XFont("等线", 8.5, XFontStyleEx.Regular);
            var body = new XFont("等线", 10.5, XFontStyleEx.Regular);
            var small = new XFont("等线", 8, XFontStyleEx.Regular);

            gfx.DrawString("轻印 LitePrint · 打印机测试页", title, ink, Mm(18), Mm(14), XStringFormats.TopLeft);
            gfx.DrawString("用于检查进纸方向、可打印区域与纸面尺寸。请使用完整 A4 纸；半张纸再利用仅限允许重复进纸的设备。", sub, muted, Mm(18), Mm(23), XStringFormats.TopLeft);

            // 顶部标尺：0 在 x=20mm，每 5mm 一刻度，每 10mm 标注
            double rulerY = 38;
            gfx.DrawLine(linePen, Mm(20), Mm(rulerY), Mm(190), Mm(rulerY));
            for (int mm = 0; mm <= 170; mm += 5)
            {
                double x = 20 + mm;
                bool major = mm % 10 == 0;
                gfx.DrawLine(major ? linePen : thinPen, Mm(x), Mm(rulerY), Mm(x), Mm(rulerY + (major ? 3.2 : 1.8)));
                if (major) gfx.DrawString(mm.ToString(), label, muted, Mm(x - 4), Mm(rulerY - 4.6), XStringFormats.TopLeft);
            }
            gfx.DrawString("顶部标尺（mm，0 起点在 x = 20 mm）", small, muted, Mm(20), Mm(rulerY + 4.4), XStringFormats.TopLeft);

            // 左侧标尺：0 在 y=58mm
            double rulerX = 14, rulerTop = 58;
            gfx.DrawLine(linePen, Mm(rulerX), Mm(rulerTop), Mm(rulerX), Mm(rulerTop + 180));
            for (int mm = 0; mm <= 180; mm += 5)
            {
                double y = rulerTop + mm;
                bool major = mm % 10 == 0;
                gfx.DrawLine(major ? linePen : thinPen, Mm(rulerX), Mm(y), Mm(rulerX + (major ? 3.2 : 1.8)), Mm(y));
                if (major) gfx.DrawString(mm.ToString(), label, muted, Mm(rulerX + 4), Mm(y - 2.0), XStringFormats.TopLeft);
            }
            gfx.DrawString("左侧标尺（mm，0 起点在 y = 58 mm）", small, muted, Mm(18), Mm(243), XStringFormats.TopLeft);

            // 100×100mm 校验方框
            double bx = 60, by = 70;
            gfx.DrawRectangle(linePen, Mm(bx), Mm(by), Mm(100), Mm(100));
            gfx.DrawString("100 × 100 mm 校验方框", new XFont("等线", 11, XFontStyleEx.Bold), accent, Mm(bx), Mm(by - 6.5), XStringFormats.TopLeft);
            gfx.DrawString("用直尺量取方框外沿：应为 100.0 mm × 100.0 mm。若明显偏大/偏小，请检查打印设置中的缩放（应为 100% / 实际大小）。", small, muted, Mm(bx), Mm(by + 102.5), XStringFormats.TopLeft);
            var center = new XGraphicsPath();
            center.AddLine(Mm(bx + 50), Mm(by), Mm(bx + 50), Mm(by + 100));
            center.AddLine(Mm(bx), Mm(by + 50), Mm(bx + 100), Mm(by + 50));
            var centerPen = new XPen(XColor.FromArgb(0x94, 0xA3, 0xB8), Mm(0.18)) { DashPattern = new double[] { 2, 2 } };
            gfx.DrawPath(centerPen, center);

            // 半张裁切线 y=148.5
            double cutY = 148.5;
            gfx.DrawLine(cutPen, Mm(18), Mm(cutY), Mm(192), Mm(cutY));
            gfx.DrawString("半张裁切线：距纸张顶边 148.5 mm（A4 纵向正中）", label, ink, Mm(60), Mm(cutY - 4.8), XStringFormats.TopLeft);

            // 上下方向标记
            gfx.DrawString("▲ 纸张顶部（先进入打印机的一端）", body, accent, Mm(18), Mm(46), XStringFormats.TopLeft);
            gfx.DrawString("上半张（上框区域）", label, muted, Mm(150), Mm(60), XStringFormats.TopLeft);
            gfx.DrawString("下半张（下框区域）", label, muted, Mm(150), Mm(276), XStringFormats.TopLeft);

            // 说明区
            double ty = 252;
            gfx.DrawString("使用说明", new XFont("等线", 10.5, XFontStyleEx.Bold), ink, Mm(18), Mm(ty), XStringFormats.TopLeft);
            gfx.DrawString("1. 打印本页后量取方框：应为 100.0 × 100.0 mm；裁切线应距顶边 148.5 mm。", small, ink, Mm(18), Mm(ty + 6), XStringFormats.TopLeft);
            gfx.DrawString("2. 若位置偏移，请在打印机设置中调整边距，并确认关闭\u201C适合页面/缩放\u201D（选 100% 实际大小）。", small, ink, Mm(18), Mm(ty + 11.5), XStringFormats.TopLeft);
            gfx.DrawString("3. 半张纸再利用：将已有内容的半张按正确方向放回纸盒，先打印一页测试页确认方向后再正式打印。", small, ink, Mm(18), Mm(ty + 17), XStringFormats.TopLeft);
            gfx.DrawString("本页为脱敏校准样本，不含任何个人票据内容。", small, muted, Mm(18), Mm(ty + 24), XStringFormats.TopLeft);
        }
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    private static double Mm(double mm) => Units.MmToPt(mm);
}
