namespace DatumForge.Core.Editing;

/// <summary>Label bounds and spacing shared by the viewport and SVG export.</summary>
public readonly record struct AnnotationLabel(double Width, double Height)
{
    public const double ElbowMm = 3;
    public const double LeaderGapMm = 1;
    public const double DimensionGapMm = 1.5;
    public const double PaddingMm = 1;
    public const double LineSpacing = 1.2;
    public const double BaselineFromBottom = .2;

    public static AnnotationLabel Measure(string label, double height, Func<string, double> widthInEms)
    {
        if (label.AsSpan().IndexOfAny('\r', '\n') < 0) return new(widthInEms(label) * height, height);
        var lines = label.ReplaceLineEndings("\n").Split('\n');
        return new(lines.Max(widthInEms) * height, height * (1 + LineSpacing * (lines.Length - 1)));
    }

    // Decide in drawing units so rounding at different zoom levels cannot move a close-fitting label.
    public double InlineGap(CadDimension dimension, double mm)
    {
        var dx = Math.Abs(dimension.End.X - dimension.Start.X) / dimension.Length;
        var dy = Math.Abs(dimension.End.Y - dimension.Start.Y) / dimension.Length;
        var gap = dx * Width + dy * Height + 2 * PaddingMm * mm;
        var arrow = AnnotationArrowhead.DimensionLength(dimension.Length, mm);
        return gap + 2 * arrow <= dimension.Length ? gap : 0;
    }

    public double Clearance(double nx, double ny, double mm) =>
        (Math.Abs(nx) * Width + Math.Abs(ny) * Height) / 2 + DimensionGapMm * mm;
}
