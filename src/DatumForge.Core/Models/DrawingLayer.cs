namespace DatumForge.Core.Models;

public enum CadLineType { Continuous, Dashed, Dotted, DashDot, Center }

public static class LinePatterns
{
    // Alternating dash and gap lengths, measured in multiples of the stroke width.
    public static IReadOnlyList<double> Dashes(CadLineType type) => type switch
    {
        CadLineType.Dashed => [8, 5],
        CadLineType.Dotted => [1, 4],
        CadLineType.DashDot => [8, 4, 1, 4],
        CadLineType.Center => [12, 4, 2, 4],
        _ => []
    };
}

public sealed class DrawingLayer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Layer 0";
    public bool IsVisible { get; set; } = true;
    public bool IsLocked { get; set; }
    public bool IsPrintable { get; set; } = true;
    public string Color { get; set; } = "#E8EDF2";
    public CadLineType LineType { get; set; } = CadLineType.Continuous;
    public double LineWeightMm { get; set; } = 0.25;
    public double Opacity { get; set; } = 1;
    public string? Group { get; set; }

    public bool IsDrawable() => IsVisible && Opacity > 0;

    public DrawingLayer Clone() => (DrawingLayer)MemberwiseClone();
}
