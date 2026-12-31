using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

public sealed record DrawingTemplate(int FormatVersion, string Description, DrawingDocument Drawing)
{
    public const int CurrentFormatVersion = 1;

    public static DrawingTemplate Capture(DrawingDocument source, LayoutDefinition layout, string description)
    {
        var model = CopyModel(source, "");
        model.ModelLayout = layout.CopyForModel(model.Id);
        var template = new DrawingTemplate(CurrentFormatVersion, description.Trim(), model);
        template.Validate();
        return template;
    }

    public DrawingDocument Instantiate(string name = "")
    {
        Validate();
        var copy = CopyModel(Drawing, name);
        copy.ModelLayout = Drawing.ModelLayout!.CopyForModel(copy.Id);
        return copy;
    }

    // Entity and layer IDs are drawing-local. Keep them to preserve views, hatches and attachments.
    internal static DrawingDocument CopyModel(DrawingDocument source, string name) => new()
    {
        Name = name,
        Units = source.Units,
        LetteringFont = source.LetteringFont,
        DimensionStyle = source.DimensionStyle,
        Layers = source.Layers.ConvertAll(layer => layer.Clone()),
        ActiveLayerId = source.ActiveLayerId,
        Entities = source.Entities.ConvertAll(entity => entity.Clone())
    };

    internal void Validate()
    {
        if (FormatVersion != CurrentFormatVersion)
            throw new InvalidDataException($"Unsupported drawing template version {FormatVersion}.");
        if (Description == null || Drawing?.ModelLayout == null || Drawing.Sheets is not { Count: 0 } ||
            Drawing.FormatVersion > DrawingDocument.ModelLayoutFormatVersion || !Enum.IsDefined(Drawing.Units))
            throw new InvalidDataException("Invalid drawing template content or model layout.");
        ProjectWorkspace.ValidateImport(Drawing);
        ProjectStore.ValidateModelLayout(Drawing);
        ProjectStore.ValidateHatches(Drawing);
        if (Drawing.ActiveLayerId is { } active && !Drawing.Layers.Any(l => l.Id == active) ||
            Drawing.Layers.Any(l => l.Id == Guid.Empty || string.IsNullOrWhiteSpace(l.Name) ||
                string.IsNullOrWhiteSpace(l.Color) || !Enum.IsDefined(l.LineType) ||
                l.Opacity is < 0 or > 1 || l.LineWeightMm < 0))
            throw new InvalidDataException("Invalid template layer or active layer.");
        foreach (var entity in Drawing.Entities)
        {
            if (entity.Id == Guid.Empty || entity.Attachment is { First: null })
                throw new InvalidDataException("Invalid template entity or attachment.");
            if (EntityGeometry.ValidationProblem(entity) is { } problem)
                throw new InvalidDataException($"Invalid template geometry: {problem}.");
        }
    }
}

public sealed partial class ProjectStore
{
    public const string TemplateExtension = ".dftemplate";

    private static bool IsTemplatePath(string path) =>
        string.Equals(Path.GetExtension(path), TemplateExtension, StringComparison.OrdinalIgnoreCase);

    internal static void ValidateModelLayout(DrawingDocument drawing)
    {
        if (drawing.ModelLayout is not { } layout) return;
        if (layout.ActiveDrawingId != drawing.Id || layout.Id == Guid.Empty ||
            !(layout.GridSpacing > 0) || !double.IsFinite(layout.GridSpacing) ||
            layout.PolarIncrementDegrees is <= 0 or > 180 || !Enum.IsDefined(layout.TrackingPlane) ||
            layout.ViewportModules?.Any(m => m == null || !Enum.IsDefined(m.Kind)) == true)
            throw new InvalidDataException("Invalid model layout or drafting settings.");
        layout.NormalizeViewportModules();
    }

    public async Task<DrawingTemplate> LoadTemplateAsync(string path, CancellationToken token = default)
    {
        if (!IsTemplatePath(path)) throw new InvalidDataException($"Choose a {TemplateExtension} file.");
        var template = await ReadAsync<DrawingTemplate>(path, token);
        template.Validate();
        return template;
    }

    public Task SaveTemplateAsync(string path, DrawingTemplate template, bool overwrite = false,
        CancellationToken token = default)
    {
        if (!IsTemplatePath(path)) throw new ArgumentException($"Choose a {TemplateExtension} file.", nameof(path));
        template.Validate();
        return WriteAtomicAsync(Path.GetFullPath(path), template, token, overwrite);
    }
}
