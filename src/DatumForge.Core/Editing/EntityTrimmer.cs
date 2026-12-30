using DatumForge.Core.Models;
using static DatumForge.Core.Editing.EntitySplitter;

namespace DatumForge.Core.Editing;

public sealed record TrimPreview(DrawingEntity Removed, DrawingEntity First, DrawingEntity? Second);

/// <summary>Order actual, bounded intersections along the target, independent of cutter order.</summary>
internal static class EntityTrimmer
{
    internal static bool Supports(EntityKind kind) =>
        kind is EntityKind.Bezier or EntityKind.Line or EntityKind.Polyline or EntityKind.Arc or EntityKind.Circle or EntityKind.Ellipse or EntityKind.EllipticalArc or EntityKind.Rectangle;

    internal static bool CanBound(EntityKind kind) => kind == EntityKind.Spline || Supports(kind);

    internal static List<Cut> Boundaries(DrawingEntity target, IEnumerable<DrawingEntity> cutters, double tolerance)
    {
        var cuts = new List<Cut>();
        var curved = ObjectSnapper.TryGetCurve(target, out var arc);
        var elliptical = CadEllipse.TryCreate(target, out var ellipse);
        var path = EntityInspection.Path(target);
        var closed = Closed(target);

        foreach (var cutter in cutters)
        {
            if (cutter.Id == target.Id || !CanBound(cutter.Kind) || EntityInspection.Problem(cutter) is not null) continue;
            if (target.Kind == EntityKind.Bezier)
            {
                foreach (var (index, span) in BezierGeometry.Spans(path).Index())
                {
                    if (CadEllipse.TryCreate(cutter, out var ellipseBoundary)) AddHits(span.Intersections(ellipseBoundary));
                    else if (ObjectSnapper.TryGetCurve(cutter, out var arcBoundary)) AddHits(span.Intersections(arcBoundary));
                    else if (cutter.Kind is EntityKind.Bezier or EntityKind.Spline)
                    {
                        foreach (var other in CubicPath.Spans(cutter)) AddHits(span.Intersections(other, tolerance));
                    }
                    else
                    {
                        var boundary = EntityInspection.Path(cutter);
                        for (var j = 1; j < boundary.Count; j++)
                            AddHits(span.Intersections(boundary[j - 1], boundary[j]));
                    }

                    void AddHits(IEnumerable<CadPoint> hits)
                    {
                        foreach (var hit in hits)
                        {
                            var cut = CubicPath.Nearest(span.Start, [span], hit);
                            cuts.Add(new(cut.Point, index + cut.Position));
                        }
                    }
                }
                continue;
            }
            if (cutter.Kind is EntityKind.Spline or EntityKind.Bezier)
            {
                foreach (var span in CubicPath.Spans(cutter))
                {
                    if (elliptical) AddCurveHits(span.Intersections(ellipse));
                    else if (curved) AddCurveHits(span.Intersections(arc));
                    else
                        for (var i = 0; i + 1 < path.Count; i++)
                            foreach (var hit in span.Intersections(path[i], path[i + 1])) AddSegmentHit(i, hit);
                }
                continue;
            }
            if (CadEllipse.TryCreate(cutter, out var oval))
            {
                if (elliptical) AddCurveHits(EllipseIntersections.Between(ellipse, oval));
                else if (curved) AddCurveHits(EllipseIntersections.Between(oval, arc));
                else
                    for (var i = 0; i + 1 < path.Count; i++)
                        foreach (var hit in oval.Intersections(path[i], path[i + 1])) AddSegmentHit(i, hit);
                continue;
            }
            if (ObjectSnapper.TryGetCurve(cutter, out var curve))
            {
                if (elliptical) AddCurveHits(EllipseIntersections.Between(ellipse, curve));
                else if (curved) AddCurveHits(CircularIntersections.Between(arc, curve));
                else
                    for (var i = 0; i + 1 < path.Count; i++)
                        foreach (var hit in CircularIntersections.WithSegment(curve, path[i], path[i + 1]))
                            AddSegmentHit(i, hit);
                continue;
            }

            var edges = EntityInspection.Path(cutter);
            for (var j = 1; j < edges.Count; j++)
            {
                var edge = new ConstructionLine(edges[j - 1], edges[j], true);
                if (elliptical) AddCurveHits(ellipse.Intersections(edge.Start, edge.End));
                else if (curved) AddCurveHits(CircularIntersections.WithSegment(arc, edge.Start, edge.End));
                else
                    for (var i = 0; i + 1 < path.Count; i++)
                        if (new ConstructionLine(path[i], path[i + 1], true).TryIntersect(edge, out var hit))
                            AddSegmentHit(i, hit);
            }
        }

        // Adjacent edges, shared cutter vertices and coincident picks can report the same cut.
        cuts.Sort((a, b) => a.Position.CompareTo(b.Position));
        var unique = new List<Cut>();
        foreach (var cut in cuts)
        {
            if (!closed && (GeometryTolerance.Near(cut.Point, path[0], tolerance) || GeometryTolerance.Near(cut.Point, path[^1], tolerance))) continue;
            if (unique.Count == 0 || !GeometryTolerance.Near(cut.Point, unique[^1].Point, tolerance)) unique.Add(cut);
        }
        if (closed && unique.Count > 1 && GeometryTolerance.Near(unique[0].Point, unique[^1].Point, tolerance)) unique.RemoveAt(unique.Count - 1);
        return unique;

        void AddCurveHits(IEnumerable<CadPoint> hits)
        {
            foreach (var hit in hits)
                if (Locate(target, hit, tolerance) is { } cut) cuts.Add(cut);
        }

        void AddSegmentHit(int index, CadPoint point)
        {
            var hit = SegmentCut(index, path[index], path[index + 1], point, tolerance);
            cuts.Add(closed && hit.Position == path.Count - 1 ? new(path[0], 0) : hit);
        }
    }

    internal static TrimPreview? Plan(DrawingEntity target, List<Cut> cuts, Cut pick, double tolerance, out string error)
    {
        var closed = Closed(target);
        error = closed ? "A closed object needs two distinct intersections." : "No interior intersection to trim to.";
        if (cuts.Count < (closed ? 2 : 1)) return null;

        var index = cuts.FindIndex(cut => cut.Position >= pick.Position);
        if (index < 0) index = cuts.Count;
        var before = index > 0 ? cuts[index - 1] : closed ? cuts[^1] : Start(target);
        var after = index < cuts.Count ? cuts[index] : closed ? cuts[0] : End(target);
        error = "Pick a portion between intersections, away from a cutting edge.";
        if ((closed || index > 0) && GeometryTolerance.Near(pick.Point, before.Point, tolerance) ||
            (closed || index < cuts.Count) && GeometryTolerance.Near(pick.Point, after.Point, tolerance)) return null;

        error = "The trim would leave geometry too small to represent.";
        var removed = Portion(target, before, after, tolerance);
        if (removed is null) return null;
        DrawingEntity? first;
        DrawingEntity? second = null;
        if (closed) first = Portion(target, after, before, tolerance);
        else if (index == 0) first = Portion(target, after, End(target), tolerance);
        else
        {
            first = Portion(target, Start(target), before, tolerance);
            if (index < cuts.Count)
            {
                second = Portion(target, after, End(target), tolerance);
                if (second is null) return null;
                second.Id = Guid.NewGuid();
            }
        }
        if (first is null) return null;
        error = "";
        return new(removed, first, second);
    }
}
