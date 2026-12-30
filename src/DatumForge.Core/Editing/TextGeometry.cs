using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public static class TextGeometry
{
    public const double DefaultHeight = 12;
    private const double CharacterWidthFactor = 0.6;

    public static double Height(DrawingEntity entity) =>
        double.IsFinite(entity.TextHeight) && entity.TextHeight > 0
            ? entity.TextHeight
            : DefaultHeight;

    public static void Normalize(DrawingEntity entity)
    {
        if (entity.Kind != EntityKind.Text) return;
        entity.TextHeight = Height(entity);
        entity.TextRotationDegrees = NormalizeDegrees(entity.TextRotationDegrees);
    }

    public static double Width(DrawingEntity entity) => entity.TextPlacement is { } placement
        ? placement.WidthInEms * Height(entity) : Width(entity.Text, Height(entity));

    public static double LineHeight(DrawingEntity entity) =>
        (entity.TextPlacement?.HeightInEms ?? 1) * Height(entity);

    // Points[0] remains the lower left for older readers. Rotate both offsets in local text space.
    private static CadPoint AnchorOffset(DrawingEntity entity)
    {
        if (entity.TextPlacement is not { } placement) return default;
        var x = DistanceFromLeft(placement.Horizontal, Width(entity));
        var y = DistanceBelowAnchor(placement.Vertical, LineHeight(entity));
        var (sin, cos) = double.SinCosPi(entity.TextRotationDegrees / 180);
        return new(x * cos - y * sin, x * sin + y * cos);
    }

    public static double DistanceFromLeft(TextJustification horizontal, double width) => horizontal switch
    {
        TextJustification.Center => width / 2,
        TextJustification.Right => width,
        _ => 0
    };

    public static double DistanceBelowAnchor(TextVerticalAlignment vertical, double lineHeight) => vertical switch
    {
        TextVerticalAlignment.Middle => lineHeight / 2,
        TextVerticalAlignment.Top => lineHeight,
        _ => 0
    };

    public static CadPoint Anchor(DrawingEntity entity)
    {
        var offset = AnchorOffset(entity);
        return new(entity.Points[0].X + offset.X, entity.Points[0].Y + offset.Y);
    }

    public static void SetAnchor(DrawingEntity entity, CadPoint anchor)
    {
        var offset = AnchorOffset(entity);
        entity.Points[0] = new(anchor.X - offset.X, anchor.Y - offset.Y);
    }

    public static double Width(string? text, double height) =>
        height * CharacterWidthFactor * Math.Max(1, text?.Length ?? 0);

    private static (double Width, double Height) Size(DrawingEntity entity, TextPlacement? measured)
    {
        if (measured is null) return (Width(entity), LineHeight(entity));
        var height = Height(entity);
        return (height * measured.WidthInEms, height * measured.HeightInEms);
    }

    public static CadPoint[] Corners(DrawingEntity entity, TextPlacement? measured = null)
    {
        if (entity.Points.Count == 0) return [];
        var insertion = entity.Points[0];
        var radians = DegreesToRadians(entity.TextRotationDegrees);
        var baseline = new CadPoint(Math.Cos(radians), Math.Sin(radians));
        var vertical = new CadPoint(-baseline.Y, baseline.X);
        var (width, height) = Size(entity, measured);
        var lowerRight = Offset(insertion, baseline, width);
        var upperLeft = Offset(insertion, vertical, height);
        return
        [
            insertion,
            lowerRight,
            Offset(lowerRight, vertical, height),
            upperLeft
        ];
    }

    public static bool Contains(DrawingEntity entity, CadPoint point, double tolerance, TextPlacement? measured = null)
    {
        if (entity.Points.Count == 0) return false;
        var (x, y) = BoundsOffsets(entity, point, measured);
        return x <= tolerance && y <= tolerance;
    }

    internal static double DistanceTo(DrawingEntity entity, CadPoint point, TextPlacement? measured = null)
    {
        var (x, y) = BoundsOffsets(entity, point, measured);
        return double.Hypot(Math.Max(0, x), Math.Max(0, y));
    }

    // Signed distances past the nearest boundary on each rotated local axis.
    private static (double X, double Y) BoundsOffsets(DrawingEntity entity, CadPoint point, TextPlacement? measured)
    {
        var insertion = entity.Points[0];
        var radians = DegreesToRadians(entity.TextRotationDegrees);
        var cosine = Math.Cos(radians);
        var sine = Math.Sin(radians);
        var dx = point.X - insertion.X;
        var dy = point.Y - insertion.Y;
        var localX = dx * cosine + dy * sine;
        var localY = -dx * sine + dy * cosine;
        var (width, height) = Size(entity, measured);
        return (Math.Max(-localX, localX - width), Math.Max(-localY, localY - height));
    }

    public static double NormalizeDegrees(double degrees)
    {
        if (!double.IsFinite(degrees)) return 0;
        var normalized = degrees % 360;
        return normalized < 0 ? normalized + 360 : normalized;
    }

    public static double MirroredRotation(double degrees, CadPoint axisStart, CadPoint axisEnd)
    {
        var axisAngle = Math.Atan2(axisEnd.Y - axisStart.Y, axisEnd.X - axisStart.X);
        var reflected = 2 * axisAngle - DegreesToRadians(degrees);
        return NormalizeDegrees(reflected * 180 / Math.PI);
    }

    private static CadPoint Offset(CadPoint point, CadPoint direction, double distance) =>
        new(point.X + direction.X * distance, point.Y + direction.Y * distance);

    private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180;
}
