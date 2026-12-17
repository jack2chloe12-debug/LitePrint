namespace LitePrint.Core;

public enum TicketKind { Pdf, Image }

/// <summary>
/// 打印框内的一个票据对象。所有纸面尺寸/位置以毫米保存；裁剪为相对原始（已按 EXIF 摆正）位图的归一化矩形；
/// 旋转为顺时针角度；WidthMm/HeightMm 为未旋转内容在纸面上的尺寸；CenterXMm/CenterYMm 为内容中心在纸面上的位置。
/// 所有编辑都不修改源文件。
/// </summary>
public sealed class TicketItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TicketKind Kind { get; set; }
    /// <summary>文件来源路径；仅用于本次会话内防覆盖，绝不写入设置。</summary>
    public string? SourcePath { get; set; }
    /// <summary>位图缓存键，指向 SourceStore 中已摆正的原始页/图。</summary>
    public string SourceId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    /// <summary>PDF 页码（从 1 开始，便于显示）。</summary>
    public int PageIndex { get; set; } = 1;
    public int PageCount { get; set; } = 1;
    /// <summary>是否由导入时的保守自动去白边裁剪过（用于检查提示，不是用户手动裁剪）。</summary>
    public bool AutoTrimmed { get; set; }

    /// <summary>未裁剪整页在 100% 时的标称物理尺寸（mm）。无可靠 DPI 的图片仅为按 96 DPI 的参考尺寸，不可作为真实尺寸。</summary>
    public double NaturalWidthMm { get; set; }
    public double NaturalHeightMm { get; set; }
    /// <summary>尺寸是否有可靠来源（PDF 页面尺寸 / 图片 DPI）。</summary>
    public bool HasReliableSize { get; set; } = true;
    /// <summary>无可靠尺寸的图片在用户输入 mm 之前为 false。</summary>
    public bool SizeConfirmed { get; set; } = true;

    public int SourcePixelWidth { get; set; }
    public int SourcePixelHeight { get; set; }
    /// <summary>位图的实际分辨率（用于低清晰度提示）。</summary>
    public double RenderDpi { get; set; } = 300;

    // 归一化裁剪（相对 SourcePixel 尺寸，0..1）
    public double CropX { get; set; }
    public double CropY { get; set; }
    public double CropW { get; set; } = 1.0;
    public double CropH { get; set; } = 1.0;

    // 纸面几何（mm）
    public double WidthMm { get; set; }
    public double HeightMm { get; set; }
    public double CenterXMm { get; set; }
    public double CenterYMm { get; set; }
    /// <summary>顺时针旋转角度，[0,360)。</summary>
    public double RotationDegrees { get; set; }

    public bool IsCropped => CropX > 1e-6 || CropY > 1e-6 || CropW < 1 - 1e-6 || CropH < 1 - 1e-6;
    public double CroppedNaturalWidthMm => NaturalWidthMm * CropW;
    public double CroppedNaturalHeightMm => NaturalHeightMm * CropH;
    public double CropPercentW => CropW * 100;
    public double CropPercentH => CropH * 100;

    /// <summary>相对 100% 标称尺寸的缩放百分比；无可靠尺寸的图片没有物理 100%，返回 null。</summary>
    public double? ScalePercent
    {
        get
        {
            if (!HasReliableSize) return null;
            double basis = CroppedNaturalWidthMm;
            if (basis <= 1e-9 || WidthMm <= 0) return null;
            return WidthMm / basis * 100.0;
        }
    }

    /// <summary>旋转后内容在纸面上的轴对齐外接矩形。</summary>
    public MmRect GetBoundsMm()
    {
        double rad = RotationDegrees * Math.PI / 180.0;
        double c = Math.Abs(Math.Cos(rad)), s = Math.Abs(Math.Sin(rad));
        double w = WidthMm * c + HeightMm * s;
        double h = WidthMm * s + HeightMm * c;
        return MmRect.FromCenter(CenterXMm, CenterYMm, w, h);
    }

    /// <summary>返回顺时针旋转后内容四角：左上、右上、右下、左下。</summary>
    public MmPoint[] GetCorners()
    {
        double hw = WidthMm / 2, hh = HeightMm / 2;
        var local = new (double x, double y)[] { (-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh) };
        var result = new MmPoint[4];
        for (int i = 0; i < 4; i++)
        {
            var (rx, ry) = Units.RotateVector(local[i].x, local[i].y, RotationDegrees);
            result[i] = new MmPoint(CenterXMm + rx, CenterYMm + ry);
        }
        return result;
    }

    public MmPoint GetCorner(int index)
    {
        double hw = WidthMm / 2, hh = HeightMm / 2;
        (double x, double y) local = index switch
        {
            0 => (-hw, -hh),
            1 => (hw, -hh),
            2 => (hw, hh),
            _ => (-hw, hh)
        };
        var (rx, ry) = Units.RotateVector(local.x, local.y, RotationDegrees);
        return new MmPoint(CenterXMm + rx, CenterYMm + ry);
    }

    /// <summary>旋转手柄位置：未旋转时的上方中点外侧 6mm（随内容一起旋转）。</summary>
    public MmPoint GetRotateHandleMm(double offsetMm = 6.0)
    {
        var (rx, ry) = Units.RotateVector(0, -HeightMm / 2 - offsetMm, RotationDegrees);
        return new MmPoint(CenterXMm + rx, CenterYMm + ry);
    }

    public bool ContainsPoint(MmPoint p)
    {
        var (rx, ry) = Units.RotateVector(p.X - CenterXMm, p.Y - CenterYMm, -RotationDegrees);
        return Math.Abs(rx) <= WidthMm / 2 && Math.Abs(ry) <= HeightMm / 2;
    }

    /// <summary>等比适应给定矩形并居中（保持当前旋转）。</summary>
    public void FitToRect(MmRect rect)
    {
        if (rect.IsEmpty || WidthMm <= 1e-9 || HeightMm <= 1e-9) return;
        var b = GetBoundsMm();
        double k = Math.Min(rect.Width / b.Width, rect.Height / b.Height);
        if (double.IsFinite(k) && k > 0)
        {
            WidthMm *= k;
            HeightMm *= k;
        }
        CenterXMm = rect.CenterX;
        CenterYMm = rect.CenterY;
    }

    /// <summary>等比适应给定矩形的宽度（保持旋转），并在矩形内居中。</summary>
    public void FitWidth(MmRect rect)
    {
        if (rect.IsEmpty) return;
        var b = GetBoundsMm();
        if (b.Width <= 1e-9) return;
        double k = rect.Width / b.Width;
        WidthMm *= k; HeightMm *= k;
        CenterXMm = rect.CenterX; CenterYMm = rect.CenterY;
    }

    public void FitHeight(MmRect rect)
    {
        if (rect.IsEmpty) return;
        var b = GetBoundsMm();
        if (b.Height <= 1e-9) return;
        double k = rect.Height / b.Height;
        WidthMm *= k; HeightMm *= k;
        CenterXMm = rect.CenterX; CenterYMm = rect.CenterY;
    }

    /// <summary>恢复标称 100% 尺寸并居中到给定矩形；无可靠尺寸时返回 false。</summary>
    public bool ResetToOriginalSize(MmRect rect)
    {
        if (!HasReliableSize) return false;
        WidthMm = CroppedNaturalWidthMm;
        HeightMm = CroppedNaturalHeightMm;
        CenterXMm = rect.CenterX;
        CenterYMm = rect.CenterY;
        SizeConfirmed = true;
        return true;
    }

    /// <summary>以锚点（纸面 mm）为中心缩放：锚点处纸面位置保持不动。</summary>
    public void ScaleAround(MmPoint anchor, double factor)
    {
        if (!double.IsFinite(factor) || factor <= 0) return;
        double newW = WidthMm * factor, newH = HeightMm * factor;
        if (newW < 1.0 || newH < 1.0) return; // 最小 1mm，避免退化
        if (newW > 2000 || newH > 2000) return;
        WidthMm = newW; HeightMm = newH;
        CenterXMm = anchor.X + (CenterXMm - anchor.X) * factor;
        CenterYMm = anchor.Y + (CenterYMm - anchor.Y) * factor;
    }

    /// <summary>按目标纸面外接宽/高（mm）等比缩放，锚点为当前中心。传入 null 表示该维不变。</summary>
    public void SetBoundingSize(double? targetWidthMm, double? targetHeightMm)
    {
        var b = GetBoundsMm();
        double k = 1.0;
        if (targetWidthMm is { } tw && tw > 0 && b.Width > 1e-9) k = tw / b.Width;
        else if (targetHeightMm is { } th && th > 0 && b.Height > 1e-9) k = th / b.Height;
        if (!double.IsFinite(k) || k <= 0) return;
        double newW = WidthMm * k, newH = HeightMm * k;
        if (newW < 1 || newH < 1 || newW > 2000 || newH > 2000) return;
        WidthMm = newW; HeightMm = newH;
        if (!HasReliableSize) SizeConfirmed = true;
    }

    public void SetRotation(double degrees) => RotationDegrees = Units.NormalizeAngle(degrees);

    /// <summary>
    /// 应用新的归一化裁剪矩形（相对整页）。保持纸面像素密度不变，并让保留区域在纸面上的位置保持不动。
    /// </summary>
    public void ApplyCrop(double nx, double ny, double nw, double nh)
    {
        nx = Math.Clamp(nx, 0, 1); ny = Math.Clamp(ny, 0, 1);
        nw = Math.Clamp(nw, 0.01, 1 - nx); nh = Math.Clamp(nh, 0.01, 1 - ny);
        if (NaturalWidthMm <= 0 || NaturalHeightMm <= 0 || CropW <= 0 || CropH <= 0) return;

        double sx = WidthMm / (NaturalWidthMm * CropW); // 每自然 mm 对应纸面 mm
        double sy = HeightMm / (NaturalHeightMm * CropH);
        double dxLocal = ((nx + nw / 2) - (CropX + CropW / 2)) * NaturalWidthMm * sx;
        double dyLocal = ((ny + nh / 2) - (CropY + CropH / 2)) * NaturalHeightMm * sy;
        var (rx, ry) = Units.RotateVector(dxLocal, dyLocal, RotationDegrees);
        CenterXMm += rx; CenterYMm += ry;

        CropX = nx; CropY = ny; CropW = nw; CropH = nh;
        WidthMm = NaturalWidthMm * nw * sx;
        HeightMm = NaturalHeightMm * nh * sy;
    }

    public void RestoreOriginalContent()
    {
        if (CropX == 0 && CropY == 0 && CropW == 1 && CropH == 1) return;
        ApplyCrop(0, 0, 1, 1);
    }

    /// <summary>按当前纸面尺寸估算的有效分辨率（像素/英寸）。</summary>
    public double EffectiveDpi
    {
        get
        {
            if (WidthMm <= 1e-9 || SourcePixelWidth <= 0) return 0;
            double px = SourcePixelWidth * CropW;
            return px / (WidthMm / 25.4);
        }
    }

    public TicketItem Clone() => (TicketItem)MemberwiseClone();
}
