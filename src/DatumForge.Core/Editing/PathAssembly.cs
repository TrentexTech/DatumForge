using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

internal static class PathAssembly
{
    internal static bool CanJoin(DrawingEntity entity) =>
        entity.Kind is EntityKind.Line or EntityKind.Polyline or EntityKind.Spline or EntityKind.Bezier or EntityKind.Arc or EntityKind.EllipticalArc && EntityInspection.Problem(entity) is null &&
        !EntityInspection.Closed(entity);

    internal static bool CanExplode(DrawingEntity entity) =>
        entity.Kind is EntityKind.Hatch or EntityKind.Polyline or EntityKind.Spline or EntityKind.Bezier or EntityKind.Rectangle or EntityKind.Circle or EntityKind.Arc or EntityKind.Ellipse or EntityKind.EllipticalArc &&
        EntityInspection.Problem(entity) is null;

    private static IReadOnlyList<CadPoint> StraightPath(DrawingEntity entity)
    {
        if (entity.Kind is EntityKind.Spline or EntityKind.Bezier) return CubicPath.Flatten(entity);
        if (CadEllipse.TryCreate(entity, out var ellipse))
            return CurveSampling.Ellipse(ellipse, ellipse.StartAngle, ellipse.SweepAngle, ellipse.Start, ellipse.End);
        if (ObjectSnapper.TryGetCurve(entity, out var arc))
            return CurveSampling.Arc(arc, entity.Points[0], entity.Points[^1]);
        return EntityInspection.Path(entity);
    }

    internal static DrawingEntity[]? Explode(DrawingEntity entity)
    {
        if (entity.Kind == EntityKind.Hatch)
        {
            var parts = entity.Hatch?.Pattern == HatchPattern.Solid
                ? HatchGeometry.Contours(entity).ToArray()
                : HatchGeometry.Strokes(entity).Select(s => new DrawingEntity
                {
                    Kind = EntityKind.Line,
                    Points = [s.Start, s.End],
                    Radius = EntityInspection.Distance(s.Start, s.End)
                }).ToArray();
            if (parts.Length == 0) return null;
            foreach (var part in parts)
            {
                part.Id = Guid.NewGuid();
                part.LayerId = entity.LayerId;
            }
            parts[0].Id = entity.Id;
            return parts;
        }
        if (entity.Kind == EntityKind.Bezier && entity.Points.Count > 4)
        {
            var spans = BezierGeometry.Spans(entity.Points).Select(span => new DrawingEntity
            {
                Kind = EntityKind.Bezier,
                LayerId = entity.LayerId,
                Points = [span.Start, span.First, span.Second, span.End]
            }).ToArray();
            spans[0].Id = entity.Id;
            return spans;
        }
        if (entity.Kind == EntityKind.Circle)
        {
            var center = entity.Points[0];
            var right = new CadPoint(center.X + entity.Radius, center.Y);
            var left = new CadPoint(center.X - entity.Radius, center.Y);
            var circle = new CadArc(center, entity.Radius, 0, Math.Tau);
            var top = new DrawingEntity { Id = entity.Id, LayerId = entity.LayerId };
            var bottom = new DrawingEntity { LayerId = entity.LayerId };
            if (!EntitySplitter.SetArc(top, circle, right, left, 0, Math.PI) ||
                !EntitySplitter.SetArc(bottom, circle, left, right, Math.PI, Math.PI)) return null;
            return [top, bottom];
        }

        var path = StraightPath(entity);
        var lines = new DrawingEntity[path.Count - 1];
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = new DrawingEntity
            {
                Kind = EntityKind.Line,
                LayerId = entity.LayerId,
                Points = [path[i], path[i + 1]],
                Radius = EntityInspection.Distance(path[i], path[i + 1])
            };
            if (EntityInspection.Problem(lines[i]) is not null) return null;
        }
        lines[0].Id = entity.Id;
        return lines;
    }

    internal static DrawingEntity? Join(DrawingEntity[] sources, double tolerance, out string error)
    {
        // Each source owns two endpoints. Even numbers enter at the start, odd at the end.
        var ends = sources.Select(EntityInspection.Path).SelectMany(p => new[] { p[0], p[^1] }).ToArray();
        var mates = new int[ends.Length];
        Array.Fill(mates, -1);
        error = "Join needs one chain without branches or ambiguous endpoints.";
        if (!MatchEndpoints(ends, mates, tolerance)) return null;

        error = "Join needs a single connected chain or loop.";
        var start = Array.IndexOf(mates, -1);
        var closed = start < 0;
        if (closed) start = 0;
        var order = new int[sources.Length];
        var entry = start;
        for (var i = 0; i < order.Length; i++)
        {
            if (entry < 0 || i > 0 && entry == start) return null;
            order[i] = entry;
            entry = mates[entry ^ 1];
        }

        // Preserve the direction of the earliest source in drawing order.
        if (order.Contains(1))
        {
            Array.Reverse(order);
            for (var i = 0; i < order.Length; i++) order[i] ^= 1;
        }
        if (sources.All(e => e.Kind == EntityKind.EllipticalArc && e.Points.SequenceEqual(sources[0].Points) &&
                e.Radius == sources[0].Radius) && CadEllipse.TryCreate(sources[0], out var ellipse))
        {
            error = "Join needs connected elliptical arcs without overlap.";
            var sweep = 0d;
            foreach (var index in order)
            {
                var step = sources[index / 2].EllipseSweep * (index % 2 == 0 ? 1 : -1);
                if (Math.Sign(step) != Math.Sign(ellipse.SweepAngle)) return null;
                sweep += step;
            }
            var joined = sources[0].Clone();
            if (closed)
            {
                if (Math.Abs(Math.Abs(sweep) - Math.Tau) > 1e-7) return null;
                joined.Kind = EntityKind.Ellipse;
                joined.EllipseStart = joined.EllipseSweep = 0;
            }
            else
            {
                joined.EllipseStart = ellipse.Parameter(ends[order[0]]);
                joined.EllipseSweep = sweep;
                if (!CadEllipse.TryCreate(joined, out _)) return null;
            }
            return joined;
        }
        if (CommonCircle(sources, tolerance, out var arcs))
            return JoinArcs(sources[0], order, ends, arcs, closed, out error);

        var bezier = sources.All(e => e.Kind == EntityKind.Bezier);
        var points = new List<CadPoint>();
        foreach (var index in order)
        {
            var path = bezier ? sources[index / 2].Points : StraightPath(sources[index / 2]);
            for (var i = points.Count == 0 ? 0 : 1; i < path.Count; i++)
                points.Add(index % 2 == 0 ? path[i] : path[path.Count - 1 - i]);
        }
        if (closed) points[^1] = points[0];
        var result = new DrawingEntity
        {
            Id = sources[0].Id,
            Kind = bezier ? EntityKind.Bezier : EntityKind.Polyline,
            LayerId = sources[0].LayerId,
            Points = points
        };
        error = "Join would create a duplicate or degenerate segment.";
        if (EntityInspection.Problem(result) is not null) return null;
        if (bezier)
        {
            var seen = new HashSet<CubicSpan>();
            foreach (var span in BezierGeometry.Spans(points))
                if (!seen.Add(span) || seen.Contains(new(span.End, span.Second, span.First, span.Start))) return null;
            return result;
        }
        var segments = new HashSet<(CadPoint, CadPoint)>();
        for (var i = 1; i < points.Count; i++)
            if (!segments.Add((points[i - 1], points[i])) || segments.Contains((points[i], points[i - 1])))
                return null;
        return result;
    }

    private static bool CommonCircle(DrawingEntity[] sources, double tolerance, out CadArc[] arcs)
    {
        arcs = [];
        if (sources.Any(e => e.Kind != EntityKind.Arc)) return false;
        arcs = new CadArc[sources.Length];
        for (var i = 0; i < sources.Length; i++)
            if (!ObjectSnapper.TryGetCurve(sources[i], out arcs[i]) ||
                EntityInspection.Distance(arcs[0].Center, arcs[i].Center) > tolerance ||
                Math.Abs(arcs[0].Radius - arcs[i].Radius) > tolerance) return false;
        return true;
    }

    private static DrawingEntity? JoinArcs(DrawingEntity source, int[] order, CadPoint[] ends, CadArc[] arcs,
        bool closed, out string error)
    {
        error = "Join needs connected arcs without overlap.";
        var sweep = 0d;
        foreach (var index in order)
        {
            var step = arcs[index / 2].SweepAngle * (index % 2 == 0 ? 1 : -1);
            if (Math.Sign(step) != Math.Sign(arcs[0].SweepAngle)) return null;
            sweep += step;
        }
        var result = source.Clone();
        var circle = arcs[0];
        var from = ends[order[0]];
        if (closed)
        {
            if (Math.Abs(Math.Abs(sweep) - Math.Tau) > 1e-7) return null;
            result.Kind = EntityKind.Circle;
            result.Points = [circle.Center, from];
            result.Radius = circle.Radius;
            return result;
        }
        var startAngle = Math.Atan2(from.Y - circle.Center.Y, from.X - circle.Center.X);
        return Math.Abs(sweep) < Math.Tau &&
            EntitySplitter.SetArc(result, circle, from, ends[order[^1] ^ 1], startAngle, sweep) ? result : null;
    }

    private static bool MatchEndpoints(CadPoint[] ends, int[] mates, double tolerance)
    {
        // Look in neighboring cells too so matches across a grid boundary are not missed.
        var cellSize = 2 * tolerance;
        var cells = new Dictionary<(double, double), List<int>>();
        for (var i = 0; i < ends.Length; i++)
        {
            var x = Math.Floor(ends[i].X / cellSize);
            var y = Math.Floor(ends[i].Y / cellSize);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (!cells.TryGetValue((x + dx, y + dy), out var candidates)) continue;
                    foreach (var other in candidates)
                    {
                        if (i / 2 == other / 2 || mates[i] == other ||
                            EntityInspection.Distance(ends[i], ends[other]) > tolerance) continue;
                        if (mates[i] >= 0 || mates[other] >= 0) return false;
                        mates[i] = other;
                        mates[other] = i;
                    }
                }
            }
            if (!cells.TryGetValue((x, y), out var cell)) cells[(x, y)] = cell = [];
            cell.Add(i);
        }
        return true;
    }
}
