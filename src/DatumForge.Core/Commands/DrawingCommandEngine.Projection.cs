using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private static DrawingEntity[] ProjectFace(DrawingEntity[] sources, string[] args)
    {
        if (EntityGeometry.SelectionBounds(sources) is not { } box)
            throw new ExpressionError("Select the source face.");
        var dx = DraftNumber(args[2]);
        var dy = DraftNumber(args[3]);
        var depth = DraftNumber(args[4]);
        if (depth < 0) throw new ExpressionError("Use zero for a flat face or enter a positive depth.");
        var c = Math.Sqrt(3) / 2;
        var k = Math.Sqrt(2) / 4;
        var (u, v, w) = args[1].ToUpperInvariant() switch
        {
            "TOP" => (new CadPoint(c, .5), new CadPoint(-c, .5), new CadPoint(0, -1)),
            "LEFT" => (new CadPoint(c, -.5), new CadPoint(0, 1), new CadPoint(c, .5)),
            "RIGHT" => (new CadPoint(c, .5), new CadPoint(0, 1), new CadPoint(-c, .5)),
            "CABINET" => (new CadPoint(1, 0), new CadPoint(0, 1), new CadPoint(k, k)),
            _ => throw new ExpressionError("Choose Top, Left, Right or Cabinet.")
        };
        var cx = (box.Left + box.Right) / 2;
        var cy = (box.Top + box.Bottom) / 2;
        CadPoint Map(CadPoint p) => new(cx + dx + u.X * (p.X - cx) + v.X * (p.Y - cy),
            cy + dy + u.Y * (p.X - cx) + v.Y * (p.Y - cy));
        CadPoint Back(CadPoint p) => new(p.X + depth * w.X, p.Y + depth * w.Y);
        List<DrawingEntity> result = [];
        foreach (var source in sources)
        {
            var p = source.Points;
            switch (source.Kind)
            {
                case EntityKind.Line:
                case EntityKind.Centerline:
                case EntityKind.Polyline:
                case EntityKind.Bezier:
                    result.Add(new() { Kind = source.Kind, Points = p.Select(Map).ToList() });
                    break;
                case EntityKind.Rectangle:
                    var corners = RectangleGeometry.Corners(p).Select(Map).ToList();
                    corners.Add(corners[0]);
                    result.Add(new() { Kind = EntityKind.Polyline, Points = corners });
                    break;
                case EntityKind.Circle:
                    result.Add(Oval(p[0], source.Radius, source.Radius, 0, p[0], 0));
                    break;
                case EntityKind.Arc when ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc):
                    result.Add(Oval(arc.Center, arc.Radius, arc.Radius, 0, arc.Start, arc.SweepAngle));
                    break;
                case EntityKind.Ellipse or EntityKind.EllipticalArc when CadEllipse.TryCreate(source, out var ellipse):
                    result.Add(Oval(ellipse.Center, ellipse.RadiusX, ellipse.RadiusY, ellipse.Angle,
                        ellipse.Start, ellipse.IsArc ? ellipse.SweepAngle : 0));
                    break;
                default:
                    throw new ExpressionError("Select lines, rectangles, polylines, Béziers, circles, ellipses or arcs.");
            }
        }
        if (depth == 0) return [.. result];

        if (result.Count == 1 && CadEllipse.TryCreate(result[0], out var oval) && !oval.IsArc)
        {
            // The extreme points perpendicular to the extrusion are its two silhouette tangencies.
            var x = (w.X * oval.Cos + w.Y * oval.Sin) / oval.RadiusX;
            var y = (w.Y * oval.Cos - w.X * oval.Sin) / oval.RadiusY;
            var start = Math.Atan2(y, x) - Math.PI / 2;
            var a = oval.PointAt(start);
            var b = oval.PointAt(start + Math.PI);
            result.Add(Edge(a, Back(a)));
            result.Add(Edge(b, Back(b)));
            result.Add(new()
            {
                Kind = EntityKind.EllipticalArc,
                Points = result[0].Points.Select(Back).ToList(),
                Radius = oval.RadiusY,
                EllipseStart = start,
                EllipseSweep = Math.PI
            });
        }
        else
        {
            var index = Array.FindIndex(sources, e => e.Kind == EntityKind.Rectangle);
            if (index < 0 || sources.Count(e => e.Kind == EntityKind.Rectangle) != 1)
                throw new ExpressionError("Depth needs one rectangular outline or a single round face. Set depth to zero for linework.");
            var p = result[index].Points;
            double Facing(CadPoint a, CadPoint b) => (b.X - a.X) * w.Y - (b.Y - a.Y) * w.X;
            var winding = Math.Sign((p[1].X - p[0].X) * (p[2].Y - p[0].Y) - (p[1].Y - p[0].Y) * (p[2].X - p[0].X));
            HashSet<CadPoint> visible = [];
            for (var i = 0; i < 4; i++)
            {
                if (winding * Facing(p[i], p[i + 1]) >= -1e-10) continue;
                result.Add(Edge(Back(p[i]), Back(p[i + 1])));
                visible.Add(p[i]);
                visible.Add(p[i + 1]);
            }
            foreach (var point in visible) result.Add(Edge(point, Back(point)));
        }
        return [.. result];

        DrawingEntity Oval(CadPoint center, double rx, double ry, double angle, CadPoint start, double sweep)
        {
            var (sin, cos) = Math.SinCos(angle);
            var face = CadEllipse.FromMappedAxes(Map(center), rx * (cos * u.X + sin * v.X), rx * (cos * u.Y + sin * v.Y),
                ry * (cos * v.X - sin * u.X), ry * (cos * v.Y - sin * u.Y));
            if (!CadEllipse.TryCreate(face, out var mapped)) throw new ExpressionError("Projected ellipse is out of range.");
            if (sweep == 0) return face;
            face.Kind = EntityKind.EllipticalArc;
            face.EllipseStart = mapped.Parameter(Map(start));
            face.EllipseSweep = sweep;
            return face;
        }
    }
}
