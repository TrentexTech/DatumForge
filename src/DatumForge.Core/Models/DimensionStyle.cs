namespace DatumForge.Core.Models;

/// <summary>Null precision keeps the original compact display of up to three decimals.</summary>
public sealed record DimensionStyle(bool FilledArrows = false, bool InlineText = false, bool HideUnits = false, int? Precision = null)
{
    public static DimensionStyle Classic { get; } = new();
    public static DimensionStyle Technical { get; } = new(true, true, true);
    public double LabelHeightMm { get; init; } = 3.5;
    internal bool IsValid => Precision is (null or >= 0 and <= 6) && LabelHeightMm is >= 1 and <= 25;
}
