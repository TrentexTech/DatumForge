namespace DatumForge.Core.Models;

/// <summary>Null precision adapts the number of decimal places to small measurements.</summary>
public sealed record DimensionStyle(bool FilledArrows = false, bool InlineText = false, bool HideUnits = false, int? Precision = null)
{
    public const int MaximumPrecision = 12;
    public static DimensionStyle Classic { get; } = new();
    public static DimensionStyle Technical { get; } = new(true, true, true);
    public double LabelHeightMm { get; init; } = 3.5;
    internal bool IsValid => Precision is (null or >= 0 and <= MaximumPrecision) && LabelHeightMm is >= 1 and <= 25;
}
