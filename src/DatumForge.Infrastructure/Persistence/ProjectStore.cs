using System.Text.Json;
using System.Text.Json.Serialization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

public sealed partial class ProjectStore
{
    public const string ProjectExtension = ".dfproj";
    public const string DrawingExtension = ".dfdraw";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public Task<ProjectWorkspace> CreateAsync(string directory, string name, CancellationToken cancellationToken = default,
        DrawingLettering? lettering = null)
        => CreateCoreAsync(directory, name, "Drawing 1", new ProjectSettings(), lettering, cancellationToken);

    public static string? ProjectNameError(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Enter a project name.";
        if (name.EndsWith('.')) return "Choose a name that does not end in a period.";
        if (DrawingNameError(name) is { } error) return error;
        if (IsDeviceName(name)) return "Choose a different project name. This name is reserved.";
        if (System.Text.Encoding.UTF8.GetByteCount(name + ProjectExtension) > 255) return "Choose a shorter project name.";
        return null;
    }

    public async Task<ProjectWorkspace> CreateInNewFolderAsync(string parent, string name, string firstDrawingName,
        ProjectSettings settings, CancellationToken cancellationToken = default, DrawingLettering? lettering = null)
    {
        name = name.Trim();
        if (ProjectNameError(name) is { } error) throw new ArgumentException(error, nameof(name));
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Choose an existing parent folder.");
        parent = Path.GetFullPath(parent);
        var destination = Path.Combine(parent, name);
        if (Path.Exists(destination)) throw new IOException("This name is already in use. Choose another project name or parent folder.");
        cancellationToken.ThrowIfCancellationRequested();

        // Publish the manifest and drawing together, without merging into a competing project.
        var staging = Path.Combine(parent, $".datumforge-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var workspace = await CreateCoreAsync(destination, name, firstDrawingName, settings, lettering, cancellationToken, staging);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
            return workspace;
        }
        catch
        {
            Directory.Delete(staging, recursive: true);
            throw;
        }
    }

    private static async Task<ProjectWorkspace> CreateCoreAsync(string directory, string name, string firstDrawingName,
        ProjectSettings settings, DrawingLettering? lettering, CancellationToken cancellationToken, string? staging = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!double.IsFinite(settings.DefaultGridSpacing) || settings.DefaultGridSpacing <= 0)
            throw new ArgumentException("Enter a spacing greater than zero.", nameof(settings));

        var project = new ProjectDocument { Name = name, Settings = settings };
        var projectPath = Path.Combine(directory, $"{SafeFileName(name)}{ProjectExtension}");
        if (Path.Exists(projectPath)) throw new IOException("A project file already exists at this location.");
        var workspace = new ProjectWorkspace(projectPath, project, []);
        var drawing = workspace.AddDrawing(firstDrawingName, lettering);
        var root = staging ?? directory;
        await SaveDrawingCoreAsync(root, workspace, drawing, false, cancellationToken);
        await SaveProjectCoreAsync(Path.Combine(root, Path.GetFileName(projectPath)), project, false, cancellationToken, overwrite: false);
        return workspace;
    }

    public async Task<ProjectWorkspace> LoadProjectAsync(string projectFilePath, CancellationToken cancellationToken = default)
    {
        var project = await ReadAsync<ProjectDocument>(projectFilePath, cancellationToken);
        ValidateVersion(project.FormatVersion, ProjectDocument.CurrentFormatVersion, "project");
        foreach (var layout in project.Layouts) layout.NormalizeViewportModules();
        var root = Path.GetDirectoryName(Path.GetFullPath(projectFilePath))!;
        var drawings = new Dictionary<Guid, DrawingDocument>();
        foreach (var reference in project.Drawings)
        {
            var drawingPath = ResolveInsideRoot(root, reference.RelativePath);
            if (!File.Exists(drawingPath)) continue;
            var drawing = await LoadDrawingAsync(drawingPath, cancellationToken);
            drawings[drawing.Id] = drawing;
        }

        // Older projects can have unassigned layouts or drawings without a layout.
        foreach (var layout in project.Layouts)
            layout.ActiveDrawingId ??= project.Drawings.FirstOrDefault()?.DrawingId;
        foreach (var id in drawings.Keys)
            if (!project.Layouts.Any(layout => layout.ActiveDrawingId == id))
                project.Layouts.Add(project.Settings.CreateModelLayout(id));

        return new ProjectWorkspace(projectFilePath, project, drawings);
    }

    public async Task<DrawingDocument> LoadDrawingAsync(string drawingFilePath, CancellationToken cancellationToken = default)
    {
        var drawing = await ReadAsync<DrawingDocument>(drawingFilePath, cancellationToken);
        ValidateVersion(drawing.FormatVersion, DrawingDocument.ExtendedPrecisionFormatVersion, "drawing");
        ValidateHatches(drawing);
        return drawing;
    }

    internal static void ValidateHatches(DrawingDocument drawing)
    {
        foreach (var entity in drawing.Entities)
        {
            if (entity.Kind != EntityKind.Hatch && entity.Hatch == null) continue;
            if (entity.Points == null || HatchGeometry.Problem(entity) != null)
                throw new InvalidDataException("Invalid hatch definition or boundary in drawing.");
        }
    }
    public async Task SaveAsync(ProjectWorkspace workspace, CancellationToken cancellationToken = default)
    {
        if (workspace.IsSaving) throw new InvalidOperationException("The project is already being saved.");
        workspace.IsSaving = true;
        try
        {
            var root = workspace.RootDirectory;
            foreach (var reference in workspace.Project.Drawings)
                if (workspace.NewDrawingIds.Contains(reference.DrawingId) && Path.Exists(ResolveInsideRoot(root, reference.RelativePath)))
                    throw new IOException($"A file already exists at {reference.RelativePath}. Move it before saving again.");
            foreach (var drawing in workspace.Drawings.Values)
                await SaveDrawingCoreAsync(root, workspace, drawing, workspace.Project.Settings.CreateHistoryOnSave, cancellationToken);
            await SaveProjectCoreAsync(workspace.ProjectFilePath, workspace.Project, workspace.Project.Settings.CreateHistoryOnSave, cancellationToken);
            TrimHistory(root, workspace.Project.Settings.HistoryLimit);
        }
        finally { workspace.IsSaving = false; }
    }

    public static string? DrawingNameError(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..") return "Enter a drawing name.";
        if (name.Any(char.IsControl) || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0)
            return "Choose a name without file path characters.";
        return null;
    }

    internal static bool IsDeviceName(string name)
    {
        var device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return device is "CON" or "AUX" or "PRN" or "NUL" ||
            device is ['C', 'O', 'M', >= '1' and <= '9'] or ['L', 'P', 'T', >= '1' and <= '9'];
    }

    public static string? StandaloneNameError(string name)
    {
        if (DrawingNameError(name) is { } error) return error;
        return IsDeviceName(name) ? "Choose a different file name." : null;
    }

    public async Task<DrawingDocument> CreateStandaloneDrawingAsync(string path, CancellationToken cancellationToken = default,
        DrawingLettering? lettering = null)
    {
        var drawing = NewStandaloneDrawing(lettering);
        await SaveNewDrawingAsync(path, drawing, cancellationToken);
        return drawing;
    }

    public static DrawingDocument NewStandaloneDrawing(DrawingLettering? lettering = null)
    {
        var layer = new DrawingLayer();
        return new DrawingDocument
        {
            Name = "",
            LetteringFont = lettering?.Family ?? FontFamilyName.DrawingDefault,
            DimensionStyle = lettering?.Style ?? DimensionStyle.Classic,
            Layers = [layer],
            ActiveLayerId = layer.Id
        };
    }

    public async Task SaveNewDrawingAsync(string path, DrawingDocument drawing, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(Path.GetExtension(path), DrawingExtension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Choose a {DrawingExtension} file.", nameof(path));
        var name = Path.GetFileNameWithoutExtension(path);
        if (StandaloneNameError(name) is { } error) throw new ArgumentException(error, nameof(path));

        if (drawing.ProjectId is not null) throw new InvalidOperationException("Expected a standalone drawing.");
        var snapshot = new DrawingDocument
        {
            Id = drawing.Id,
            Name = name,
            Units = drawing.Units,
            LetteringFont = drawing.LetteringFont,
            DimensionStyle = drawing.DimensionStyle,
            Layers = drawing.Layers,
            ActiveLayerId = drawing.ActiveLayerId,
            Entities = drawing.Entities,
            Revision = 1
        };
        await WriteAtomicAsync(Path.GetFullPath(path), snapshot, cancellationToken, overwrite: false);
        drawing.Name = snapshot.Name;
        drawing.FormatVersion = snapshot.FormatVersion;
        drawing.Revision = snapshot.Revision;
        drawing.UpdatedAtUtc = snapshot.UpdatedAtUtc;
    }

    public async Task SaveDrawingAsync(string drawingFilePath, DrawingDocument drawing, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(drawingFilePath);
        ArgumentNullException.ThrowIfNull(drawing);
        NormalizeDrawingGeometry(drawing);
        drawing.FormatVersion = DrawingDocument.CurrentFormatVersion;
        drawing.Revision++;
        drawing.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await WriteAtomicAsync(Path.GetFullPath(drawingFilePath), drawing, cancellationToken);
    }

    public async Task<IReadOnlyList<HistoryEntry>> ReadHistoryAsync(string projectFilePath, CancellationToken cancellationToken = default)
    {
        var root = Path.GetDirectoryName(Path.GetFullPath(projectFilePath))!;
        var indexPath = Path.Combine(root, ".datumforge", "history", "index.json");
        return File.Exists(indexPath) ? await ReadAsync<List<HistoryEntry>>(indexPath, cancellationToken) : [];
    }

    private static async Task SaveProjectCoreAsync(string path, ProjectDocument project, bool createHistory, CancellationToken cancellationToken, bool overwrite = true)
    {
        var root = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (createHistory && File.Exists(path)) await SnapshotAsync(root, "project", project.Id, project.Revision, path, cancellationToken);
        project.Revision++;
        project.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await WriteAtomicAsync(path, project, cancellationToken, overwrite);
    }

    private static async Task SaveDrawingCoreAsync(string root, ProjectWorkspace workspace, DrawingDocument drawing, bool createHistory, CancellationToken cancellationToken)
    {
        var reference = workspace.Project.Drawings.Single(x => x.DrawingId == drawing.Id);
        var path = ResolveInsideRoot(root, reference.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var isNew = workspace.NewDrawingIds.Contains(drawing.Id);
        if (!isNew && createHistory && File.Exists(path)) await SnapshotAsync(root, "drawing", drawing.Id, drawing.Revision, path, cancellationToken);
        NormalizeDrawingGeometry(drawing);
        drawing.FormatVersion = DrawingDocument.CurrentFormatVersion;
        drawing.Revision++;
        drawing.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await WriteAtomicAsync(path, drawing, cancellationToken, overwrite: !isNew);
        workspace.NewDrawingIds.Remove(drawing.Id);
    }

    private static void NormalizeDrawingGeometry(DrawingDocument drawing)
    {
        foreach (var entity in drawing.Entities)
        {
            RectangleGeometry.Normalize(entity);
            TextGeometry.Normalize(entity);
        }
    }

    private static async Task SnapshotAsync(string root, string scope, Guid id, int revision, string sourcePath, CancellationToken cancellationToken)
    {
        var historyRoot = Path.Combine(root, ".datumforge", "history");
        var scopeDirectory = Path.Combine(historyRoot, scope);
        Directory.CreateDirectory(scopeDirectory);
        var fileName = $"{id:N}.r{revision:D6}.{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}.json";
        var destination = Path.Combine(scopeDirectory, fileName);
        File.Copy(sourcePath, destination, false);
        var indexPath = Path.Combine(historyRoot, "index.json");
        var entries = File.Exists(indexPath) ? await ReadAsync<List<HistoryEntry>>(indexPath, cancellationToken) : [];
        entries.Add(new HistoryEntry(scope, id, revision, DateTimeOffset.UtcNow, Path.GetRelativePath(root, destination).Replace('\\', '/')));
        await WriteAtomicAsync(indexPath, entries, cancellationToken);
    }

    private static void TrimHistory(string root, int limit)
    {
        if (limit <= 0) return;
        var historyRoot = Path.Combine(root, ".datumforge", "history");
        foreach (var directory in new[] { Path.Combine(historyRoot, "project"), Path.Combine(historyRoot, "drawing") })
        {
            if (!Directory.Exists(directory)) continue;
            foreach (var group in Directory.EnumerateFiles(directory, "*.json").GroupBy(path => Path.GetFileName(path).Split('.')[0], StringComparer.OrdinalIgnoreCase))
                foreach (var oldFile in group.OrderByDescending(File.GetCreationTimeUtc).Skip(limit)) File.Delete(oldFile);
        }
    }

    private static async Task<T> ReadAsync<T>(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken)
               ?? throw new InvalidDataException($"'{path}' contains no valid DatumForge data.");
    }

    private static async Task WriteAtomicAsync<T>(string path, T value, CancellationToken cancellationToken, bool overwrite = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporaryPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            {
                await JsonSerializer.SerializeAsync(stream, value, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }
            File.Move(temporaryPath, path, overwrite);
        }
        finally { File.Delete(temporaryPath); }
    }

    private static string ResolveInsideRoot(string root, string relativePath)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!fullPath.StartsWith(fullRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException($"Path '{relativePath}' escapes the project directory.");
        return fullPath;
    }

    private static void ValidateVersion(int actual, int supported, string kind)
    {
        if (actual > supported) throw new InvalidDataException($"This {kind} uses format version {actual}; this build supports up to {supported}.");
    }

    public static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var result = new string(value.Trim().Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(result) ? "Untitled" : result;
    }
}
