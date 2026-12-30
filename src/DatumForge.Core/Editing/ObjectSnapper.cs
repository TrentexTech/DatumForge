using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public enum ObjectSnapKind { Endpoint, Midpoint, Center, Intersection, Quadrant, Perpendicular, Tangent, Extension, Parallel, Nearest }

public sealed record ObjectSnapResult(CadPoint Point, ObjectSnapKind Kind, Guid? EntityId, double Distance);

public static class ObjectSnapper
{
    public const ObjectSnapMode GuideModes = ObjectSnapMode.Extension | ObjectSnapMode.Parallel;

    // Acquire on the actual edge. Its continuation can be far outside the indexed bounds.
    public static SnapGuide? AcquireGuide(DrawingDocument drawing, CadPoint pointer, double tolerance,
        ObjectSnapMode modes, DrawingSpatialIndex? index = null, SnapGuide? previous = null, Guid? exclude = null)
    {
        if (tolerance < 0) throw new ArgumentOutOfRangeException(nameof(tolerance));
        if ((modes & GuideModes) == 0) return null;
        var nearby = index?.Query(drawing, CadSelectionBounds.Around(pointer, tolerance)) ?? drawing.Entities;
        var visible = drawing.Layers.Where(layer => layer.IsVisible).Select(layer => layer.Id).ToHashSet();
        SnapGuide? best = null;
        var closest = tolerance;
        foreach (var entity in nearby)
        {
            if (!entity.IsViewVisible || entity.Id == exclude || !visible.Contains(entity.LayerId)) continue;
            if (modes.HasFlag(ObjectSnapMode.Extension) && TryGetArc(entity, out var arc))
                Consider(new SnapGuide(entity.Id, entity.LayerId, arc.Start, arc.End, arc), ArcGeometry.DistanceTo(arc, pointer));
            else if (entity.Kind is EntityKind.Line or EntityKind.Polyline or EntityKind.Rectangle)
            {
                foreach (var edge in Segments(entity))
                {
                    if (edge.Start == edge.End) continue;
                    var distance = Distance(ClosestPoint(edge.Start, edge.End, pointer), pointer);
                    if (distance <= closest)
                        Consider(new SnapGuide(entity.Id, entity.LayerId, edge.Start, edge.End, null), distance);
                }
            }
        }
        return best;

        void Consider(SnapGuide guide, double distance)
        {
            // Keep the approached edge at a shared vertex.
            if (distance > closest || (distance == closest && best is not null && guide != previous)) return;
            best = guide;
            closest = distance;
        }
    }

    public static ObjectSnapResult? FindNearest(
        DrawingDocument drawing,
        CadPoint pointer,
        double tolerance,
        ObjectSnapMode modes,
        DrawingSpatialIndex? index = null,
        CadPoint? reference = null,
        SnapGuide? guide = null,
        Guid? exclude = null)
    {
        if (tolerance < 0) throw new ArgumentOutOfRangeException(nameof(tolerance));
        if (modes == ObjectSnapMode.None) return null;

        var visibleLayerIds = drawing.Layers
            .Where(layer => layer.IsVisible)
            .Select(layer => layer.Id)
            .ToHashSet();
        var guided = guide is not null && guide.EntityId != exclude && visibleLayerIds.Contains(guide.LayerId)
            && !drawing.Views.Any(v => !v.IsVisible && v.MemberIds.Contains(guide.EntityId))
            ? guide.Project(pointer, tolerance, modes, reference)
            : null;
        modes &= ~GuideModes;
        if (modes == ObjectSnapMode.None) return guided;
        var nearby = index?.Query(drawing, CadSelectionBounds.Around(pointer, tolerance),
            includeArcCenters: modes.HasFlag(ObjectSnapMode.Center)) ?? drawing.Entities;
        var entities = nearby.Where(entity => entity.IsViewVisible && entity.Kind != EntityKind.Hatch && entity.Id != exclude && visibleLayerIds.Contains(entity.LayerId)).ToArray();
        var candidates = entities.SelectMany(entity => EntityCandidates(entity, modes, pointer, reference, tolerance));

        if (modes.HasFlag(ObjectSnapMode.Intersection))
        {
            // Only pair geometry that can reach the pointer's snap window.
            var segments = entities.SelectMany(Segments)
                .Where(segment => Math.Min(segment.Start.X, segment.End.X) <= pointer.X + tolerance &&
                                  Math.Max(segment.Start.X, segment.End.X) >= pointer.X - tolerance &&
                                  Math.Min(segment.Start.Y, segment.End.Y) <= pointer.Y + tolerance &&
                                  Math.Max(segment.Start.Y, segment.End.Y) >= pointer.Y - tolerance)
                .ToArray();
            var curves = NearbyCurves(entities, pointer, tolerance).ToArray();
            var ellipses = new List<CadEllipse>();
            foreach (var entity in entities)
                if (CadEllipse.TryCreate(entity, out var ellipse) && Distance(ellipse.Nearest(pointer), pointer) <= tolerance)
                    ellipses.Add(ellipse);
            var spans = entities.Where(e => e.Kind is EntityKind.Spline or EntityKind.Bezier)
                .SelectMany(e => CubicPath.Spans(e).Where(span => span.ControlBounds.Contains(pointer, tolerance))
                    .Select(span => (e.Id, span))).ToArray();
            candidates = candidates.Concat(Intersections(segments, curves, ellipses, spans, GeometryTolerance.Distance(drawing.Units))
                .Select(point => new ObjectSnapResult(point, ObjectSnapKind.Intersection, null, 0)));
        }

        var snap = candidates.Select(candidate => (Candidate: candidate, Distance: Distance(candidate.Point, pointer)))
            .Where(item => item.Distance <= tolerance)
            .Select(item => item.Candidate with { Distance = item.Distance })
            .MinBy(candidate => (candidate.Kind == ObjectSnapKind.Nearest, candidate.Distance,
                candidate.Kind != ObjectSnapKind.Intersection,
                candidate.Kind is not (ObjectSnapKind.Perpendicular or ObjectSnapKind.Tangent), candidate.Kind));
        // A guide is continuous, so don't let it mask a discrete feature.
        return snap is null or { Kind: ObjectSnapKind.Nearest } ? guided ?? snap : snap;
    }

    private static IEnumerable<CadArc> NearbyCurves(DrawingEntity[] entities, CadPoint pointer, double tolerance)
    {
        foreach (var entity in entities)
        {
            if ((TryGetCurve(entity, out var curve) || AngularDimension.TryGetArc(entity, out curve)) &&
                Math.Abs(Distance(curve.Center, pointer) - curve.Radius) <= tolerance)
                yield return curve;
        }
    }

    private static IEnumerable<CadPoint> Intersections(Segment[] segments, CadArc[] curves, List<CadEllipse> ellipses,
        (Guid Id, CubicSpan Span)[] spans, double distanceTolerance)
    {
        for (var i = 0; i < spans.Length; i++)
        {
            var (id, span) = spans[i];
            for (var j = i + 1; j < spans.Length; j++)
            {
                var other = spans[j].Span;
                if (id == spans[j].Id && (span.End == other.Start || other.End == span.Start)) continue;
                foreach (var point in span.Intersections(other, distanceTolerance)) yield return point;
            }
            foreach (var segment in segments)
                foreach (var point in span.Intersections(segment.Start, segment.End)) yield return point;
            foreach (var curve in curves)
                foreach (var point in span.Intersections(curve)) yield return point;
            foreach (var ellipse in ellipses)
                foreach (var point in span.Intersections(ellipse)) yield return point;
        }

        for (var i = 0; i < ellipses.Count; i++)
        {
            var ellipse = ellipses[i];
            foreach (var segment in segments)
                foreach (var point in ellipse.Intersections(segment.Start, segment.End)) yield return point;
            foreach (var curve in curves)
                foreach (var point in EllipseIntersections.Between(ellipse, curve)) yield return point;
            for (var j = i + 1; j < ellipses.Count; j++)
                foreach (var point in EllipseIntersections.Between(ellipse, ellipses[j])) yield return point;
        }

        for (var i = 0; i < segments.Length; i++)
        {
            var first = segments[i];
            for (var j = i + 1; j < segments.Length; j++)
            {
                var second = segments[j];
                // A polyline can cross itself, but an ordinary corner is just a vertex.
                if (first.EntityId == second.EntityId &&
                    (first.Start == second.Start || first.Start == second.End ||
                     first.End == second.Start || first.End == second.End)) continue;
                if (TryIntersect(first, second, out var intersection)) yield return intersection;
            }

            foreach (var curve in curves)
                foreach (var point in CircularIntersections.WithSegment(curve, first.Start, first.End))
                    yield return point;
        }

        for (var i = 0; i < curves.Length; i++)
            for (var j = i + 1; j < curves.Length; j++)
                foreach (var point in CircularIntersections.Between(curves[i], curves[j]))
                    yield return point;
    }

    private static IEnumerable<ObjectSnapResult> EntityCandidates(
        DrawingEntity entity,
        ObjectSnapMode modes,
        CadPoint pointer,
        CadPoint? reference,
        double tolerance)
    {
        if (entity.Kind == EntityKind.Text && entity.Points.Count > 0)
        {
            if (modes.HasFlag(ObjectSnapMode.Endpoint))
                yield return new(TextGeometry.Anchor(entity), ObjectSnapKind.Endpoint, entity.Id, 0);
            else if (modes.HasFlag(ObjectSnapMode.Nearest))
                yield return new(TextGeometry.Anchor(entity), ObjectSnapKind.Nearest, entity.Id, 0);
            yield break;
        }
        if (entity.Kind is EntityKind.Spline or EntityKind.Bezier)
        {
            if (modes.HasFlag(ObjectSnapMode.Endpoint))
                for (var i = 0; i < EntityProperties.VertexCount(entity); i += entity.Kind == EntityKind.Bezier ? 3 : 1)
                    yield return new(entity.Points[i], ObjectSnapKind.Endpoint, entity.Id, 0);
            if (modes.HasFlag(ObjectSnapMode.Nearest) && entity.Points.Count > 0)
                yield return new(CubicPath.Nearest(entity, pointer).Point, ObjectSnapKind.Nearest, entity.Id, 0);
            foreach (var span in CubicPath.Spans(entity))
            {
                if (!span.ControlBounds.Contains(pointer, tolerance)) continue;
                if (modes.HasFlag(ObjectSnapMode.Midpoint))
                    yield return new(span.PointAt(.5), ObjectSnapKind.Midpoint, entity.Id, 0);
                if (reference is not { } curveReference) continue;
                if (modes.HasFlag(ObjectSnapMode.Tangent))
                    foreach (var touch in span.ContactPoints(curveReference, tangent: true))
                        yield return new(touch, ObjectSnapKind.Tangent, entity.Id, 0);
                if (modes.HasFlag(ObjectSnapMode.Perpendicular))
                    foreach (var foot in span.ContactPoints(curveReference, tangent: false))
                        yield return new(foot, ObjectSnapKind.Perpendicular, entity.Id, 0);
            }
            yield break;
        }
        if (CadEllipse.TryCreate(entity, out var ellipse))
        {
            if (ellipse.IsArc && modes.HasFlag(ObjectSnapMode.Endpoint))
            {
                yield return new(ellipse.Start, ObjectSnapKind.Endpoint, entity.Id, 0);
                yield return new(ellipse.End, ObjectSnapKind.Endpoint, entity.Id, 0);
            }
            if (ellipse.IsArc && modes.HasFlag(ObjectSnapMode.Midpoint))
                yield return new(ellipse.Midpoint, ObjectSnapKind.Midpoint, entity.Id, 0);
            if (modes.HasFlag(ObjectSnapMode.Center))
                yield return new(ellipse.Center, ObjectSnapKind.Center, entity.Id, 0);
            if (modes.HasFlag(ObjectSnapMode.Quadrant))
                for (var i = 0; i < 4; i++)
                    if (ellipse.Covers(i * Math.PI / 2)) yield return new(ellipse.Quadrant(i), ObjectSnapKind.Quadrant, entity.Id, 0);
            if (modes.HasFlag(ObjectSnapMode.Nearest))
                yield return new(ellipse.Nearest(pointer), ObjectSnapKind.Nearest, entity.Id, 0);
            if (reference is { } from)
            {
                if (modes.HasFlag(ObjectSnapMode.Tangent))
                    foreach (var touch in ellipse.Tangencies(from))
                        yield return new(touch, ObjectSnapKind.Tangent, entity.Id, 0);
                if (modes.HasFlag(ObjectSnapMode.Perpendicular))
                {
                    if (ellipse.IsArc)
                    {
                        foreach (var foot in ellipse.Normals(from))
                            yield return new(foot, ObjectSnapKind.Perpendicular, entity.Id, 0);
                    }
                    else yield return new(ellipse.Nearest(from), ObjectSnapKind.Perpendicular, entity.Id, 0);
                }
            }
            yield break;
        }
        if (modes.HasFlag(ObjectSnapMode.Endpoint))
        {
            foreach (var point in Endpoints(entity))
                yield return new ObjectSnapResult(point, ObjectSnapKind.Endpoint, entity.Id, 0);
        }

        if (modes.HasFlag(ObjectSnapMode.Midpoint))
        {
            if (AngularDimension.TryGetArc(entity, out var angle))
                yield return new ObjectSnapResult(angle.PointAt(.5), ObjectSnapKind.Midpoint, entity.Id, 0);
            if (TryGetArc(entity, out var arc))
                yield return new ObjectSnapResult(arc.PointAt(0.5), ObjectSnapKind.Midpoint, entity.Id, 0);
            else
                foreach (var segment in Segments(entity))
                    yield return new ObjectSnapResult(Midpoint(segment.Start, segment.End), ObjectSnapKind.Midpoint, entity.Id, 0);
        }

        if (modes.HasFlag(ObjectSnapMode.Center))
        {
            if (entity.Kind is EntityKind.CenterMark or EntityKind.Circle && entity.Points.Count > 0)
                yield return new ObjectSnapResult(entity.Points[0], ObjectSnapKind.Center, entity.Id, 0);
            else if (TryGetArc(entity, out var arc) || AngularDimension.TryGetArc(entity, out arc))
                yield return new ObjectSnapResult(arc.Center, ObjectSnapKind.Center, entity.Id, 0);
            else if (entity.Kind == EntityKind.Rectangle && RectangleGeometry.Center(entity.Points) is { } center)
                yield return new ObjectSnapResult(center, ObjectSnapKind.Center, entity.Id, 0);
        }

        if (modes.HasFlag(ObjectSnapMode.Quadrant) &&
            entity.Kind == EntityKind.Circle &&
            entity.Points.Count > 0)
        {
            var center = entity.Points[0];
            var radius = Math.Abs(entity.Radius);
            yield return new ObjectSnapResult(new CadPoint(center.X + radius, center.Y), ObjectSnapKind.Quadrant, entity.Id, 0);
            yield return new ObjectSnapResult(new CadPoint(center.X, center.Y + radius), ObjectSnapKind.Quadrant, entity.Id, 0);
            yield return new ObjectSnapResult(new CadPoint(center.X - radius, center.Y), ObjectSnapKind.Quadrant, entity.Id, 0);
            yield return new ObjectSnapResult(new CadPoint(center.X, center.Y - radius), ObjectSnapKind.Quadrant, entity.Id, 0);
        }
        else if (modes.HasFlag(ObjectSnapMode.Quadrant) &&
            (TryGetArc(entity, out var arc) || AngularDimension.TryGetArc(entity, out arc)))
        {
            foreach (var quadrant in ArcGeometry.Quadrants(arc))
                yield return new ObjectSnapResult(quadrant, ObjectSnapKind.Quadrant, entity.Id, 0);
        }

        if (reference is { } origin && (modes & (ObjectSnapMode.Perpendicular | ObjectSnapMode.Tangent)) != 0)
        {
            if (TryGetCurve(entity, out var curve) || AngularDimension.TryGetArc(entity, out curve))
            {
                foreach (var (point, kind) in DirectionalSnaps.OnCurve(curve, origin, modes))
                    yield return new ObjectSnapResult(point, kind, entity.Id, 0);
            }
            if (modes.HasFlag(ObjectSnapMode.Perpendicular) && entity.Kind is not (EntityKind.Circle or EntityKind.Arc))
            {
                foreach (var segment in Segments(entity))
                    if (DirectionalSnaps.PerpendicularFoot(segment.Start, segment.End, origin) is { } foot)
                        yield return new ObjectSnapResult(foot, ObjectSnapKind.Perpendicular, entity.Id, 0);
            }
        }

        if (modes.HasFlag(ObjectSnapMode.Nearest) && NearestPoint(entity, pointer) is { } nearest)
            yield return new ObjectSnapResult(nearest, ObjectSnapKind.Nearest, entity.Id, 0);
    }

    internal static CadPoint? NearestPoint(DrawingEntity entity, CadPoint pointer)
    {
        if (entity.Kind is EntityKind.Spline or EntityKind.Bezier && entity.Points.Count > 0) return CubicPath.Nearest(entity, pointer).Point;
        if (CadEllipse.TryCreate(entity, out var ellipse)) return ellipse.Nearest(pointer);
        if (entity.Kind == EntityKind.Circle && entity.Points.Count > 0)
        {
            var center = entity.Points[0];
            var radius = Math.Abs(entity.Radius);
            var dx = pointer.X - center.X;
            var dy = pointer.Y - center.Y;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            return distance < 1e-9
                ? new CadPoint(center.X + radius, center.Y)
                : new CadPoint(center.X + dx / distance * radius, center.Y + dy / distance * radius);
        }

        if (TryGetArc(entity, out var arc)) return ArcGeometry.NearestPoint(arc, pointer);

        var nearestSegmentPoint = Segments(entity)
            .Select(segment => ClosestPoint(segment.Start, segment.End, pointer))
            .OrderBy(point => Distance(point, pointer))
            .Select(point => (CadPoint?)point)
            .FirstOrDefault();
        if (AngularDimension.TryGetArc(entity, out var angle))
        {
            var onArc = ArcGeometry.NearestPoint(angle, pointer);
            if (nearestSegmentPoint is not { } edge || Distance(onArc, pointer) < Distance(edge, pointer)) return onArc;
        }
        if (nearestSegmentPoint is not null) return nearestSegmentPoint;
        return entity.Points.Count > 0 ? entity.Points[0] : null;
    }

    private static IEnumerable<CadPoint> Endpoints(DrawingEntity entity)
    {
        if (entity.Kind == EntityKind.CenterMark && entity.Points.Count == 2)
        {
            foreach (var tip in CenterGeometry.Tips(entity.Points[0], entity.Points[1])) yield return tip;
            yield break;
        }
        if (entity.Kind == EntityKind.Circle) yield break;
        if (entity.Kind == EntityKind.Arc && entity.Points.Count > 2)
        {
            yield return entity.Points[0];
            yield return entity.Points[2];
            yield break;
        }
        if (entity.Kind == EntityKind.Rectangle && entity.Points.Count > 1)
        {
            foreach (var corner in RectangleGeometry.Corners(entity.Points)) yield return corner;
            yield break;
        }
        if (DimensionGeometry.TryCreate(entity, out var dimension))
        {
            if (dimension.AngleArc is { } angle)
            {
                yield return angle.Start;
                yield return angle.End;
            }
            yield return dimension.Start;
            yield return dimension.End;
        }
        foreach (var point in entity.Points) yield return point;
    }

    private static IEnumerable<Segment> Segments(DrawingEntity entity)
    {
        if (entity.Kind == EntityKind.CenterMark && entity.Points.Count == 2)
        {
            var tips = CenterGeometry.Tips(entity.Points[0], entity.Points[1]);
            yield return new Segment(entity.Id, tips[0], tips[1]);
            yield return new Segment(entity.Id, tips[2], tips[3]);
            yield break;
        }
        if (entity.Kind == EntityKind.Rectangle && entity.Points.Count > 1)
        {
            var corners = RectangleGeometry.Corners(entity.Points);
            for (var index = 0; index < corners.Length; index++)
                yield return new Segment(entity.Id, corners[index], corners[(index + 1) % corners.Length]);
            yield break;
        }

        if (entity.Kind is EntityKind.Hatch or EntityKind.Bezier or EntityKind.Spline or EntityKind.Circle or EntityKind.Ellipse or EntityKind.EllipticalArc or EntityKind.Arc or EntityKind.Text || entity.Points.Count < 2) yield break;
        if (entity.Kind == EntityKind.Dimension)
        {
            var path = DimensionGeometry.Path(entity);
            for (var i = 1; i < path.Length; i++)
                if (path[i - 1] != path[i]) yield return new Segment(entity.Id, path[i - 1], path[i]);
            yield break;
        }
        for (var index = 1; index < entity.Points.Count; index++)
            yield return new Segment(entity.Id, entity.Points[index - 1], entity.Points[index]);
    }

    private static bool TryIntersect(Segment first, Segment second, out CadPoint intersection) =>
        new ConstructionLine(first.Start, first.End, true).TryIntersect(new(second.Start, second.End, true), out intersection);

    private static CadPoint Midpoint(CadPoint first, CadPoint second) =>
        new((first.X + second.X) / 2, (first.Y + second.Y) / 2);

    internal static bool TryGetCurve(DrawingEntity entity, out CadArc curve)
    {
        if (entity.Kind != EntityKind.Circle || entity.Points.Count == 0) return TryGetArc(entity, out curve);
        curve = new CadArc(entity.Points[0], Math.Abs(entity.Radius), 0, Math.Tau);
        return curve.Radius > 0 && double.IsFinite(curve.Radius);
    }

    private static bool TryGetArc(DrawingEntity entity, out CadArc arc)
    {
        arc = default;
        return entity.Kind == EntityKind.Arc &&
               entity.Points.Count > 2 &&
               ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out arc);
    }

    internal static CadPoint ClosestPoint(CadPoint start, CadPoint end, CadPoint pointer)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared < 1e-18) return start;
        var position = ((pointer.X - start.X) * dx + (pointer.Y - start.Y) * dy) / lengthSquared;
        position = Math.Clamp(position, 0, 1);
        return new CadPoint(start.X + position * dx, start.Y + position * dy);
    }

    private static double Distance(CadPoint first, CadPoint second) =>
        Math.Sqrt(Math.Pow(first.X - second.X, 2) + Math.Pow(first.Y - second.Y, 2));

    private readonly record struct Segment(Guid EntityId, CadPoint Start, CadPoint End);
}
