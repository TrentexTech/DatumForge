using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public enum PolygonMode { Inscribed, Circumscribed, Edge }

public readonly record struct RegularPolygon(int Sides, PolygonMode Mode = PolygonMode.Inscribed)
{
    public const int MaxSides = 1024;
    public string? Problem => Sides is < 3 or > MaxSides ? $"Enter a whole number from 3 to {MaxSides} for sides." : null;

    // Build the same closed vertex sequence for the preview and the committed polyline.
    public string? Build(CadPoint anchor, CadPoint target, out List<CadPoint> vertices)
    {
        vertices = [];
        if (Problem is { } problem) return problem;
        if (anchor == target) return Mode == PolygonMode.Edge
            ? "Choose a different endpoint for the edge." : "Choose a point away from the polygon center.";

        var center = anchor;
        var x = target.X - anchor.X;
        var y = target.Y - anchor.Y;
        var tangent = double.TanPi(1d / Sides);
        if (Mode == PolygonMode.Edge)
        {
            // The center is on the left of the directed edge, one apothem from its midpoint.
            var offset = 0.5 / tangent;
            center = new(anchor.X + (x / 2 - y * offset), anchor.Y + (y / 2 + x * offset));
            x = anchor.X - center.X;
            y = anchor.Y - center.Y;
        }
        else if (Mode == PolygonMode.Circumscribed)
        {
            // The target is the midpoint of the first side.
            (x, y) = (x + y * tangent, y - x * tangent);
        }

        var points = new List<CadPoint>(Sides + 1);
        for (var i = 0; i < Sides; i++)
        {
            var (sin, cos) = double.SinCosPi(2d * i / Sides);
            var vertex = (Mode, i) switch
            {
                (PolygonMode.Edge, 0) => anchor,
                (PolygonMode.Edge, 1) or (PolygonMode.Inscribed, 0) => target,
                _ => new CadPoint(center.X + (x * cos - y * sin), center.Y + (x * sin + y * cos))
            };
            points.Add(vertex);
        }
        points.Add(points[0]);
        for (var i = 1; i < points.Count; i++)
            if (points[i] == points[i - 1] || !double.IsFinite(EntityInspection.Distance(points[i - 1], points[i])))
                return "Polygon out of range. Choose a different size or location.";
        vertices = points;
        return null;
    }
}
