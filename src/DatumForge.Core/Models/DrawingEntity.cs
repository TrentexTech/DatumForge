using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace DatumForge.Core.Models;

public enum EntityKind { Line, Polyline, Circle, Arc, Rectangle, Text, Dimension, Ellipse, EllipticalArc, Spline, Bezier, Leader, CenterMark, Centerline, Hatch }
public enum DimensionKind { Linear, Radius, Diameter, Angular }
public enum TextJustification { Left, Center, Right }
public enum TextVerticalAlignment { Bottom, Middle, Top }
public enum ViewCaptionKind { None, Name, Detail, Section }

public enum MarkerKind { Detail, Section }
public sealed record DrawingMarker(Guid Id, MarkerKind Kind, string Letter);

// Keep the line box in font units so resizing and reopening need no installed font.
public sealed record TextPlacement(TextJustification Horizontal, TextVerticalAlignment Vertical,
    double WidthInEms, double HeightInEms);

public sealed record FeaturePoint(Guid Source, int Index);
public sealed record DraftAttachment(FeaturePoint First, FeaturePoint? Second = null, bool Vertical = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<Guid> OtherHoles { get; init; }

    public IEnumerable<Guid> Sources()
    {
        yield return First.Source;
        if (Second != null) yield return Second.Source;
        if (!OtherHoles.IsDefaultOrEmpty)
            foreach (var id in OtherHoles) yield return id;
    }
}

public sealed class DrawingEntity
{
    // Runtime back-reference. The document writes membership once, on the view.
    [JsonIgnore]
    public DrawingView? View { get; set; }
    [JsonInclude, JsonPropertyName("view"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal DrawingView? LegacyView { get => null; set => View = value; }
    [JsonIgnore]
    public bool IsViewVisible => View?.IsVisible != false;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ViewCaptionKind ViewCaption { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DrawingMarker? Marker { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HatchDefinition? Hatch { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DraftAttachment? Attachment { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public EntityKind Kind { get; set; }
    public Guid LayerId { get; set; }
    // Ellipses store the center and first axis tip here, and the perpendicular radius in Radius.
    public List<CadPoint> Points { get; set; } = [];
    // Ratio of drawn length to the value shown by a dimension or counted leader.
    public double MeasurementScale { get; set; } = 1;
    public double Radius { get; set; }
    // Parameters in radians on the local unit circle before scaling by the two radii.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double EllipseStart { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double EllipseSweep { get; set; }
    // Counted leaders retain the last measured radius when detached.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int HoleCount { get; set; }
    public string? Text { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsReference { get; set; }
    [JsonIgnore]
    public string? DimensionLabel
    {
        get
        {
            if (View?.NotToScale == true && (string.IsNullOrEmpty(Text) || Text.Contains("<>"))) return "NTS";
            if (!IsReference || Text?.TrimEnd().EndsWith(" REF", StringComparison.OrdinalIgnoreCase) == true) return Text;
            return (string.IsNullOrWhiteSpace(Text) ? "<>" : Text) + " REF";
        }
    }
    public double TextHeight { get; set; }
    public double TextRotationDegrees { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TextPlacement? TextPlacement { get; set; }

    // Radial dimensions store the center and label position in Points and the
    // measured curve radius in Radius. Angular dimensions store two ray points
    // in counterclockwise order with their vertex between them, plus the arc radius.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DimensionKind DimensionKind { get; set; }

    // Null follows the reference points (including legacy aligned dimensions).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? DimensionAxisDegrees { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DimensionOffset { get; set; }

    public DrawingEntity Clone()
    {
        var copy = (DrawingEntity)MemberwiseClone();
        copy.Points = [.. Points];
        return copy;
    }
}
