using Avalonia;

namespace DatumForge.App.Controls;

/// <summary>Clips screen-space geometry before the renderer expands strokes and dashes.</summary>
public static class ViewportClip
{
    public static bool Segment(Rect bounds, ref Point first, ref Point last)
    {
        if (bounds.Contains(first) && bounds.Contains(last)) return true;
        var (x1, y1) = first;
        var (x2, y2) = last;
        if (!double.IsFinite(x2 - x1) || !double.IsFinite(y2 - y1)) return false;
        if (!ClipAxis(ref x1, ref y1, ref x2, ref y2, bounds.Left, bounds.Right) ||
            !ClipAxis(ref y1, ref x1, ref y2, ref x2, bounds.Top, bounds.Bottom)) return false;
        first = new Point(x1, y1);
        last = new Point(x2, y2);
        return true;
    }

    private static bool ClipAxis(ref double a, ref double u, ref double b, ref double v, double min, double max)
    {
        if ((a < min && b < min) || (a > max && b > max)) return false;
        var left = Math.Clamp(a, min, max);
        var right = Math.Clamp(b, min, max);
        if (left == a && right == b) return true;

        // Solve at the actual edges. On very long lines the two intersection
        // parameters can round to the same double even a full viewport apart.
        var slope = (v - u) / (b - a);
        var intercept = Math.Abs(a) < Math.Abs(b)
            ? Math.FusedMultiplyAdd(-slope, a, u)
            : Math.FusedMultiplyAdd(-slope, b, v);
        if (!double.IsFinite(intercept)) return false;
        var low = Math.Min(u, v);
        var high = Math.Max(u, v);
        if (left != a) u = Math.Clamp(Math.FusedMultiplyAdd(slope, left, intercept), low, high);
        if (right != b) v = Math.Clamp(Math.FusedMultiplyAdd(slope, right, intercept), low, high);
        a = left;
        b = right;
        return true;
    }

    // Four sides can cut a circle twice each. The requested start may split one visible piece.
    public const int MaxArcSections = 5;
    public readonly record struct ArcSection(double Offset, double Length);

    /// <summary>Offsets and lengths are positive radians measured along the signed sweep.</summary>
    public static int ArcSections(Rect bounds, Point center, double radius, double start, double sweep,
        Span<ArcSection> sections)
    {
        var length = Math.Abs(sweep);
        if (!double.IsFinite(radius) || radius <= 0 || !double.IsFinite(center.X) || !double.IsFinite(center.Y) ||
            !double.IsFinite(start) || length is not (> 0 and <= Math.Tau)) return 0;

        var dx = Math.Abs(center.X - bounds.Center.X);
        var dy = Math.Abs(center.Y - bounds.Center.Y);
        var halfWidth = bounds.Width / 2;
        var halfHeight = bounds.Height / 2;
        if (dx > radius + halfWidth || dy > radius + halfHeight ||
            radius > double.Hypot(dx + halfWidth, dy + halfHeight)) return 0;

        if (dx + radius <= halfWidth && dy + radius <= halfHeight)
        {
            sections[0] = new(0, length);
            return 1;
        }

        // Between consecutive edge crossings the entire curve is either inside or outside.
        // Cut at the supporting lines too, then merge adjacent inside intervals.
        Span<double> cuts = stackalloc double[10];
        cuts[0] = 0;
        cuts[1] = length;
        var count = 2;
        var sign = Math.Sign(sweep);
        void Cut(double angle, Span<double> values)
        {
            var offset = sign * (angle - start) % Math.Tau;
            if (offset < 0) offset += Math.Tau;
            if (offset > 0 && offset < length) values[count++] = offset;
        }

        foreach (var x in (ReadOnlySpan<double>)[bounds.Left, bounds.Right])
        {
            var cosine = (x - center.X) / radius;
            if (Math.Abs(cosine) > 1) continue;
            var angle = Math.Acos(cosine);
            Cut(angle, cuts);
            Cut(-angle, cuts);
        }
        foreach (var y in (ReadOnlySpan<double>)[bounds.Top, bounds.Bottom])
        {
            var sine = (y - center.Y) / radius;
            if (Math.Abs(sine) > 1) continue;
            var angle = Math.Asin(sine);
            Cut(angle, cuts);
            Cut(Math.PI - angle, cuts);
        }

        cuts[..count].Sort();
        var written = 0;
        var inside = false;
        for (var i = 1; i < count; i++)
        {
            var from = cuts[i - 1];
            var to = cuts[i];
            if (from == to) continue;
            var mid = start + sign * ((from + to) / 2);
            if (!bounds.Contains(CirclePoint(center, radius, mid)))
            {
                inside = false;
                continue;
            }
            if (inside) from = sections[--written].Offset;
            sections[written++] = new(from, to - from);
            inside = true;
        }
        return written;
    }

    internal static Point CirclePoint(Point center, double radius, double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        return new Point(Math.FusedMultiplyAdd(radius, cos, center.X), Math.FusedMultiplyAdd(radius, sin, center.Y));
    }
}
