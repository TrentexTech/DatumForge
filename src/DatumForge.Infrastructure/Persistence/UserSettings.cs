using System.Text.Json.Serialization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

public sealed class UserSettings
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; set; } = CurrentFormatVersion;
    public UserPreferences Preferences { get; set; } = new();
    public WindowSettings Window { get; set; } = new();
    public List<PrintPreset> PrintPresets { get; set; } = [];
    public List<string> DrawingTemplates { get; set; } = [];
    public string DefaultDrawingTemplate { get; set; } = "";
    public Dictionary<string, string> KeyBindings { get; set; } = KeyBindingDefaults.Create();
    public List<RecentFileEntry> RecentProjects { get; set; } = [];
    public List<RecentFileEntry> RecentDrawings { get; set; } = [];
    public Dictionary<Guid, ProjectViewSettings> ProjectViews { get; set; } = [];

    public void RememberProject(string path, string? displayName = null) =>
        Remember(RecentProjects, path, displayName, Preferences.RecentItemLimit);

    public void RememberDrawing(string path, string? displayName = null) =>
        Remember(RecentDrawings, path, displayName, Preferences.RecentItemLimit);

    public bool ForgetProject(string path) => Forget(RecentProjects, path);

    public bool ForgetDrawing(string path) => Forget(RecentDrawings, path);

    public void RememberProjectView(Guid projectId, Guid layoutId, double zoom, CadPoint pan)
    {
        if (projectId == Guid.Empty || layoutId == Guid.Empty) return;
        if (!ProjectViews.TryGetValue(projectId, out var projectView))
        {
            projectView = new ProjectViewSettings();
            ProjectViews[projectId] = projectView;
        }

        projectView.Layouts[layoutId] = new LayoutViewSettings
        {
            Zoom = Math.Clamp(zoom, ViewportNavigation.MinimumZoom, ViewportNavigation.MaximumZoom),
            PanX = double.IsFinite(pan.X) ? pan.X : 0,
            PanY = double.IsFinite(pan.Y) ? pan.Y : 0,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
    }

    public bool TryGetProjectView(Guid projectId, Guid layoutId, out LayoutViewSettings view)
    {
        if (ProjectViews.TryGetValue(projectId, out var projectView) &&
            projectView.Layouts.TryGetValue(layoutId, out var storedView))
        {
            view = storedView;
            return true;
        }

        view = null!;
        return false;
    }

    public void Normalize()
    {
        Preferences ??= new UserPreferences();
        DrawingTemplates = (DrawingTemplates ?? []).Where(path => !string.IsNullOrWhiteSpace(path) &&
            Path.IsPathFullyQualified(path) && path.EndsWith(ProjectStore.TemplateExtension, StringComparison.OrdinalIgnoreCase))
            .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).ToList();
        DefaultDrawingTemplate ??= "";
        PrintPresets = (PrintPresets ?? []).Where(p => p is { IsValid: true })
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        Window ??= new WindowSettings();
        KeyBindings ??= [];
        RecentProjects ??= [];
        RecentDrawings ??= [];
        ProjectViews ??= [];
        foreach (var key in KeyBindings.Keys.ToArray())
            KeyBindings[key] = KeyBindings[key]?.Trim() ?? string.Empty;
        // An older settings file may already assign a new default shortcut to another action.
        foreach (var (key, gesture) in KeyBindingDefaults.Values)
        {
            if (KeyBindings.ContainsKey(key)) continue;
            var taken = gesture.Length > 0 && KeyBindings.Values.Contains(gesture, StringComparer.OrdinalIgnoreCase);
            KeyBindings[key] = taken ? string.Empty : gesture;
        }
        Preferences.Theme = string.Equals(Preferences.Theme, UserPreferences.LightTheme, StringComparison.OrdinalIgnoreCase)
            ? UserPreferences.LightTheme : UserPreferences.DarkTheme;
        Preferences.RecentItemLimit = Math.Clamp(Preferences.RecentItemLimit, 1, 50);
        Preferences.RecoverySeconds = Math.Clamp(Preferences.RecoverySeconds, 5, 3600);
        Preferences.HistoryCount = Math.Clamp(Preferences.HistoryCount, 1, 10000);
        Preferences.HistoryMiB = Math.Clamp(Preferences.HistoryMiB, 1, 102400);
        Preferences.Typography = Preferences.Typography?.Normalized() ?? new();
        if (!Enum.IsDefined(Preferences.ArcOrder)) Preferences.ArcOrder = ArcPointOrder.StartEndMid;
        NormalizeRecents(RecentProjects, Preferences.RecentItemLimit);
        NormalizeRecents(RecentDrawings, Preferences.RecentItemLimit);
        foreach (var projectId in ProjectViews.Keys.ToArray())
        {
            if (projectId == Guid.Empty || ProjectViews[projectId] is null)
            {
                ProjectViews.Remove(projectId);
                continue;
            }

            var projectView = ProjectViews[projectId];
            projectView.Layouts ??= [];
            foreach (var layoutId in projectView.Layouts.Keys.ToArray())
            {
                if (layoutId == Guid.Empty || projectView.Layouts[layoutId] is null)
                {
                    projectView.Layouts.Remove(layoutId);
                    continue;
                }

                projectView.Layouts[layoutId].Normalize();
            }
        }
    }

    private static void Remember(List<RecentFileEntry> entries, string path, string? displayName, int limit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var boundedLimit = Math.Clamp(limit, 1, 50);
        Forget(entries, fullPath);
        entries.Insert(0, new RecentFileEntry
        {
            Path = fullPath,
            DisplayName = string.IsNullOrWhiteSpace(displayName)
                ? Path.GetFileNameWithoutExtension(fullPath)
                : displayName,
            LastOpenedUtc = DateTimeOffset.UtcNow
        });
        if (entries.Count > boundedLimit)
            entries.RemoveRange(boundedLimit, entries.Count - boundedLimit);
    }

    private static bool Forget(List<RecentFileEntry> entries, string path)
    {
        var fullPath = SafeFullPath(path);
        return entries.RemoveAll(entry => PathComparer.Equals(SafeFullPath(entry.Path), fullPath)) > 0;
    }

    private static void NormalizeRecents(List<RecentFileEntry> entries, int limit)
    {
        var unique = entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Path))
            .OrderByDescending(entry => entry.LastOpenedUtc)
            .GroupBy(entry => SafeFullPath(entry.Path), PathComparer)
            .Select(group => group.First())
            .Take(limit)
            .ToList();
        foreach (var entry in unique)
        {
            entry.Path = SafeFullPath(entry.Path);
            if (string.IsNullOrWhiteSpace(entry.DisplayName))
                entry.DisplayName = Path.GetFileNameWithoutExtension(entry.Path);
        }
        entries.Clear();
        entries.AddRange(unique);
    }

    private static string SafeFullPath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}

public static class KeyBindingDefaults
{
    public const string Save = "save";
    public const string Undo = "undo";
    public const string Redo = "redo";
    public const string Erase = "erase";
    public const string CommandBar = "commandBar";
    public const string Select = "tool.select";
    public const string Line = "tool.line";
    public const string Polyline = "tool.polyline";
    public const string Spline = "tool.spline";
    public const string Bezier = "tool.bezier";
    public const string Polygon = "tool.polygon";
    public const string Circle = "tool.circle";
    public const string Ellipse = "tool.ellipse";
    public const string EllipticalArc = "tool.ellipticalArc";
    public const string Arc = "tool.arc";
    public const string Rectangle = "tool.rectangle";
    public const string CenterMark = "tool.centerMark";
    public const string Centerline = "tool.centerline";
    public const string Leader = "tool.leader";
    public const string Text = "tool.text";
    public const string Dimension = "tool.dimension";
    public const string DimHorizontal = "tool.dimHorizontal";
    public const string DimVertical = "tool.dimVertical";
    public const string DimRadius = "tool.dimRadius";
    public const string DimDiameter = "tool.dimDiameter";
    public const string DimAngular = "tool.dimAngular";
    public const string DimAngular3P = "tool.dimAngular3P";
    public const string Move = "tool.move";
    public const string Copy = "tool.copy";
    public const string Rotate = "tool.rotate";
    public const string Scale = "tool.scale";
    public const string Mirror = "tool.mirror";
    public const string Array = "tool.array";
    public const string Stretch = "tool.stretch";
    public const string Split = "tool.split";
    public const string Trim = "tool.trim";
    public const string Extend = "tool.extend";
    public const string Offset = "tool.offset";
    public const string Fillet = "tool.fillet";
    public const string Chamfer = "tool.chamfer";
    public const string Join = "tool.join";
    public const string Explode = "tool.explode";
    public const string ToggleGrid = "view.toggle-grid";
    public const string ToggleOrtho = "view.toggle-ortho";
    public const string TogglePolar = "view.toggle-polar";
    public const string ToggleGridSnap = "view.toggle-grid-snap";
    public const string ToggleObjectSnap = "view.toggle-object-snap";

    public static IReadOnlyDictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [Save] = "Ctrl+S",
        [Undo] = "Ctrl+Z",
        [Redo] = "Ctrl+Y",
        [Erase] = "Delete",
        [CommandBar] = "Ctrl+L",
        [Select] = string.Empty,
        [Line] = string.Empty,
        [Polyline] = string.Empty,
        [Spline] = string.Empty,
        [Bezier] = string.Empty,
        [Polygon] = string.Empty,
        [Circle] = string.Empty,
        [Ellipse] = string.Empty,
        [EllipticalArc] = string.Empty,
        [Arc] = string.Empty,
        [Rectangle] = string.Empty,
        [CenterMark] = string.Empty,
        [Centerline] = string.Empty,
        [Leader] = string.Empty,
        [Text] = string.Empty,
        [Dimension] = string.Empty,
        [DimHorizontal] = string.Empty,
        [DimVertical] = string.Empty,
        [DimRadius] = string.Empty,
        [DimDiameter] = string.Empty,
        [DimAngular] = string.Empty,
        [DimAngular3P] = string.Empty,
        [Move] = string.Empty,
        [Copy] = string.Empty,
        [Rotate] = string.Empty,
        [Scale] = string.Empty,
        [Mirror] = string.Empty,
        [Array] = string.Empty,
        [Stretch] = string.Empty,
        [Split] = string.Empty,
        [Trim] = string.Empty,
        [Extend] = string.Empty,
        [Offset] = string.Empty,
        [Fillet] = string.Empty,
        [Chamfer] = string.Empty,
        [Join] = string.Empty,
        [Explode] = string.Empty,
        [ToggleGrid] = "F7",
        [ToggleOrtho] = "F8",
        [TogglePolar] = "F10",
        [ToggleGridSnap] = "F9",
        [ToggleObjectSnap] = "F3"
    };

    public static Dictionary<string, string> Create() =>
        new(Values, StringComparer.OrdinalIgnoreCase);
}

public sealed class UserPreferences
{
    public const string DarkTheme = "Dark";
    public const string LightTheme = "Light";
    public string Theme { get; set; } = DarkTheme;
    public TypographyPreferences Typography { get; set; } = new();
    public int RecentItemLimit { get; set; } = 10;
    public int RecoverySeconds { get; set; } = 30;
    public int HistoryCount { get; set; } = 100;
    public int HistoryMiB { get; set; } = 512;
    public ArcPointOrder ArcOrder { get; set; } = ArcPointOrder.StartEndMid;
}

public sealed class WindowSettings
{
    public double Width { get; set; } = 1440;
    public double Height { get; set; } = 900;
    public bool IsMaximized { get; set; }
    public bool IsRibbonCollapsed { get; set; }
}

public sealed class ProjectViewSettings
{
    public Dictionary<Guid, LayoutViewSettings> Layouts { get; set; } = [];
}

public sealed class LayoutViewSettings
{
    public double Zoom { get; set; } = 1;
    public double PanX { get; set; }
    public double PanY { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }

    [JsonIgnore]
    public CadPoint Pan => new(PanX, PanY);

    public void Normalize()
    {
        Zoom = double.IsFinite(Zoom)
            ? Math.Clamp(Zoom, ViewportNavigation.MinimumZoom, ViewportNavigation.MaximumZoom)
            : 1;
        if (!double.IsFinite(PanX)) PanX = 0;
        if (!double.IsFinite(PanY)) PanY = 0;
    }
}

public sealed class RecentFileEntry
{
    public string Path { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public DateTimeOffset LastOpenedUtc { get; set; }

    [JsonIgnore]
    public string Location => System.IO.Path.GetDirectoryName(Path) ?? Path;
}
