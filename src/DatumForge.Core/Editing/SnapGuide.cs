using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>One acquired edge for the current point pick. Never added to the drawing.</summary>
public sealed record SnapGuide(Guid EntityId, Guid LayerId, CadPoint Start, CadPoint End, CadArc? Arc)
{
    public ObjectSnapResult? Project(CadPoint pointer, double tolerance, ObjectSnapMode modes, CadPoint? reference)
    {
        if (Arc is { } arc)
        {
            if (!modes.HasFlag(ObjectSnapMode.Extension)) return null;
            var x = pointer.X - arc.Center.X;
            var y = pointer.Y - arc.Center.Y;
            var distance = double.Hypot(x, y);
            if (distance == 0 || arc.ContainsAngle(Math.Atan2(y, x), 1e-14)) return null;
            var point = new CadPoint(arc.Center.X + x / distance * arc.Radius, arc.Center.Y + y / distance * arc.Radius);
            return Candidate(point, ObjectSnapKind.Extension);
        }

        var dx = End.X - Start.X;
        var dy = End.Y - Start.Y;
        var length = double.Hypot(dx, dy);
        if (length == 0 || !double.IsFinite(length)) return null;
        var ux = dx / length;
        var uy = dy / length;
        ObjectSnapResult? extension = null;
        if (modes.HasFlag(ObjectSnapMode.Extension) && (Along(Start) < 0 || Along(End) > 0))
            extension = Candidate(Foot(Start), ObjectSnapKind.Extension);
        if (reference is not { } origin || !modes.HasFlag(ObjectSnapMode.Parallel)) return extension;
        var parallel = Candidate(Foot(origin), ObjectSnapKind.Parallel);
        return parallel is not null && (extension is null || parallel.Distance < extension.Distance) ? parallel : extension;

        double Along(CadPoint from) => (pointer.X - from.X) * ux + (pointer.Y - from.Y) * uy;

        CadPoint Foot(CadPoint from)
        {
            var normal = (pointer.X - from.X) * uy - (pointer.Y - from.Y) * ux;
            return new CadPoint(pointer.X - normal * uy, pointer.Y + normal * ux);
        }

        ObjectSnapResult? Candidate(CadPoint point, ObjectSnapKind kind)
        {
            var distance = double.Hypot(point.X - pointer.X, point.Y - pointer.Y);
            return point != reference && distance <= tolerance ? new ObjectSnapResult(point, kind, EntityId, distance) : null;
        }
    }
}
