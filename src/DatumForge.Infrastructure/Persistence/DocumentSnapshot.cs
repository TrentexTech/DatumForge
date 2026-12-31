using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

// A project snapshot always travels with its drawing contents, never live file references.
public sealed record DocumentSnapshot(ProjectDocument? Project, List<DrawingDocument> Drawings)
{
    public string Name => Project?.Name ?? Drawings.Single().Name;

    public static DocumentSnapshot Capture(ProjectWorkspace workspace) =>
        new(workspace.Project, [.. workspace.Drawings.Values]);

    public void Validate()
    {
        if (Drawings is null || Drawings.Count == 0 || Drawings.Any(d => d is null) ||
            Drawings.Select(d => d.Id).Distinct().Count() != Drawings.Count)
            throw new InvalidDataException("Missing or duplicate drawings.");
        foreach (var drawing in Drawings)
        {
            PaperSheet.ValidateAll(drawing.Sheets);
            ProjectStore.ValidateModelLayout(drawing);
            if (drawing.FormatVersion > DrawingDocument.ModelLayoutFormatVersion ||
                drawing.Layers is not { Count: > 0 } || drawing.Layers.Any(layer => layer is null) ||
                drawing.Entities is null || drawing.Entities.Any(entity => entity?.Points is null))
                throw new InvalidDataException("Invalid drawing snapshot.");
            ProjectStore.ValidateHatches(drawing);
        }
        if (Project is null)
        {
            if (Drawings.Count != 1) throw new InvalidDataException("Expected one drawing.");
            return;
        }

        PaperSheet.ValidateAll(Project.Sheets);
        if (Project.FormatVersion > ProjectDocument.SheetFormatVersion || Project.Settings is null ||
            Project.Layouts is null || Project.Layouts.Any(layout => layout is null) ||
            Project.Drawings is null || Project.Drawings.Any(r => r is null) ||
            Project.Drawings.Select(r => r.DrawingId).Distinct().Count() != Project.Drawings.Count ||
            Drawings.Any(d => d.ProjectId != Project.Id || !Project.Drawings.Any(r => r.DrawingId == d.Id)))
            throw new InvalidDataException("Invalid project snapshot.");
        foreach (var layout in Project.Layouts) layout.NormalizeViewportModules();
    }
}

public sealed record RecoveryCopy(Guid Key, string SourcePath, DateTimeOffset SavedAtUtc, DocumentSnapshot Snapshot);
