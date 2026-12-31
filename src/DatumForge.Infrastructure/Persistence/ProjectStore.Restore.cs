using System.Text.Json;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

public sealed partial class ProjectStore
{
    public static DocumentSnapshot Clone(DocumentSnapshot snapshot) =>
        JsonSerializer.Deserialize<DocumentSnapshot>(JsonSerializer.SerializeToUtf8Bytes(snapshot))!;

    public static DrawingDocument DetachedCopy(DrawingDocument source)
    {
        var copy = Clone(new(null, [source])).Drawings.Single();
        copy.Id = Guid.NewGuid();
        if (copy.ModelLayout is { } layout) layout.ActiveDrawingId = copy.Id;
        copy.Sheets = PaperSheet.Remap(copy.Sheets, new Dictionary<Guid, Guid> { [source.Id] = copy.Id });
        copy.ProjectId = null;
        copy.Revision = 0;
        return copy;
    }

    public async Task<ProjectWorkspace> RecoverProjectAsync(RecoveryCopy copy)
    {
        var current = await LoadProjectAsync(copy.SourcePath);
        var project = copy.Snapshot.Project!;
        if (current.Project.Id != project.Id || current.Project.Revision != project.Revision ||
            current.Project.UpdatedAtUtc != project.UpdatedAtUtc)
            throw new InvalidDataException("The saved project changed. Save a copy instead.");

        var recovered = new ProjectWorkspace(copy.SourcePath, project, copy.Snapshot.Drawings.ToDictionary(d => d.Id));
        foreach (var reference in project.Drawings)
        {
            var id = reference.DrawingId;
            var saved = current.Project.Drawings.SingleOrDefault(r => r.DrawingId == id);
            var path = ResolveInsideRoot(current.RootDirectory, reference.RelativePath);
            if (saved is null && recovered.Drawings.TryGetValue(id, out var added) &&
                added.Revision == 0 && !Path.Exists(path) &&
                Path.GetDirectoryName(path) == Path.Combine(current.RootDirectory, "drawings") &&
                Path.GetExtension(path) == DrawingExtension)
            {
                recovered.NewDrawingIds.Add(id);
                continue;
            }

            if (saved?.RelativePath != reference.RelativePath ||
                current.Drawings.ContainsKey(id) != recovered.Drawings.ContainsKey(id) ||
                current.Drawings.TryGetValue(id, out var disk) && !SameRevision(disk, recovered.Drawings[id]))
                throw new InvalidDataException("A saved project drawing changed. Save a copy instead.");
        }
        return recovered;
    }

    public static bool SameRevision(DrawingDocument disk, DrawingDocument snapshot) =>
        disk.Id == snapshot.Id && disk.Revision == snapshot.Revision && disk.UpdatedAtUtc == snapshot.UpdatedAtUtc;

    public async Task CheckRestoredDrawingAsync(string path, DrawingDocument drawing, CancellationToken token = default)
    {
        if (!File.Exists(path) || !SameRevision(await LoadDrawingAsync(path, token), drawing))
            throw new InvalidDataException("The saved drawing changed. Keep your work with a checkpoint in Version History.");
    }

    private async Task CheckRestoredProjectAsync(ProjectWorkspace workspace, CancellationToken token)
    {
        var saved = await ReadAsync<ProjectDocument>(workspace.ProjectFilePath, token);
        var restored = workspace.Project;
        if (saved.Id != restored.Id || saved.Revision != restored.Revision || saved.UpdatedAtUtc != restored.UpdatedAtUtc)
            throw new InvalidDataException("The saved project changed. Keep your work with a checkpoint in Version History.");
        // Check every existing member before writing the first one.
        foreach (var reference in restored.Drawings)
        {
            if (workspace.NewDrawingIds.Contains(reference.DrawingId) ||
                !workspace.Drawings.TryGetValue(reference.DrawingId, out var drawing)) continue;
            if (!saved.Drawings.Any(r => r.DrawingId == drawing.Id && r.RelativePath == reference.RelativePath))
                throw new InvalidDataException("The saved drawing path changed. Create a checkpoint in Version History.");
            await CheckRestoredDrawingAsync(ResolveInsideRoot(workspace.RootDirectory, reference.RelativePath), drawing, token);
        }
    }

    public async Task<ProjectWorkspace> SaveProjectCopyAsync(DocumentSnapshot source, string destination)
    {
        var snapshot = Clone(source);
        snapshot.Validate();
        var project = snapshot.Project!;
        if (project.Drawings.Count != snapshot.Drawings.Count)
            throw new InvalidDataException("Some referenced drawings are missing.");
        var name = Path.GetFileNameWithoutExtension(destination);
        if (ProjectNameError(name) is { } error) throw new ArgumentException(error);
        var parent = Path.GetDirectoryName(Path.GetFullPath(destination))!;
        var folder = Path.Combine(parent, name);
        if (Path.Exists(folder) || Path.Exists(destination))
            throw new IOException("Choose a new name. The copy needs its own project folder.");
        var staging = Path.Combine(parent, $".datumforge-{Guid.NewGuid():N}");
        project.Id = Guid.NewGuid();
        project.Name = name;
        project.Revision = 0;
        var manifest = name + ProjectExtension;
        var drawings = new Dictionary<Guid, DrawingDocument>();
        var ids = new Dictionary<Guid, Guid>();
        foreach (var drawing in snapshot.Drawings)
        {
            var reference = project.Drawings.Single(r => r.DrawingId == drawing.Id);
            drawing.ProjectId = project.Id;
            drawing.Id = Guid.NewGuid();
            ids.Add(reference.DrawingId, drawing.Id);
            drawing.Revision = 0;
            foreach (var layout in project.Layouts.Where(l => l.ActiveDrawingId == reference.DrawingId))
                layout.ActiveDrawingId = drawing.Id;
            reference.DrawingId = drawing.Id;
            reference.RelativePath = $"drawings/{drawing.Id:N}{DrawingExtension}";
            drawings.Add(drawing.Id, drawing);
        }

        project.Sheets = PaperSheet.Remap(project.Sheets, ids);
        foreach (var drawing in drawings.Values) drawing.Sheets = PaperSheet.Remap(drawing.Sheets, ids);
        var workspace = new ProjectWorkspace(Path.Combine(staging, manifest), project, drawings);
        Directory.CreateDirectory(staging);
        try
        {
            await SaveAsync(workspace);
            Directory.Move(staging, folder);
        }
        catch
        {
            Directory.Delete(staging, recursive: true);
            throw;
        }
        return new ProjectWorkspace(Path.Combine(folder, manifest), project, drawings);
    }
}
