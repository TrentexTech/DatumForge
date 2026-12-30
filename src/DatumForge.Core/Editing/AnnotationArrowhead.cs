namespace DatumForge.Core.Editing;

/// <summary>Use the same units for the span and the scale, whether drawing units or screen pixels.</summary>
public static class AnnotationArrowhead
{
    private const double LengthMm = 2.5;

    public static double DimensionLength(double span, double unitsPerMillimeter) =>
        Math.Min(LengthMm * unitsPerMillimeter, span / 3);

    public static double LeaderLength(double distance, double unitsPerMillimeter) =>
        Math.Min(LengthMm * unitsPerMillimeter, distance / 2);

    public static double HalfWidth(double length) => length * .4;
}
