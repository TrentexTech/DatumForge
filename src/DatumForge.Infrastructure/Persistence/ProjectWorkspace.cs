using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

public sealed class ProjectWorkspace(string projectFilePath, ProjectDocument project, Dictionary<Guid, DrawingDocument> drawings)
{
    public string ProjectFilePath { get; } = Path.GetFullPath(projectFilePath);
    public string RootDirectory => Path.GetDirectoryName(ProjectFilePath)!;
    public ProjectDocument Project { get; } = project;
    public IReadOnlyDictionary<Guid, DrawingDocument> Drawings => drawings;
    internal HashSet<Guid> NewDrawingIds { get; } = [];
    public bool RequiresExplicitSave { get; set; }
    public bool IsSaving { get; internal set; }

    public void ReplaceDrawing(DrawingDocument drawing)
    {
        if (!drawings.ContainsKey(drawing.Id) || drawing.ProjectId != Project.Id)
            throw new InvalidDataException("This revision belongs to another drawing.");
        drawings[drawing.Id] = drawing;
    }

    public ProjectWorkspace StageVersion(DocumentSnapshot version)
    {
        var project = version.Project!;
        if (project.Id != Project.Id) throw new InvalidDataException("This revision belongs to another project.");
        project.Revision = Project.Revision;
        project.UpdatedAtUtc = Project.UpdatedAtUtc;
        var staged = new ProjectWorkspace(ProjectFilePath, project, version.Drawings.ToDictionary(d => d.Id))
        {
            RequiresExplicitSave = true
        };
        foreach (var reference in project.Drawings)
        {
            var drawing = staged.Drawings[reference.DrawingId];
            // History can be shared or moved. Never take a write destination from an archive.
            if (drawings.TryGetValue(drawing.Id, out var current))
            {
                drawing.Revision = current.Revision;
                drawing.UpdatedAtUtc = current.UpdatedAtUtc;
                reference.RelativePath = Project.Drawings.Single(r => r.DrawingId == drawing.Id).RelativePath;
                if (NewDrawingIds.Contains(drawing.Id)) staged.NewDrawingIds.Add(drawing.Id);
            }
            else
            {
                drawing.Revision = 0;
                reference.RelativePath = $"drawings/{Guid.NewGuid():N}{ProjectStore.DrawingExtension}";
                staged.NewDrawingIds.Add(drawing.Id);
            }
        }
        return staged;
    }

    public string NextDrawingName()
    {
        var number = Project.Drawings.Count + 1;
        while (NameTaken($"Drawing {number}")) number++;
        return $"Drawing {number}";
    }

    private bool NameTaken(string name) => Project.Drawings.Any(reference =>
        string.Equals(reference.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));

    public string? DrawingNameError(string? value)
    {
        if (IsSaving) return "Wait for the project to finish saving.";
        var name = value?.Trim() ?? "";
        if (ProjectStore.DrawingNameError(name) is { } error) return error;
        return NameTaken(name) ? "This project already has a drawing with that name." : null;
    }

    public DrawingDocument AddDrawing(string name, DrawingLettering? lettering = null)
    {
        if (DrawingNameError(name) is { } error) throw new ArgumentException(error, nameof(name));
        return RegisterDrawing(new DrawingDocument
        {
            Name = name.Trim(),
            Units = Project.Settings.DefaultUnits,
            LetteringFont = lettering?.Family ?? FontFamilyName.DrawingDefault,
            DimensionStyle = lettering?.Style ?? DimensionStyle.Classic,
            Layers = [new DrawingLayer()]
        });
    }

    public DrawingDocument ImportDrawing(DrawingDocument source, IEnumerable<string>? reservedNames = null)
    {
        ValidateImport(source);
        var taken = Project.Drawings.Select(reference => reference.Name.Trim())
            .Concat(reservedNames ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stem = source.Name?.Trim() ?? "";
        var name = stem;
        for (var suffix = 2; taken.Contains(name); suffix++) name = $"{stem} ({suffix})";
        if (DrawingNameError(name) is { } error) throw new InvalidDataException(error);

        // Layer and entity IDs are local to the drawing. Keep their relationships intact.
        return RegisterDrawing(new DrawingDocument
        {
            Name = name,
            Units = source.Units,
            LetteringFont = source.LetteringFont,
            DimensionStyle = source.DimensionStyle,
            Layers = source.Layers.ConvertAll(layer => layer.Clone()),
            ActiveLayerId = source.ActiveLayerId,
            Entities = source.Entities.ConvertAll(entity => entity.Clone())
        });
    }

    private static void ValidateImport(DrawingDocument source)
    {
        if (source.ProjectId is not null)
            throw new InvalidDataException("This drawing already belongs to a project. Choose a standalone drawing.");
        if (source.Layers is not { Count: > 0 } || source.Entities is null)
            throw new InvalidDataException("The drawing is missing its layers or entities.");

        var layerIds = new HashSet<Guid>();
        if (source.Layers.Any(layer => layer is null || !layerIds.Add(layer.Id)))
            throw new InvalidDataException("The drawing contains missing or duplicate layers.");
        var entityIds = new HashSet<Guid>(source.Entities.Count);
        if (source.Entities.Any(entity => entity?.Points is null || !layerIds.Contains(entity.LayerId) || !entityIds.Add(entity.Id)))
            throw new InvalidDataException("The drawing contains invalid entities or layer references.");
    }

    private DrawingDocument RegisterDrawing(DrawingDocument drawing)
    {
        drawing.ProjectId = Project.Id;
        Project.Drawings.Add(new DrawingReference { DrawingId = drawing.Id, Name = drawing.Name, RelativePath = AvailablePath(drawing) });
        Project.Layouts.Add(Project.Settings.CreateModelLayout(drawing.Id));
        drawings.Add(drawing.Id, drawing);
        NewDrawingIds.Add(drawing.Id);
        return drawing;
    }

    private string AvailablePath(DrawingDocument drawing)
    {
        // Keep the display name intact even when it cannot be a portable file name.
        var stem = drawing.Name;
        if (System.Text.Encoding.UTF8.GetByteCount(stem) > 190 || ProjectStore.IsDeviceName(stem))
            stem = $"Drawing-{drawing.Id:N}";

        var reserved = Project.Drawings.Select(reference => reference.RelativePath.Replace('\\', '/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var suffix = 1; ; suffix++)
        {
            var fileName = suffix == 1 ? stem : $"{stem} ({suffix})";
            var path = $"drawings/{fileName}{ProjectStore.DrawingExtension}";
            if (!reserved.Contains(path) && !Path.Exists(Path.Combine(RootDirectory, path))) return path;
        }
    }
}
