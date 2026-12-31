using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public sealed record TemplateChoice(string Key, string Name)
{
    public bool IsFile => Path.IsPathFullyQualified(Key);
    public override string ToString() => Name;
}

public partial class MainViewModel
{
    private const string MetricTemplate = "technical-mm";
    private const string InchTemplate = "technical-in";

    public IReadOnlyList<TemplateChoice> DrawingTemplates =>
    [
        new("", "Blank drawing"),
        new(MetricTemplate, "Technical · millimeters"),
        new(InchTemplate, "Technical · inches"),
        .. UserSettings.DrawingTemplates.Select(path => new TemplateChoice(path, Path.GetFileNameWithoutExtension(path)))
    ];

    public TemplateChoice DefaultTemplate => DrawingTemplates.FirstOrDefault(t => t.Key == UserSettings.DefaultDrawingTemplate)
        ?? DrawingTemplates[0];

    public async Task<DrawingTemplate?> ReadTemplateAsync(TemplateChoice choice)
    {
        if (choice.Key == "") return null;
        if (choice.IsFile) return await _store.LoadTemplateAsync(choice.Key);
        var inches = choice.Key == InchTemplate;
        var drawing = ProjectStore.NewStandaloneDrawing(NewLettering);
        drawing.Units = inches ? DrawingUnits.Inches : DrawingUnits.Millimeters;
        drawing.DimensionStyle = DimensionStyle.Technical with { LabelHeightMm = NewLettering.LabelHeightMm };
        var outline = drawing.Layers[0];
        outline.Name = "Outline";
        outline.LineWeightMm = .5;
        drawing.Layers.AddRange([
            new() { Name = "Hidden", LineType = CadLineType.Dashed },
            new() { Name = "Centerlines", LineType = CadLineType.Center, LineWeightMm = .18 },
            new() { Name = "Dimensions", LineWeightMm = .18 },
            new() { Name = "Construction", IsPrintable = false, LineWeightMm = .13 }
        ]);
        return DrawingTemplate.Capture(drawing, new() { GridSpacing = inches ? .25 : 5 },
            "Technical dimensions and separate layers for outlines, hidden edges, centerlines, dimensions and nonprinting construction geometry.");
    }

    public async Task SaveDrawingTemplateAsync(string path, string description, bool overwrite = false)
    {
        if (ActiveDrawing == null || SelectedLayout == null) throw new InvalidOperationException("Open a drawing first.");
        var template = DrawingTemplate.Capture(ActiveDrawing, SelectedLayout, description);
        var fullPath = Path.GetFullPath(path);
        await _store.SaveTemplateAsync(fullPath, template, overwrite);
        StatusText = $"Saved template · {fullPath}";
        try { RememberTemplate(fullPath); }
        catch (Exception ex) { StatusText += $" · Could not update the template library: {ex.Message}"; }
    }

    public TemplateChoice RememberTemplate(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (!fullPath.EndsWith(ProjectStore.TemplateExtension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Choose a {ProjectStore.TemplateExtension} file.");
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var known = DrawingTemplates.FirstOrDefault(t => string.Equals(t.Key, fullPath, comparison));
        if (known != null) return known;
        SaveLibrary([.. UserSettings.DrawingTemplates, fullPath], UserSettings.DefaultDrawingTemplate);
        return new(fullPath, Path.GetFileNameWithoutExtension(fullPath));
    }

    public void ForgetTemplate(TemplateChoice choice)
    {
        if (!choice.IsFile) return;
        SaveLibrary([.. UserSettings.DrawingTemplates.Where(p => p != choice.Key)],
            DefaultTemplate == choice ? "" : UserSettings.DefaultDrawingTemplate);
    }

    public void SetDefaultTemplate(TemplateChoice choice) => SaveLibrary(UserSettings.DrawingTemplates, choice.Key);

    private void SaveLibrary(List<string> paths, string defaultKey)
    {
        var old = (UserSettings.DrawingTemplates, UserSettings.DefaultDrawingTemplate);
        try
        {
            UserSettings.DrawingTemplates = paths;
            UserSettings.DefaultDrawingTemplate = defaultKey;
            SaveUserSettings();
        }
        catch
        {
            (UserSettings.DrawingTemplates, UserSettings.DefaultDrawingTemplate) = old;
            throw;
        }
    }

    public void CreateFromTemplate(DrawingTemplate template, string? projectDrawingName = null)
    {
        if (projectDrawingName != null)
        {
            var workspace = SelectedProjectTab?.Workspace ?? throw new InvalidOperationException("Select a project first.");
            ShowNewProjectDrawing(workspace, workspace.AddFromTemplate(projectDrawingName, template), "Added");
            return;
        }
        AddTemporaryTab(template.Instantiate());
        MarkActiveWorkDirty();
        StatusText = $"Created {ActiveDrawing!.Name} from template · Save to choose a file";
    }
}
