using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public static class LeaderGeometry
{
    // A negative index identifies an arbitrary position on the rim.
    internal static DraftAttachment HoleLink(DrawingEntity primary, DrawingEntity[] holes) =>
        new(new(primary.Id, -1)) { OtherHoles = holes.Length == 1 ? default : [.. holes.Where(h => h != primary).Select(h => h.Id)] };

    public static bool Valid(DrawingEntity entity) =>
        entity.Points.Count == 2 && entity.Points[0] != entity.Points[1] &&
        double.IsFinite(EntityGeometry.Distance(entity.Points[0], entity.Points[1])) &&
        (entity.HoleCount == 0 ? !string.IsNullOrWhiteSpace(entity.Text) && !entity.Text.Any(char.IsControl)
            : entity.HoleCount > 0 && entity.Radius > 0 && double.IsFinite(2 * entity.Radius));

    public static string Label(DrawingEntity entity, DrawingUnits units, DimensionStyle style)
    {
        if (entity.HoleCount == 0) return entity.Text ?? "";
        if (entity.View?.NotToScale == true) return "NTS";
        var prefix = entity.HoleCount > 1 ? $"{entity.HoleCount} × " : "";
        var diameter = new CadDimension(default, default, default, 2 * entity.Radius / entity.MeasurementScale, Kind: DimensionKind.Diameter);
        return prefix + DimensionGeometry.Label(diameter, units, style);
    }

    public static DrawingEntity? Callout(CadPoint center, double radius, int count, CadPoint landing)
    {
        var distance = EntityGeometry.Distance(center, landing);
        if (!double.IsFinite(distance) || distance <= radius) return null;
        var tip = new CadPoint(center.X + (landing.X - center.X) / distance * radius,
            center.Y + (landing.Y - center.Y) / distance * radius);
        var leader = new DrawingEntity { Kind = EntityKind.Leader, Points = [tip, landing], Radius = radius, HoleCount = count };
        return Valid(leader) ? leader : null;
    }
}
