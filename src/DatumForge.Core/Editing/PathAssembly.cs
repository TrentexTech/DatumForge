using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

internal static class PathAssembly
{
    internal static bool CanJoin(DrawingEntity entity) =>
        entity.Kind is EntityKind.Line or EntityKind.Polyline && EntityInspection.Problem(entity) is null &&
        !EntitySplitter.Near(entity.Points[0], entity.Points[^1]);

    internal static bool CanExplode(DrawingEntity entity) =>
        entity.Kind is EntityKind.Polyline or EntityKind.Rectangle && EntityInspection.Problem(entity) is null;

    internal static DrawingEntity[] Explode(DrawingEntity entity)
    {
        var path = EntityInspection.Path(entity);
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
        }
        lines[0].Id = entity.Id;
        return lines;
    }

    internal static DrawingEntity? Join(DrawingEntity[] sources, out string error)
    {
        // Each source owns two endpoints. Even numbers enter at the start, odd at the end.
        var ends = sources.SelectMany(e => new[] { e.Points[0], e.Points[^1] }).ToArray();
        var mates = new int[ends.Length];
        Array.Fill(mates, -1);
        error = "Join needs one chain without branches or ambiguous endpoints.";
        if (!MatchEndpoints(ends, mates)) return null;

        error = "Join needs a single connected chain or loop.";
        var start = Array.IndexOf(mates, -1);
        var closed = start < 0;
        if (closed) start = 0;
        var points = new List<CadPoint>();
        var entry = start;
        var reverse = false;
        for (var count = 0; count < sources.Length; count++)
        {
            if (entry < 0 || count > 0 && entry == start) return null;
            var path = sources[entry / 2].Points;
            var forward = entry % 2 == 0;
            if (entry == 1) reverse = true;
            for (var i = count == 0 ? 0 : 1; i < path.Count; i++)
                points.Add(forward ? path[i] : path[path.Count - 1 - i]);
            entry = mates[entry ^ 1];
        }

        // Preserve the direction of the earliest source in drawing order.
        if (reverse) points.Reverse();
        if (closed) points[^1] = points[0];
        var result = new DrawingEntity
        {
            Id = sources[0].Id,
            Kind = EntityKind.Polyline,
            LayerId = sources[0].LayerId,
            Points = points
        };
        error = "Join would create a duplicate or degenerate segment.";
        if (EntityInspection.Problem(result) is not null) return null;
        var segments = new HashSet<(CadPoint, CadPoint)>();
        for (var i = 1; i < points.Count; i++)
            if (!segments.Add((points[i - 1], points[i])) || segments.Contains((points[i], points[i - 1])))
                return null;
        return result;
    }

    private static bool MatchEndpoints(CadPoint[] ends, int[] mates)
    {
        // Look in neighboring cells too so matches across a grid boundary are not missed.
        const double cellSize = 2 * EntityInspection.DefaultTolerance;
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
                        if (mates[i] == other || !EntitySplitter.Near(ends[i], ends[other])) continue;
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
