using System.Runtime.CompilerServices;
using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public readonly record struct HatchStroke(CadPoint Start, CadPoint End);

public static class HatchGeometry
{
    // Retain clipped rows for paint and hit tests only for the lifetime of the live entity.
    private static readonly ConditionalWeakTable<DrawingEntity, StrokeCache> Cache = new();

    private sealed class StrokeCache
    {
        private HatchDefinition? _definition;
        private CadPoint[] _points = [];
        private IReadOnlyList<HatchStroke>? _rows;

        public IReadOnlyList<HatchStroke>? Get(DrawingEntity entity, DrawingEntity[]? contours = null)
        {
            lock (this)
            {
                if (_rows != null && ReferenceEquals(entity.Hatch, _definition) && entity.Points.SequenceEqual(_points))
                    return _rows;
                if (!Generate(entity, contours ?? Contours(entity).ToArray(), out var strokes)) return null;
                _points = [.. entity.Points];
                _definition = entity.Hatch;
                return _rows = strokes.AsReadOnly();
            }
        }
    }

    // Solid fills go behind linework and annotations, preserving order within each pass.
    public static IEnumerable<DrawingEntity> PaintOrder(IReadOnlyList<DrawingEntity> entities)
    {
        for (var i = 0; i < entities.Count; i++)
            if (entities[i].Hatch?.Pattern == HatchPattern.Solid)
                return entities.Where(e => e.Hatch?.Pattern == HatchPattern.Solid)
                    .Concat(entities.Where(e => e.Hatch?.Pattern != HatchPattern.Solid));
        return entities;
    }
    public static DrawingEntity[] PickRegion(DrawingDocument drawing, CadPoint point)
    {
        var visible = drawing.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        var candidates = drawing.Entities.Where(e => e.IsViewVisible && visible.Contains(e.LayerId))
            .Select(e => (Source: e, Loop: Boundary(e))).Where(c => c.Loop != null)
            .Select(c => (c.Source, Loop: c.Loop!, Area: EntityInspection.Area(c.Loop!) ?? 0)).ToArray();
        var outer = candidates.Where(c => Inside(c.Loop, point)).OrderBy(c => c.Area).FirstOrDefault();
        if (outer.Loop is null) return [];

        // Keep all nesting levels so even-odd clipping restores material inside islands.
        bool Enclosed(DrawingEntity inner)
        {
            if (inner.Kind == EntityKind.Circle)
                return Inside(outer.Loop, inner.Points[0]) &&
                    EntityHitTester.DistanceToGeometry(outer.Loop, inner.Points[0]) >= inner.Radius;
            return inner.Points.All(p => Inside(outer.Loop, p));
        }

        return [outer.Source, .. candidates.Where(c => c.Area < outer.Area && Enclosed(c.Loop)).Select(c => c.Source)];
    }
    internal static DrawingEntity? Boundary(DrawingEntity source)
    {
        if (source.Kind == EntityKind.Circle && source.Points.Count > 0)
        {
            var c = source.Points[0];
            return new() { Id = source.Id, Kind = EntityKind.Circle, Radius = source.Radius, Points = [c, new(c.X + source.Radius, c.Y)] };
        }
        List<CadPoint> points;
        if (source.Kind == EntityKind.Rectangle)
            points = [.. EntityInspection.Path(source)];
        else if (source.Kind == EntityKind.Polyline && EntityInspection.Closed(source))
        {
            points = [.. source.Points];
            points[^1] = points[0];
        }
        else if (source.Kind == EntityKind.Ellipse && CadEllipse.TryCreate(source, out var ellipse))
            points = CurveSampling.Ellipse(ellipse, 0, Math.Tau, ellipse.Start, ellipse.Start);
        else if (source.Kind is EntityKind.Spline or EntityKind.Bezier && CubicPath.Closed(source.Points))
            points = [.. CubicPath.Flatten(source)];
        else return null;
        if (points.Count < 4 || points[0] != points[^1] || !HasArea(points)) return null;
        return new() { Id = source.Id, Kind = EntityKind.Polyline, Points = points };
    }

    private static bool HasArea(IReadOnlyList<CadPoint> points)
    {
        var area = Math.Abs(EntityInspection.SignedArea(points));
        if (!double.IsFinite(area) || area == 0) return false;
        var bounds = CadSelectionBounds.Around(points[0], 0);
        foreach (var point in points) bounds = bounds.Include(point);
        return area > GeometryTolerance.RelativeDegeneracy * (bounds.Right - bounds.Left) * (bounds.Top - bounds.Bottom);
    }

    public static DrawingEntity? Create(IEnumerable<DrawingEntity> sources, HatchPattern pattern, double spacing,
        double angle, CadPoint? origin = null, bool associative = true)
    {
        List<HatchLoop> loops = [];
        List<CadPoint> points = [default];
        List<DrawingEntity> boundaries = [];
        foreach (var source in sources)
        {
            if (Boundary(source) is not { } loop) return null;
            boundaries.Add(loop);
            loops.Add(new(source.Id, loop.Points.Count, loop.Kind == EntityKind.Circle));
            points.AddRange(loop.Points);
        }
        if (EntityGeometry.SelectionBounds(boundaries) is not { } box) return null;
        points[0] = origin ?? new(box.Left / 2 + box.Right / 2, box.Bottom / 2 + box.Top / 2);
        return new() { Kind = EntityKind.Hatch, Points = points, Hatch = new(pattern, spacing, angle, associative, [.. loops]) };
    }

    public static IEnumerable<DrawingEntity> Contours(DrawingEntity entity)
    {
        if (entity.Hatch is not { } hatch || hatch.Loops.IsDefaultOrEmpty) yield break;
        var index = 1;
        foreach (var loop in hatch.Loops)
        {
            if ((loop.Circle ? loop.Count != 2 : loop.Count < 4) || loop.Count > entity.Points.Count - index) yield break;
            var p = entity.Points.GetRange(index, loop.Count);
            index += loop.Count;
            yield return new()
            {
                Id = loop.SourceId,
                Kind = loop.Circle ? EntityKind.Circle : EntityKind.Polyline,
                Points = p,
                Radius = loop.Circle ? EntityInspection.Distance(p[0], p[1]) : 0
            };
        }
    }

    public static string? Problem(DrawingEntity entity)
    {
        if (entity.Kind != EntityKind.Hatch || entity.Hatch is not { } h || h.Loops.IsDefaultOrEmpty ||
            !Enum.IsDefined(h.Pattern) || !double.IsFinite(h.Angle) || !double.IsFinite(h.Spacing) || h.Spacing <= 0 ||
            entity.Points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y))) return "Invalid hatch settings.";
        var loops = Contours(entity).ToArray();
        if (loops.Length != h.Loops.Length || loops.Sum(l => l.Points.Count) != entity.Points.Count - 1 ||
            loops.Any(l => EntityInspection.Problem(l) != null || !EntityInspection.Closed(l, 0) ||
                l.Kind == EntityKind.Polyline && !HasArea(l.Points)))
            return "Invalid hatch boundary.";
        if (Cache.GetOrCreateValue(entity).Get(entity, loops) is not { } strokes)
            return "Increase hatch spacing or simplify the boundaries.";
        return h.Pattern != HatchPattern.Solid && strokes.Count == 0 ? "No strokes cross this region. Change spacing or origin." : null;
    }

    public static IReadOnlyList<HatchStroke> Strokes(DrawingEntity entity) =>
        Cache.GetOrCreateValue(entity).Get(entity) ?? [];

    private static bool Generate(DrawingEntity entity, DrawingEntity[] loops, out List<HatchStroke> strokes)
    {
        strokes = [];
        if (entity.Hatch is not { } h || loops.Length == 0 || entity.Points.Count == 0) return false;
        if (h.Pattern == HatchPattern.Solid) return true;
        var origin = entity.Points[0];
        var first = new Profile(loops, h.Angle).Prepare();
        if (!first.AddRows(origin, h.Spacing, 0, strokes)) return false;
        return h.Pattern switch
        {
            HatchPattern.Crosshatch => new Profile(loops, h.Angle + 90).Prepare().AddRows(origin, h.Spacing, 0, strokes),
            HatchPattern.Steel => first.AddRows(origin, h.Spacing, .23, strokes),
            HatchPattern.Brass => first.AddRows(origin, h.Spacing, .18, strokes) && first.AddRows(origin, h.Spacing, .36, strokes),
            _ => true
        };
    }

    public static bool Contains(DrawingEntity entity, CadPoint point)
    {
        var inside = false;
        foreach (var loop in Contours(entity))
            if (Inside(loop, point)) inside = !inside;
        return inside;
    }

    internal static bool Inside(DrawingEntity loop, CadPoint point)
    {
        if (loop.Kind == EntityKind.Circle) return EntityInspection.Distance(loop.Points[0], point) <= loop.Radius;
        var inside = false;
        for (var i = 1; i < loop.Points.Count; i++)
        {
            var a = loop.Points[i - 1];
            var b = loop.Points[i];
            if (a.Y > point.Y != b.Y > point.Y && point.X < a.X + (b.X - a.X) * ((point.Y - a.Y) / (b.Y - a.Y)))
                inside = !inside;
        }
        return inside;
    }

    internal sealed class Profile(DrawingEntity[] sources, double degrees)
    {
        private readonly (double Sin, double Cos) _axis = double.SinCosPi(degrees / 180);
        private readonly List<(CadPoint A, CadPoint B)> _segments = [];
        private readonly List<(CadPoint Center, double Radius)> _circles = [];
        private double _low = double.PositiveInfinity;
        private double _high = double.NegativeInfinity;

        private CadPoint Local(CadPoint p) => new(p.X * _axis.Cos + p.Y * _axis.Sin, p.Y * _axis.Cos - p.X * _axis.Sin);
        private CadPoint World(double x, double y) => new(x * _axis.Cos - y * _axis.Sin, x * _axis.Sin + y * _axis.Cos);

        public Profile Prepare()
        {
            foreach (var source in sources)
            {
                if (source.Kind == EntityKind.Circle)
                {
                    var c = Local(source.Points[0]);
                    _circles.Add((c, source.Radius));
                    _low = Math.Min(_low, c.Y - source.Radius);
                    _high = Math.Max(_high, c.Y + source.Radius);
                    continue;
                }
                var points = source.Kind switch
                {
                    EntityKind.Rectangle => RectangleGeometry.Corners(source.Points),
                    EntityKind.Polyline when EntityInspection.Closed(source)
                        => source.Points.SkipLast(1).ToArray(),
                    _ => throw new ArgumentException("Expected a closed contour.")
                };
                var a = Local(points[^1]);
                foreach (var p in points)
                {
                    var b = Local(p);
                    _low = Math.Min(_low, b.Y);
                    _high = Math.Max(_high, b.Y);
                    if (a.Y != b.Y) _segments.Add(a.Y < b.Y ? (a, b) : (b, a));
                    a = b;
                }
            }
            return this;
        }

        public IEnumerable<(double Left, double Right)> Spans(double y)
        {
            List<double> cuts = [];
            // Count a vertex once when crossing, twice or zero times at an extremum.
            foreach (var (a, b) in _segments)
                if (a.Y <= y && y < b.Y)
                    cuts.Add(a.X + (b.X - a.X) * ((y - a.Y) / (b.Y - a.Y)));
            foreach (var (center, radius) in _circles)
            {
                var t = (y - center.Y) / radius;
                if (Math.Abs(t) >= 1) continue;
                var dx = radius * Math.Sqrt(1 - t * t);
                cuts.Add(center.X - dx);
                cuts.Add(center.X + dx);
            }
            cuts.Sort();
            for (var i = 1; i < cuts.Count; i += 2)
                if (cuts[i] - cuts[i - 1] > 1e-9) yield return (cuts[i - 1], cuts[i]);
        }

        public bool AddRows(CadPoint origin, double spacing, double phase, List<HatchStroke> strokes)
        {
            var count = Math.Ceiling((_high - _low) / spacing);
            if (!double.IsFinite(count) || count < 0 || count > 10000 || count * (_segments.Count + _circles.Count) > 4000000)
                return false;
            var offset = (Local(origin).Y - _low) % spacing + phase * spacing;
            var start = _low + (offset % spacing + spacing) % spacing;
            for (var i = 0; i < count; i++)
            {
                var y = start + i * spacing;
                if (y <= _low || y >= _high) continue;
                foreach (var (left, right) in Spans(y))
                {
                    if (strokes.Count >= 10000) return false;
                    strokes.Add(new(World(left, y), World(right, y)));
                }
            }
            return true;
        }
    }
}
