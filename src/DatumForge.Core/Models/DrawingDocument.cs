using System.Text.Json.Serialization;

namespace DatumForge.Core.Models;

public enum DrawingUnits { Millimeters, Centimeters, Meters, Inches, Feet }

public static class DrawingUnitConversions
{
    public static double MillimetersPerUnit(this DrawingUnits units) => units switch
    {
        DrawingUnits.Millimeters => 1,
        DrawingUnits.Centimeters => 10,
        DrawingUnits.Meters => 1000,
        DrawingUnits.Inches => 25.4,
        DrawingUnits.Feet => 304.8,
        _ => throw new ArgumentOutOfRangeException(nameof(units))
    };
}

public sealed partial class DrawingDocument
{
    // Keep ordinary saves readable by v18. Those readers discard the whole style
    // when they encounter more than six decimal places, so gate that extension.
    public const int CurrentFormatVersion = 18;
    public const int ExtendedPrecisionFormatVersion = 19;
    public const int SheetFormatVersion = 20;
    public const int ModelLayoutFormatVersion = 21;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LayoutDefinition? ModelLayout { get; set; }
    public List<PaperSheet> Sheets { get; set; } = [];
    public int FormatVersion
    {
        get => ModelLayout != null ? Math.Max(field, ModelLayoutFormatVersion)
            : Sheets is { Count: > 0 } ? Math.Max(field, SheetFormatVersion)
            : DimensionStyle.Precision > 6 ? Math.Max(field, ExtendedPrecisionFormatVersion) : field;
        set;
    } = CurrentFormatVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ProjectId { get; set; }
    public string Name { get; set; } = "Drawing 1";
    public DrawingUnits Units { get; set; } = DrawingUnits.Millimeters;
    public string LetteringFont
    {
        get;
        init => field = FontFamilyName.Normalize(value, FontFamilyName.DrawingDefault);
    } = FontFamilyName.DrawingDefault;
    private DimensionStyle _dimensionStyle = DimensionStyle.Classic;
    public DimensionStyle DimensionStyle
    {
        get => _dimensionStyle;
        set => _dimensionStyle = value is { IsValid: true } ? value : DimensionStyle.Classic;
    }
    public List<DrawingLayer> Layers { get; set; } = [];
    public Guid? ActiveLayerId { get; set; }
    public List<DrawingEntity> Entities
    {
        get;
        set
        {
            field = value;
            _viewsDirty = true;
        }
    } = [];
    public int Revision { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public DrawingLayer? GetActiveLayer()
    {
        // Older drawings have no active layer ID. Preserve their insertion order.
        DrawingLayer? firstEditable = null;
        foreach (var layer in Layers)
        {
            if (!layer.IsVisible || layer.IsLocked) continue;
            if (layer.Id == ActiveLayerId) return layer;
            firstEditable ??= layer;
        }
        return firstEditable;
    }

    // In-memory edits can change bounds between saves. Revision tracks the file instead.
    internal int GeometryRevision { get; private set; }
    internal int LastAppendStart { get; private set; } = -1;

    internal void GeometryChanged(int appended = 0)
    {
        GeometryRevision++;
        LastAppendStart = appended > 0 ? Entities.Count - appended : -1;
        if (appended == 0) _viewsDirty = true;
        else
            for (var i = LastAppendStart; i < Entities.Count; i++)
                if (Entities[i].View != null) { _viewsDirty = true; break; }
        if (_viewsDirty) CollectViews();
    }
}
