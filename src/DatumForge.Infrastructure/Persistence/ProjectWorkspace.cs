using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

public sealed class ProjectWorkspace(string projectFilePath, ProjectDocument project, Dictionary<Guid, DrawingDocument> drawings)
{
    public string ProjectFilePath { get; } = Path.GetFullPath(projectFilePath);
    public string RootDirectory => Path.GetDirectoryName(ProjectFilePath)!;
    public ProjectDocument Project { get; } = project;
    public IReadOnlyDictionary<Guid, DrawingDocument> Drawings => drawings;
    internal HashSet<Guid> NewDrawingIds { get; } = [];
    public bool IsSaving { get; internal set; }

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

    public DrawingDocument AddDrawing(string name)
    {
        if (DrawingNameError(name) is { } error) throw new ArgumentException(error, nameof(name));
        name = name.Trim();
        var drawing = new DrawingDocument
        {
            Name = name,
            ProjectId = Project.Id,
            Units = Project.Settings.DefaultUnits,
            Layers = [new DrawingLayer()]
        };
        Project.Drawings.Add(new DrawingReference { DrawingId = drawing.Id, Name = name, RelativePath = AvailablePath(drawing) });
        Project.Layouts.Add(new LayoutDefinition { ActiveDrawingId = drawing.Id });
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
