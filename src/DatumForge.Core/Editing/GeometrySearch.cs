using DatumForge.Core.Models;
using static DatumForge.Core.Editing.EntityInspection;

namespace DatumForge.Core.Editing;

/// <summary>Compare actual paths after using the drawing index to exclude distant objects.</summary>
internal sealed class GeometrySearch(DrawingDocument drawing, double tolerance, double? explicitTolerance)
{
    private readonly DrawingSpatialIndex _index = new();

    public IEnumerable<(int First, int Second)> Pairs(bool duplicates)
    {
        var positions = new Dictionary<DrawingEntity, int>();
        foreach (var (index, entity) in drawing.Entities.Index())
        {
            if (entity.Kind == EntityKind.Hatch) continue;
            var bounds = DrawingSpatialIndex.BoundsOf(entity, out _).Inflate(tolerance);
            foreach (var other in _index.Query(drawing, bounds))
            {
                if (!positions.TryGetValue(other, out var previous)) continue;
                if (duplicates ? Duplicate(other, entity) : Overlap(other, entity)) yield return (previous, index);
            }
            positions[entity] = index;
        }
    }

    private static bool IsAnnotation(DrawingEntity entity) =>
        entity.Kind is EntityKind.Text or EntityKind.Dimension or EntityKind.CenterMark or EntityKind.Centerline or EntityKind.Leader;

    public IEnumerable<(int Index, CadPoint Point)> OpenEndpoints()
    {
        foreach (var (index, entity) in drawing.Entities.Index())
        {
            if (entity.Kind is not (EntityKind.Line or EntityKind.Polyline or EntityKind.Spline or EntityKind.Bezier or EntityKind.Arc or EntityKind.EllipticalArc) || Closed(entity, explicitTolerance))
                continue;
            var path = Path(entity);
            foreach (var point in new[] { path[0], path[^1] })
            {
                var nearby = _index.Query(drawing, CadSelectionBounds.Around(point, tolerance));
                if (!nearby.Any(other => other != entity && !IsAnnotation(other) &&
                    ObjectSnapper.NearestPoint(other, point) is { } hit && Near(hit, point)))
                    yield return (index, point);
            }
        }
    }

    private bool Near(CadPoint a, CadPoint b) => Distance(a, b) <= tolerance;
    private bool SameCircle(CadArc a, CadArc b) => Near(a.Center, b.Center) && Math.Abs(a.Radius - b.Radius) <= tolerance;

    private bool Duplicate(DrawingEntity first, DrawingEntity second)
    {
        if ((first.Kind == EntityKind.Bezier) != (second.Kind == EntityKind.Bezier)) return false;
        if ((first.Kind == EntityKind.Spline) != (second.Kind == EntityKind.Spline)) return false;
        if (first.Kind is EntityKind.Ellipse or EntityKind.EllipticalArc || second.Kind is EntityKind.Ellipse or EntityKind.EllipticalArc)
        {
            if (!CadEllipse.TryCreate(first, out var one) || !CadEllipse.TryCreate(second, out var two) ||
                !Near(one.Center, two.Center) || one.IsArc != two.IsArc) return false;
            if (one.IsArc && (!Near(one.Midpoint, two.Midpoint) ||
                !(Near(one.Start, two.Start) && Near(one.End, two.End) || Near(one.Start, two.End) && Near(one.End, two.Start))))
                return false;
            if (Math.Abs(one.RadiusX - one.RadiusY) <= tolerance &&
                Math.Abs(one.RadiusX - two.RadiusX) <= tolerance && Math.Abs(one.RadiusY - two.RadiusY) <= tolerance)
                return true;
            return Enumerable.Range(0, 4).Any(i => Near(one.Quadrant(0), two.Quadrant(i)) &&
                Near(one.Quadrant(1), two.Quadrant((i + 1) % 4)));
        }
        if (first.Kind == EntityKind.CenterMark || second.Kind == EntityKind.CenterMark)
            return first.Kind == second.Kind && Near(first.Points[0], second.Points[0]) &&
                CenterGeometry.Tips(first.Points[0], first.Points[1]).Any(tip => Near(tip, second.Points[1]));
        if ((first.Kind == EntityKind.Centerline) != (second.Kind == EntityKind.Centerline)) return false;
        if (first.Kind == EntityKind.Leader || second.Kind == EntityKind.Leader)
            return first.Kind == second.Kind && Near(first.Points[0], second.Points[0]) && Near(first.Points[1], second.Points[1])
                && first.Text == second.Text && first.HoleCount == second.HoleCount && Math.Abs(first.Radius - second.Radius) <= tolerance;
        if (first.Kind == EntityKind.Text || second.Kind == EntityKind.Text)
            return first.Kind == second.Kind && Near(first.Points[0], second.Points[0]) && first.Text == second.Text &&
                Math.Abs(TextGeometry.Height(first) - TextGeometry.Height(second)) <= tolerance &&
                Math.Abs(Math.IEEERemainder(first.TextRotationDegrees - second.TextRotationDegrees, 360)) <=
                (explicitTolerance ?? GeometryTolerance.AngleDegrees);
        if ((first.Kind == EntityKind.Dimension) != (second.Kind == EntityKind.Dimension)) return false;
        if (first.Kind == EntityKind.Dimension && (first.DimensionKind != second.DimensionKind ||
            first.DimensionKind != DimensionKind.Linear && !Near(first.Points[1], second.Points[1]))) return false;
        if (AngularDimension.TryGetArc(first, out var firstAngle) &&
            (!AngularDimension.TryGetArc(second, out var otherAngle) || !Near(firstAngle.PointAt(.5), otherAngle.PointAt(.5))))
            return false;
        if (ObjectSnapper.TryGetCurve(first, out var a))
        {
            if (first.Kind != second.Kind || !ObjectSnapper.TryGetCurve(second, out var b) || !SameCircle(a, b)) return false;
            return first.Kind == EntityKind.Circle || Near(a.PointAt(.5), b.PointAt(.5)) &&
                (Near(a.Start, b.Start) && Near(a.End, b.End) || Near(a.Start, b.End) && Near(a.End, b.Start));
        }
        if (second.Kind is EntityKind.Circle or EntityKind.Arc) return false;

        var p = first.Kind == EntityKind.Dimension ? DimensionGeometry.Path(first) : Path(first);
        var q = second.Kind == EntityKind.Dimension ? DimensionGeometry.Path(second) : Path(second);
        var closed = Closed(first, explicitTolerance);
        if (p.Count != q.Count || closed != Closed(second, explicitTolerance)) return false;
        var count = closed ? p.Count - 1 : p.Count;
        if (!closed) return Matches(0, 1) || Matches(count - 1, -1);
        for (var start = 0; start < count; start++)
            if ((first.Kind != EntityKind.Bezier || start % 3 == 0) && Near(p[0], q[start]) && (Matches(start, 1) || Matches(start, -1))) return true;
        return false;

        bool Matches(int start, int step)
        {
            for (var i = 0; i < count; i++)
                if (!Near(p[i], q[(start + step * i + count) % count])) return false;
            return true;
        }
    }

    private bool Overlap(DrawingEntity first, DrawingEntity second)
    {
        if (first.Kind is EntityKind.Spline or EntityKind.Bezier || second.Kind is EntityKind.Spline or EntityKind.Bezier) return false;
        if (first.Kind is EntityKind.Ellipse or EntityKind.EllipticalArc || second.Kind is EntityKind.Ellipse or EntityKind.EllipticalArc) return false;
        if (IsAnnotation(first) || IsAnnotation(second)) return false;
        if (ObjectSnapper.TryGetCurve(first, out var a))
            return ObjectSnapper.TryGetCurve(second, out var b) && SameCircle(a, b) && SharedSweep(a, b);
        if (second.Kind is EntityKind.Circle or EntityKind.Arc) return false;
        var p = Path(first);
        var q = Path(second);
        for (var i = 1; i < p.Count; i++)
            for (var j = 1; j < q.Count; j++)
                if (SharedSegment(p[i - 1], p[i], q[j - 1], q[j])) return true;
        return false;
    }

    private bool SharedSweep(CadArc a, CadArc b)
    {
        // Unwrap both arcs counterclockwise, trying both copies across the zero-angle seam.
        var startA = a.StartAngle + Math.Min(0, a.SweepAngle);
        var startB = b.StartAngle + Math.Min(0, b.SweepAngle);
        var offset = ArcGeometry.NormalizePositive(startB - startA);
        return Shared(offset) || Shared(offset - Math.Tau);

        bool Shared(double start) =>
            (Math.Min(Math.Abs(a.SweepAngle), start + Math.Abs(b.SweepAngle)) - Math.Max(0, start)) * a.Radius > tolerance;
    }

    private bool SharedSegment(CadPoint a, CadPoint b, CadPoint c, CadPoint d)
    {
        // Project the shorter segment onto the longer one. Touching at one point is insufficient.
        if (Distance(a, b) < Distance(c, d)) (a, b, c, d) = (c, d, a, b);
        if (new ConstructionLine(a, b).Direction() is not { } direction) return false;
        double Normal(CadPoint p) => (p.X - a.X) * direction.Y - (p.Y - a.Y) * direction.X;
        double Along(CadPoint p) => (p.X - a.X) * direction.X + (p.Y - a.Y) * direction.Y;
        if (Math.Abs(Normal(c)) > tolerance || Math.Abs(Normal(d)) > tolerance) return false;
        var start = Along(c);
        var end = Along(d);
        return Math.Min(Distance(a, b), Math.Max(start, end)) - Math.Max(0, Math.Min(start, end)) > tolerance;
    }
}
