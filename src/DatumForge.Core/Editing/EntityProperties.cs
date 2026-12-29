using System.Globalization;
using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public sealed record EntityProperty(string Key, string Label, string? Value);
public sealed record EntityMeasurement(string Label, double Value, bool IsArea = false);

/// <summary>One field definition supplies both the inspector value and the edit on a private copy.</summary>
public static class EntityProperties
{
    private sealed record Field(string Key, string Label, double Value, Action<double> Write, bool Positive = false);

    public static int VertexCount(DrawingEntity entity) =>
        entity.Kind is not (EntityKind.Polyline or EntityKind.Spline or EntityKind.Bezier) ? 0 : entity.Points.Count - (RepeatedStart(entity.Points) ? 1 : 0);

    private static bool RepeatedStart(List<CadPoint> points) => points.Count > 3 && points[0] == points[^1];

    public static IReadOnlyList<EntityProperty> Common(IReadOnlyList<DrawingEntity> selection, int vertex = 1)
    {
        if (selection.Count == 0) return [];
        var fields = new Dictionary<string, EntityProperty>();
        for (var index = 0; index < selection.Count; index++)
        {
            var entity = selection[index];
            if (EntityInspection.Problem(entity) is not null) return [];
            var current = Fields(entity, vertex).Select(f =>
                new EntityProperty(f.Key, f.Label, f.Value.ToString("R", CultureInfo.InvariantCulture))).ToList();
            if (entity.Kind == EntityKind.Dimension)
                current.Add(new("REFERENCE", "Reference", entity.IsReference ? "On" : "Off"));
            if (entity.Hatch is { } hatch)
            {
                current.Add(new("PATTERN", "Pattern", hatch.Pattern.ToString()));
                current.Add(new("ASSOCIATIVE", "Associative", hatch.Associative ? "On" : "Off"));
            }
            if (entity.Kind == EntityKind.Text)
            {
                var box = entity.TextPlacement;
                current.Add(new("ALIGNMENT", "Alignment",
                    $"{box?.Vertical ?? TextVerticalAlignment.Bottom} {box?.Horizontal ?? TextJustification.Left}"));
            }
            if (entity.Kind == EntityKind.Text || entity is { Kind: EntityKind.Leader, HoleCount: 0 }) current.Add(new("TEXT", "Content", entity.Text));
            if (index == 0)
            {
                foreach (var field in current) fields.Add(field.Key, field);
                continue;
            }
            foreach (var key in fields.Keys.ToArray())
            {
                var other = current.Find(f => f.Key == key);
                if (other is null) fields.Remove(key);
                else if (fields[key].Value != other.Value) fields[key] = fields[key] with { Value = null };
            }
            if (fields.Count == 0) break;
        }
        return fields.Values.ToArray();
    }

    public static IReadOnlyList<EntityMeasurement> Measurements(DrawingEntity entity)
    {
        if (EntityInspection.Problem(entity) is not null) return [];
        var result = new List<EntityMeasurement>();
        if (entity.Kind is EntityKind.Circle or EntityKind.Ellipse or EntityKind.EllipticalArc or EntityKind.Rectangle or EntityKind.Arc or EntityKind.Polyline or EntityKind.Spline or EntityKind.Bezier &&
            EntityInspection.Length(entity) is { } length)
            result.Add(new(entity.Kind switch
            {
                EntityKind.Circle => "Circumference",
                EntityKind.Arc or EntityKind.EllipticalArc => "Arc length",
                EntityKind.Rectangle or EntityKind.Ellipse => "Perimeter",
                _ => "Length"
            }, length));
        if (EntityInspection.Area(entity) is { } area) result.Add(new("Area", area, true));
        if (entity.View?.NotToScale != true)
        {
            if (entity.Kind == EntityKind.Dimension && entity.DimensionKind != DimensionKind.Angular &&
                DimensionGeometry.TryCreate(entity, out var dimension))
                result.Add(new("Measured", dimension.Length / entity.MeasurementScale));
            else if (entity.View is { Scale: not 1 } view)
            {
                if (EntityInspection.Length(entity) is { } drawn) result.Add(new("True length", drawn / view.Scale));
                if (EntityInspection.Area(entity) is { } surface) result.Add(new("True area", surface / view.Scale / view.Scale, true));
                if (ObjectSnapper.TryGetCurve(entity, out var curve)) result.Add(new("True diameter", 2 * curve.Radius / view.Scale));
            }
        }
        return result;
    }

    internal static string? Change(DrawingEntity entity, string key, double number, string text)
    {
        if (EntityInspection.Problem(entity) is { } problem) return problem;
        if (key == "TEXT" && (entity.Kind == EntityKind.Text || entity is { Kind: EntityKind.Leader, HoleCount: 0 }))
        {
            if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl)) return "Enter single-line text.";
            if (entity.Text != text)
            {
                entity.ViewCaption = ViewCaptionKind.None;
                entity.Marker = null;
            }
            entity.Text = text;
        }
        else
        {
            var vertex = 1;
            if (key.Length >= 3 && key[0] == 'V') int.TryParse(key.AsSpan(1, key.Length - 2), out vertex);
            var field = Fields(entity, vertex).FirstOrDefault(f => f.Key == key);
            if (field is null) return $"{key} is not editable on {entity.Kind}.";
            if (!double.IsFinite(number) || field.Positive && number <= 0)
                return $"Enter a {(field.Positive ? "positive" : "finite")} value for {field.Label}.";
            if (key == "SWEEP" && (number == 0 || Math.Abs(number) >= 360))
                return "Use a nonzero sweep smaller than a full turn.";
            if (entity.DimensionKind == DimensionKind.Angular && key == "ANGLE" && (number <= 0 || number >= 360))
                return "Use an angle between 0 and 360 degrees, excluding both endpoints.";
            if (key == "COUNT" && (number != Math.Truncate(number) || number > int.MaxValue))
                return "Enter a whole number of holes.";
            if (field.Value == number) return null;
            field.Write(number);
        }

        return ValidateEdit(entity);
    }

    internal static string? ValidateEdit(DrawingEntity entity)
    {
        if (EntityInspection.Problem(entity) is { } error) return error;
        if (entity.Kind == EntityKind.Text && TextGeometry.Corners(entity).Any(p => !Finite(p)))
            return "Text bounds out of range.";
        if (entity.Kind == EntityKind.Arc && ArcGeometry.TryCreate(entity.Points[0], entity.Points[1], entity.Points[2], out var arc))
            entity.Radius = arc.Radius;
        if (entity.Kind == EntityKind.Circle && (!double.IsFinite(entity.Points[0].X + entity.Radius) ||
            !double.IsFinite(entity.Points[0].X - entity.Radius) || !double.IsFinite(entity.Points[0].Y + entity.Radius) ||
            !double.IsFinite(entity.Points[0].Y - entity.Radius))) return "Circle bounds out of range.";
        if (entity.DimensionKind == DimensionKind.Linear && DimensionGeometry.TryCreate(entity, out var dimension))
            entity.Radius = dimension.Length;
        if (entity.Kind is EntityKind.Line or EntityKind.Rectangle)
            entity.Radius = EntityInspection.Distance(entity.Points[0], entity.Points[entity.Kind == EntityKind.Rectangle ? 2 : 1]);
        return double.IsFinite(entity.Radius) ? null : "Size out of range.";
    }

    private static bool Finite(CadPoint p) => double.IsFinite(p.X) && double.IsFinite(p.Y);

    private static IEnumerable<Field> Fields(DrawingEntity entity, int vertex)
    {
        var p = entity.Points;
        if (entity.Kind == EntityKind.Dimension && entity.DimensionKind != DimensionKind.Angular ||
            entity.Kind == EntityKind.Leader && entity.HoleCount > 0)
            yield return new("VIEWSCALE", "View scale", entity.MeasurementScale, n => entity.MeasurementScale = n, true);
        switch (entity.Kind)
        {
            case EntityKind.Hatch when entity.Hatch is { } hatch:
                yield return new("SPACING", "Spacing", hatch.Spacing, n => entity.Hatch = hatch with { Spacing = n }, true);
                yield return new("ANGLE", "Angle (°)", hatch.Angle, n => entity.Hatch = hatch with { Angle = n });
                foreach (var field in Position("Origin", p[0], point => p[0] = point)) yield return field;
                break;
            case EntityKind.Leader:
                foreach (var field in Position("Tip", p[0], point => p[0] = point)) yield return field;
                foreach (var field in Position("Label", p[1], point => p[1] = point)) yield return field;
                if (entity.HoleCount > 0)
                {
                    yield return new("COUNT", "Holes", entity.HoleCount, n => entity.HoleCount = (int)n, true);
                    yield return new("DIAMETER", "Diameter", entity.Radius * 2, n => entity.Radius = n / 2, true);
                }
                break;
            case EntityKind.Dimension when AngularDimension.TryGetArc(entity, out var angleArc):
                foreach (var field in Position("Vertex", p[1], point => Translate(p, p[1], point))) yield return field;
                yield return new("RADIUS", "Arc radius", entity.Radius, n => entity.Radius = n, true);
                var startDegrees = angleArc.StartAngle * 180 / Math.PI;
                var span = angleArc.SweepAngle * 180 / Math.PI;
                yield return new("STARTANGLE", "Start (°)", startDegrees, n =>
                {
                    p[0] = Polar(p[1], EntityInspection.Distance(p[0], p[1]), n);
                    p[2] = Polar(p[1], EntityInspection.Distance(p[2], p[1]), n % 360 + span);
                });
                yield return new("ANGLE", "Angle (°)", span, n =>
                    p[2] = Polar(p[1], EntityInspection.Distance(p[2], p[1]), startDegrees + n), true);
                break;
            case EntityKind.Dimension when entity.DimensionKind is DimensionKind.Radius or DimensionKind.Diameter:
                foreach (var field in Position("Center", p[0], point => Translate(p, p[0], point))) yield return field;
                foreach (var field in Position("Label", p[1], point => p[1] = point)) yield return field;
                yield return new("ANGLE", "Angle (°)", Angle(p[0], p[1]),
                    n => p[1] = Polar(p[0], EntityInspection.Distance(p[0], p[1]), n));
                if (entity.DimensionKind == DimensionKind.Diameter)
                    yield return new("DIAMETER", "Diameter", entity.Radius * 2, n => entity.Radius = n / 2, true);
                else
                    yield return new("RADIUS", "Radius", entity.Radius, n => entity.Radius = n, true);
                break;
            case EntityKind.CenterMark:
                foreach (var field in Position("Center", p[0], point => Translate(p, p[0], point))) yield return field;
                var arm = EntityInspection.Distance(p[0], p[1]);
                var tilt = Angle(p[0], p[1]);
                yield return new("LENGTH", "Arm length", arm, n => p[1] = Polar(p[0], n, tilt), true);
                yield return new("ANGLE", "Angle (°)", tilt, n => p[1] = Polar(p[0], arm, n));
                break;
            case EntityKind.Centerline:
            case EntityKind.Line:
            case EntityKind.Dimension:
                foreach (var field in Position("Start", p[0], point => p[0] = point)) yield return field;
                foreach (var field in Position("End", p[1], point => p[1] = point)) yield return field;
                if (entity.Kind == EntityKind.Dimension)
                {
                    yield return new("OFFSET", "Offset", entity.DimensionOffset, n => entity.DimensionOffset = n);
                    if (entity.DimensionAxisDegrees is { } axis && DimensionGeometry.TryCreate(entity, out var line))
                    {
                        var (sin, cos) = double.SinCosPi(axis / 180);
                        var sign = Math.Sign((p[1].X - p[0].X) * cos + (p[1].Y - p[0].Y) * sin);
                        yield return new("LENGTH", "Length", line.Length, n =>
                        {
                            var delta = sign * (n - line.Length);
                            p[1] = new(p[1].X + delta * cos, p[1].Y + delta * sin);
                        }, true);
                        break;
                    }
                }
                var length = EntityInspection.Distance(p[0], p[1]);
                var angle = Angle(p[0], p[1]);
                yield return new("LENGTH", "Length", length, n => p[1] = Polar(p[0], n, angle), true);
                yield return new("ANGLE", "Angle (°)", angle, n => p[1] = Polar(p[0], length, n));
                break;
            case EntityKind.Ellipse or EntityKind.EllipticalArc when CadEllipse.TryCreate(entity, out var ellipse):
                foreach (var field in Position("Center", p[0], point => Translate(p, p[0], point))) yield return field;
                var degrees = Angle(p[0], p[1]);
                yield return new("RADIUSX", "First radius", ellipse.RadiusX, n => p[1] = Polar(p[0], n, degrees), true);
                yield return new("RADIUSY", "Second radius", ellipse.RadiusY, n => entity.Radius = n, true);
                yield return new("ANGLE", "Angle (°)", degrees, n => p[1] = Polar(p[0], ellipse.RadiusX, n));
                if (ellipse.IsArc)
                {
                    yield return new("STARTANGLE", "Start parameter (°)", ellipse.StartAngle * 180 / Math.PI,
                        n => entity.EllipseStart = ArcGeometry.NormalizePositive(n % 360 * Math.PI / 180));
                    yield return new("SWEEP", "Sweep (°)", ellipse.SweepAngle * 180 / Math.PI,
                        n => entity.EllipseSweep = n * Math.PI / 180);
                }
                break;
            case EntityKind.Circle:
                foreach (var field in Position("Center", p[0], point => Translate(p, p[0], point))) yield return field;
                void Resize(double radius)
                {
                    if (p.Count == 2) p[1] = Polar(p[0], radius, Angle(p[0], p[1]));
                    entity.Radius = radius;
                }
                yield return new("RADIUS", "Radius", entity.Radius, Resize, true);
                yield return new("DIAMETER", "Diameter", 2 * entity.Radius, n => Resize(n / 2), true);
                break;
            case EntityKind.Text:
                foreach (var field in Position("Insertion", TextGeometry.Anchor(entity), point => TextGeometry.SetAnchor(entity, point))) yield return field;
                yield return new("HEIGHT", "Height", TextGeometry.Height(entity), n => entity.TextHeight = n, true);
                yield return new("ROTATION", "Rotation (°)", entity.TextRotationDegrees,
                    n => entity.TextRotationDegrees = TextGeometry.NormalizeDegrees(n));
                break;
            case EntityKind.Bezier when vertex > 0 && vertex <= VertexCount(entity):
                var index = vertex - 1;
                var label = index % 3 == 0 ? "Anchor" : "Handle";
                foreach (var field in Position($"V{vertex}", p[index], point => BezierGeometry.MovePoint(p, index, point)))
                    yield return field with { Label = $"{label} {field.Label}" };
                break;
            case EntityKind.Polyline or EntityKind.Spline when vertex > 0 && vertex <= VertexCount(entity):
                var closed = RepeatedStart(p);
                foreach (var field in Position($"V{vertex}", p[vertex - 1], point =>
                {
                    p[vertex - 1] = point;
                    if (closed && vertex == 1) p[^1] = point;
                })) yield return field;
                break;
            case EntityKind.Rectangle:
                var corners = RectangleGeometry.Corners(p);
                var origin = corners[0];
                var width = EntityInspection.Distance(origin, corners[1]);
                var height = EntityInspection.Distance(origin, corners[3]);
                var direction = Angle(origin, corners[1]);
                var turn = Math.IEEERemainder(Angle(origin, corners[3]) - direction, 360) < 0 ? -90 : 90;
                void Rectangle(CadPoint start, double w, double h, double degrees)
                {
                    var second = Polar(start, w, degrees);
                    entity.Points = [start, second, Polar(second, h, degrees + turn), Polar(start, h, degrees + turn)];
                }
                foreach (var field in Position("Origin", origin, point => Rectangle(point, width, height, direction)))
                    yield return field;
                yield return new("WIDTH", "Width", width, n => Rectangle(origin, n, height, direction), true);
                yield return new("HEIGHT", "Height", height, n => Rectangle(origin, width, n, direction), true);
                yield return new("ANGLE", "Angle (°)", direction, n => Rectangle(origin, width, height, n));
                break;
            case EntityKind.Arc when ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc):
                foreach (var field in Position("Center", arc.Center, point => Translate(p, arc.Center, point))) yield return field;
                yield return new("RADIUS", "Radius", arc.Radius, n =>
                {
                    for (var i = 0; i < p.Count; i++) p[i] = Polar(arc.Center, n, Angle(arc.Center, p[i]));
                }, true);
                var start = arc.StartAngle * 180 / Math.PI;
                var sweep = arc.SweepAngle * 180 / Math.PI;
                void SetArc(double a, double s) => entity.Points =
                    [Polar(arc.Center, arc.Radius, a), Polar(arc.Center, arc.Radius, a + s / 2), Polar(arc.Center, arc.Radius, a + s)];
                yield return new("STARTANGLE", "Start (°)", start, n => SetArc(n % 360, sweep));
                yield return new("SWEEP", "Sweep (°)", sweep, n => SetArc(start, n));
                break;
        }
    }

    private static IEnumerable<Field> Position(string name, CadPoint point, Action<CadPoint> set)
    {
        yield return new(name.ToUpperInvariant() + "X", name + " X", point.X, n => set(point with { X = n }));
        yield return new(name.ToUpperInvariant() + "Y", name + " Y", point.Y, n => set(point with { Y = n }));
    }

    private static void Translate(List<CadPoint> points, CadPoint from, CadPoint to)
    {
        for (var i = 0; i < points.Count; i++)
            points[i] = new(to.X + (points[i].X - from.X), to.Y + (points[i].Y - from.Y));
    }

    private static double Angle(CadPoint a, CadPoint b) => 180 * double.Atan2Pi(b.Y - a.Y, b.X - a.X);

    private static CadPoint Polar(CadPoint origin, double length, double degrees)
    {
        var (sin, cos) = double.SinCosPi(degrees % 360 / 180);
        return new(origin.X + length * cos, origin.Y + length * sin);
    }
}
