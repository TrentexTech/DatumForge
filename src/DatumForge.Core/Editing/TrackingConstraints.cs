using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public static class TrackingConstraints
{
    public static CadPoint ApplyGrid(CadPoint point, double spacing)
    {
        if (!double.IsFinite(spacing) || spacing <= 0) return point;
        double Snap(double coordinate)
        {
            var snapped = DraftingNumbers.Steps(coordinate, spacing) * spacing;
            return double.IsFinite(snapped) ? snapped : coordinate;
        }
        return new(Snap(point.X), Snap(point.Y));
    }

    public static CadPoint ApplyOrthographic(CadPoint origin, CadPoint target, OrthoPlane plane = OrthoPlane.Standard)
    {
        var deltaX = target.X - origin.X;
        var deltaY = target.Y - origin.Y;
        if (plane is OrthoPlane.Top or OrthoPlane.Left or OrthoPlane.Right)
        {
            var cos = Math.Sqrt(3) / 2;
            var first = new CadPoint(cos, plane == OrthoPlane.Left ? -.5 : .5);
            var second = plane == OrthoPlane.Top ? new CadPoint(-cos, .5) : new CadPoint(0, 1);
            var a = first.X * deltaX + first.Y * deltaY;
            var b = second.X * deltaX + second.Y * deltaY;
            return Math.Abs(a) >= Math.Abs(b)
                ? new(origin.X + first.X * a, origin.Y + first.Y * a)
                : new(origin.X + second.X * b, origin.Y + second.Y * b);
        }
        return Math.Abs(deltaX) >= Math.Abs(deltaY)
            ? new CadPoint(target.X, origin.Y)
            : new CadPoint(origin.X, target.Y);
    }

    public static CadPoint ApplyPolar(CadPoint origin, CadPoint target, double incrementDegrees)
    {
        if (!double.IsFinite(incrementDegrees) || incrementDegrees <= 0 || incrementDegrees > 180) return target;
        var deltaX = target.X - origin.X;
        var deltaY = target.Y - origin.Y;
        var distance = double.Hypot(deltaX, deltaY);
        if (distance < 1e-9) return target;

        var angle = double.Atan2Pi(deltaY, deltaX) * 180;
        var steps = DraftingNumbers.Steps(angle, incrementDegrees);
        if (!double.IsFinite(steps)) return target;
        // Keep cardinal directions exact when the next vertex starts a new segment.
        var (sin, cos) = double.SinCosPi(steps * incrementDegrees / 180);
        return new CadPoint(
            origin.X + distance * cos,
            origin.Y + distance * sin);
    }
}
