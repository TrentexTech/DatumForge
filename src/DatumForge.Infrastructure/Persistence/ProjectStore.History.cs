using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

public sealed record SavedVersion(HistoryEntry Entry, long Bytes);

public sealed partial class ProjectStore
{
    public int HistoryLimit { get; set; } = 100;
    public long HistoryByteLimit { get; set; } = 512L * 1024 * 1024;

    private sealed record ArchiveFile(string Scope, Guid Id, int Revision, string? Source, object? Value);

    private Task ArchiveDrawingAsync(string path, DrawingDocument drawing, CancellationToken token) =>
        ArchiveAsync(path, drawing.Id, HistoryLimit, [new("drawing", drawing.Id, drawing.Revision, path, null)], null, null, token);

    private async Task ArchiveProjectAsync(ProjectWorkspace workspace, CancellationToken token)
    {
        var path = workspace.ProjectFilePath;
        var project = await ReadAsync<ProjectDocument>(path, token);
        if (project.Id != workspace.Project.Id) throw new InvalidDataException("The saved project identity changed.");
        List<ArchiveFile> files = [new("project", project.Id, project.Revision, path, null)];
        foreach (var reference in project.Drawings)
        {
            var source = ResolveInsideRoot(workspace.RootDirectory, reference.RelativePath);
            if (File.Exists(source))
            {
                var drawing = workspace.Drawings.GetValueOrDefault(reference.DrawingId) ?? await LoadDrawingAsync(source, token);
                files.Add(new("drawing", drawing.Id, drawing.Revision, source, null));
            }
        }
        var limit = workspace.Project.Settings.HistoryLimit;
        if (limit > 0) limit = Math.Min(HistoryLimit, limit);
        await ArchiveAsync(path, project.Id, limit, files, null, null, token);
    }

    public Task CreateCheckpointAsync(string path, DocumentSnapshot snapshot, string name, string? description = null,
        CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var frozen = Clone(snapshot);
        frozen.Validate();
        var files = new List<ArchiveFile>();
        if (frozen.Project is { } project) files.Add(new("project", project.Id, project.Revision, null, project));
        foreach (var drawing in frozen.Drawings)
            files.Add(new("drawing", drawing.Id, drawing.Revision, null, drawing));
        return ArchiveAsync(path, files[0].Id, HistoryLimit, files, name.Trim(), description?.Trim(), token);
    }

    private static string RootOf(string path) => Path.GetDirectoryName(Path.GetFullPath(path))!;

    private async Task ArchiveAsync(string path, Guid owner, int limit, List<ArchiveFile> files, string? checkpoint,
        string? description, CancellationToken token)
    {
        var root = RootOf(path);
        var history = Path.Combine(root, ".datumforge", "history");
        Directory.CreateDirectory(history);
        CheckDirectories(root);
        using var lease = new FileStream(Path.Combine(history, "index.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        var entries = (await ReadHistoryAsync(path, token)).ToList();
        var batch = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var created = new List<string>();
        var obsolete = new List<string>();
        try
        {
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                var relative = $".datumforge/history/{file.Scope}/{file.Id:N}.r{file.Revision:D6}.{batch:N}.json";
                var destination = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if (file.Source != null) File.Copy(file.Source, destination, false);
                else await WriteAtomicAsync(destination, file.Value!, token, overwrite: false);
                created.Add(destination);
                entries.Add(new(file.Scope, file.Id, file.Revision, now, relative, batch, owner, checkpoint, description));
            }
            if (checkpoint == null)
                TrimVersions(root, entries, owner, limit, obsolete);
            await WriteAtomicAsync(Path.Combine(history, "index.json"), entries, token);
        }
        catch
        {
            foreach (var file in created) File.Delete(file);
            throw;
        }
        foreach (var file in obsolete) File.Delete(file);
    }

    // Only operate on our generated file names. Indexes can arrive with a shared project.
    private static void CheckDirectories(string root)
    {
        var folder = Path.Combine(root, ".datumforge");
        var history = Path.Combine(folder, "history");
        foreach (var path in new[] { folder, history, Path.Combine(history, "drawing"), Path.Combine(history, "project") })
            if (new DirectoryInfo(path).LinkTarget != null)
                throw new InvalidDataException("Linked history folders are unsupported.");
    }

    private static FileInfo? SnapshotFile(string root, HistoryEntry entry)
    {
        if (entry.Scope is not ("project" or "drawing") || entry.RelativePath is null) return null;
        var prefix = $".datumforge/history/{entry.Scope}/{entry.DocumentId:N}.r{entry.Revision:D6}.";
        if (!entry.RelativePath.StartsWith(prefix, StringComparison.Ordinal) ||
            !entry.RelativePath.EndsWith(".json", StringComparison.Ordinal) || entry.RelativePath.Length < prefix.Length + 5)
            return null;
        var suffix = entry.RelativePath[prefix.Length..^5];
        if (entry.BatchId is { } batch ? suffix != batch.ToString("N") : suffix.Length != 17 || !suffix.All(char.IsAsciiDigit))
            return null;
        var file = new FileInfo(Path.Combine(root, entry.RelativePath));
        return file.Exists && file.LinkTarget == null ? file : null;
    }

    private void TrimVersions(string root, List<HistoryEntry> entries, Guid owner, int limit, List<string> obsolete)
    {
        // Keep a project batch intact. Never evict a named checkpoint or a sibling document.
        long total = 0;
        var count = 0;
        var expired = new HashSet<HistoryEntry>();
        foreach (var group in entries.Where(e => (e.OwnerId ?? e.DocumentId) == owner)
                     .GroupBy(e => e.BatchId?.ToString() ?? e.RelativePath).OrderByDescending(g => g.First().CreatedAtUtc))
        {
            if (group.Any(e => e.Checkpoint != null)) continue;
            var files = group.Select(e => SnapshotFile(root, e)).OfType<FileInfo>().ToArray();
            total += files.Sum(f => f.Length);
            if (files.Length > 0 && (limit <= 0 || ++count <= limit) && total <= HistoryByteLimit) continue;
            expired.UnionWith(group);
            obsolete.AddRange(files.Select(f => f.FullName));
        }
        entries.RemoveAll(expired.Contains);
    }

    public async Task<IReadOnlyList<SavedVersion>> ListVersionsAsync(string path, Guid id, bool project)
    {
        var root = RootOf(path);
        CheckDirectories(root);
        var entries = await ReadHistoryAsync(path);
        var sizes = entries.ToLookup(e => e.BatchId);
        var versions = new List<SavedVersion>();
        foreach (var entry in entries.Where(e => e.DocumentId == id && e.Scope == (project ? "project" : "drawing")))
        {
            if (SnapshotFile(root, entry) is not { } file) continue;
            // Old manifests have no reliable link to their corresponding drawings.
            if (project && entry.BatchId == null) continue;
            var bytes = project ? sizes[entry.BatchId].Sum(e => SnapshotFile(root, e)?.Length ?? 0) : file.Length;
            versions.Add(new(entry, bytes));
        }
        return versions.OrderByDescending(v => v.Entry.CreatedAtUtc).ToArray();
    }

    public async Task<DocumentSnapshot> LoadVersionAsync(string path, SavedVersion version)
    {
        var root = RootOf(path);
        CheckDirectories(root);
        var entry = version.Entry;
        var file = SnapshotFile(root, entry) ?? throw new InvalidDataException("This revision is unavailable.");
        DocumentSnapshot result;
        if (entry.Scope == "drawing")
        {
            var drawing = await LoadDrawingAsync(file.FullName);
            if (drawing.Id != entry.DocumentId) throw new InvalidDataException("Drawing identity mismatch.");
            result = new(null, [drawing]);
        }
        else
        {
            var project = await ReadAsync<ProjectDocument>(file.FullName, default);
            if (project.Id != entry.DocumentId || entry.BatchId == null) throw new InvalidDataException("Project identity mismatch.");
            var drawings = new List<DrawingDocument>();
            foreach (var item in (await ReadHistoryAsync(path)).Where(e => e.BatchId == entry.BatchId && e.Scope == "drawing"))
            {
                var member = SnapshotFile(root, item) ?? throw new InvalidDataException("Missing drawing in project history.");
                drawings.Add(await LoadDrawingAsync(member.FullName));
            }
            if (project.Drawings.Count != drawings.Count) throw new InvalidDataException("Incomplete project revision. Browse individual drawings instead.");
            result = new(project, drawings);
        }
        result.Validate();
        return result;
    }
}
