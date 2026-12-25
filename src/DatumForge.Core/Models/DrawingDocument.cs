namespace DatumForge.Core.Models;

public enum DrawingUnits { Millimeters, Centimeters, Meters, Inches, Feet }

public sealed class DrawingDocument
{
    public const int CurrentFormatVersion = 7;
    public int FormatVersion { get; set; } = CurrentFormatVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ProjectId { get; set; }
    public string Name { get; set; } = "Drawing 1";
    public DrawingUnits Units { get; set; } = DrawingUnits.Millimeters;
    public List<DrawingLayer> Layers { get; set; } = [];
    public Guid? ActiveLayerId { get; set; }
    public List<DrawingEntity> Entities { get; set; } = [];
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
    }
}
