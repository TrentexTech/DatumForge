using System.Text.Json.Serialization;

namespace DatumForge.Core.Models;

public enum OrthoPlane { Standard, Top, Left, Right }

[Flags]
public enum ObjectSnapMode
{
    None = 0,
    Endpoint = 1,
    Midpoint = 2,
    Center = 4,
    Intersection = 8,
    Quadrant = 16,
    Nearest = 32,
    Perpendicular = 64,
    Tangent = 128,
    Extension = 256,
    Parallel = 512
}

public sealed class ProjectDocument
{
    public const int CurrentFormatVersion = 1;
    public const int SheetFormatVersion = 2;
    public List<PaperSheet> Sheets { get; set; } = [];
    public int FormatVersion
    {
        get => Sheets is { Count: > 0 } ? Math.Max(field, SheetFormatVersion) : field;
        set;
    } = CurrentFormatVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled Project";
    public ProjectSettings Settings { get; set; } = new();
    public Dictionary<string, string> Properties { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<LayoutDefinition> Layouts { get; set; } = [];
    public List<DrawingReference> Drawings { get; set; } = [];
    public int Revision { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ProjectSettings
{
    public string Author { get; set; } = Environment.UserName;
    public DrawingUnits DefaultUnits { get; set; } = DrawingUnits.Millimeters;
    public double DefaultGridSpacing { get; set; } = 25;
    public bool DefaultShowGrid { get; set; } = true;
    public bool DefaultSnapToGrid { get; set; } = true;
    public bool CreateHistoryOnSave { get; set; } = true;
    public int HistoryLimit { get; set; } = 100;

    public LayoutDefinition CreateModelLayout(Guid drawingId) => new()
    {
        ActiveDrawingId = drawingId,
        GridSpacing = double.IsFinite(DefaultGridSpacing) && DefaultGridSpacing > 0 ? DefaultGridSpacing : 25,
        ShowGrid = DefaultShowGrid,
        SnapToGrid = DefaultSnapToGrid
    };
}

public sealed class DrawingReference
{
    public Guid DrawingId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
}

public sealed class LayoutDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Model";
    public Guid? ActiveDrawingId { get; set; }
    public string BackgroundColor { get; set; } = "#101419";
    public bool ShowGrid { get; set; } = true;
    public bool ShowMinorGrid { get; set; } = true;
    public double GridOpacity
    {
        get;
        set => field = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : .2;
    } = .2;
    public bool SnappingAidsEnabled { get; set; } = true;
    public bool SnapToGrid { get; set; } = true;
    public bool SnapToObjects { get; set; } = true;
    public bool OrthographicTracking { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public OrthoPlane TrackingPlane { get; set; }
    public bool PolarTracking { get; set; }
    public double PolarIncrementDegrees { get; set; } = 45;
    public ObjectSnapMode ObjectSnaps { get; set; } =
        ObjectSnapMode.Endpoint | ObjectSnapMode.Midpoint | ObjectSnapMode.Center |
        ObjectSnapMode.Intersection | ObjectSnapMode.Quadrant;
    public bool ShowLineWeights { get; set; } = true;
    public bool ScaleLineWeights { get; set; }
    public double GridSpacing { get; set; } = 25;
    [JsonIgnore]
    public double Zoom { get; set; } = 1;
    [JsonIgnore]
    public CadPoint Pan { get; set; }
    public List<ViewportModuleDefinition> ViewportModules { get; set; } = ViewportModuleDefinition.CreateDefault();

    // Take drafting settings from the selected layout without copying workspace state.
    public LayoutDefinition CopyForModel(Guid drawingId)
    {
        var copy = (LayoutDefinition)MemberwiseClone();
        copy.Id = Guid.NewGuid();
        copy.Name = "Model";
        copy.ActiveDrawingId = drawingId;
        copy.Zoom = 1;
        copy.Pan = default;
        copy.ViewportModules = ViewportModuleDefinition.CreateDefault();
        return copy;
    }

    public void NormalizeViewportModules()
    {
        if (ViewportModules is null)
        {
            ViewportModules = ViewportModuleDefinition.CreateDefault();
            return;
        }

        var seen = new HashSet<ViewportModuleKind>();
        ViewportModules = ViewportModules
            .Where(module => seen.Add(module.Kind))
            .Select(module =>
            {
                module.Size = double.IsFinite(module.Size)
                    ? Math.Clamp(module.Size, module.Kind == ViewportModuleKind.Viewer ? 320 : 160, 1600)
                    : ViewportModuleDefinition.DefaultSize(module.Kind);
                return module;
            })
            .ToList();

    }
}

public enum ViewportModuleKind
{
    Layers,
    Viewer,
    Properties
}

public sealed class ViewportModuleDefinition
{
    public ViewportModuleKind Kind { get; set; }
    public double Size { get; set; }

    public static double DefaultSize(ViewportModuleKind kind) => kind switch
    {
        ViewportModuleKind.Layers => 230,
        ViewportModuleKind.Properties => 270,
        _ => 800
    };

    public static List<ViewportModuleDefinition> CreateDefault() =>
    [
        new() { Kind = ViewportModuleKind.Layers, Size = DefaultSize(ViewportModuleKind.Layers) },
        new() { Kind = ViewportModuleKind.Viewer, Size = DefaultSize(ViewportModuleKind.Viewer) },
        new() { Kind = ViewportModuleKind.Properties, Size = DefaultSize(ViewportModuleKind.Properties) }
    ];
}
