namespace LitePrint.Core;

/// <summary>纸面坐标点，单位毫米，原点为纸张左上角，Y 向下。</summary>
public readonly record struct MmPoint(double X, double Y)
{
    public static MmPoint operator +(MmPoint a, MmPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static MmPoint operator -(MmPoint a, MmPoint b) => new(a.X - b.X, a.Y - b.Y);
    public static MmPoint operator *(MmPoint a, double k) => new(a.X * k, a.Y * k);
}

/// <summary>纸面矩形，单位毫米，原点为纸张左上角。</summary>
public readonly record struct MmRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double CenterX => X + Width / 2;
    public double CenterY => Y + Height / 2;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public double Area => Math.Max(0, Width) * Math.Max(0, Height);

    public static MmRect FromCenter(double cx, double cy, double w, double h) =>
        new(cx - w / 2, cy - h / 2, w, h);

    public bool Contains(MmPoint p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;
    public bool Contains(MmRect r) => r.X >= X && r.Y >= Y && r.Right <= Right && r.Bottom <= Bottom;

    public MmRect Inflate(double d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);

    public MmRect Intersect(MmRect o)
    {
        double x = Math.Max(X, o.X);
        double y = Math.Max(Y, o.Y);
        double r = Math.Min(Right, o.Right);
        double b = Math.Min(Bottom, o.Bottom);
        return r > x && b > y ? new MmRect(x, y, r - x, b - y) : new MmRect(x, y, 0, 0);
    }

    public bool IntersectsWith(MmRect o) => X < o.Right && Right > o.X && Y < o.Bottom && Bottom > o.Y;
}

public static class Units
{
    public const double MmPerInch = 25.4;
    public const double PtPerMm = 72.0 / 25.4;
    public const double DipPerMm = 96.0 / 25.4;

    public static double MmToPt(double mm) => mm * 72.0 / 25.4;
    public static double PtToMm(double pt) => pt * 25.4 / 72.0;
    public static double MmToDip(double mm) => mm * 96.0 / 25.4;
    public static double DipToMm(double dip) => dip * 25.4 / 96.0;

    /// <summary>把角度规范到 [0, 360)。</summary>
    public static double NormalizeAngle(double degrees)
    {
        double a = degrees % 360.0;
        if (a < 0) a += 360.0;
        if (a >= 360.0 - 1e-9) a = 0;
        return a;
    }

    /// <summary>顺时针旋转向量（屏幕坐标 Y 向下）。</summary>
    public static (double X, double Y) RotateVector(double x, double y, double degrees)
    {
        double rad = degrees * Math.PI / 180.0;
        double c = Math.Cos(rad), s = Math.Sin(rad);
        return (x * c - y * s, x * s + y * c);
    }
}
