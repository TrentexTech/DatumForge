using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class VersionHistoryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DatumForge.History.");
    private readonly ProjectStore _store = new();
    public void Dispose() => _root.Delete(true);

    [Fact]
    public async Task ProjectVersionsKeepMatchingManifestAndDrawingsAndProtectCheckpoints()
    {
        var workspace = await _store.CreateAsync(_root.FullName, "Workshop");
        var path = workspace.ProjectFilePath;
        var id = workspace.Project.Id;
        workspace.Project.Settings.HistoryLimit = 1;
        var original = Assert.Single(workspace.Drawings.Values);
        original.Layers.Add(new DrawingLayer { Name = "Edges" });
        workspace.AddDrawing("Pending");
        await _store.CreateCheckpointAsync(path, DocumentSnapshot.Capture(workspace), "Design A", "Two drawings");
        Assert.Single((await _store.LoadProjectAsync(path)).Drawings);
        await _store.SaveAsync(workspace);
        var first = await _store.ListVersionsAsync(path, id, true);
        Assert.Equal(2, first.Count);
        var revision = await _store.LoadVersionAsync(path, first[0]);
        Assert.Single(Assert.Single(revision.Drawings).Layers);
        Assert.Single(revision.Project!.Layouts);
        original.Layers.Clear();
        original.Layers.Add(new DrawingLayer());
        await _store.SaveAsync(workspace);
        Assert.False(File.Exists(Path.Combine(_root.FullName, first[0].Entry.RelativePath)));
        var remaining = await _store.ListVersionsAsync(path, id, true);
        Assert.Equal(2, remaining.Count);
        Assert.Equal(2, remaining[0].Entry.Revision);
        Assert.Equal("Design A", remaining[1].Entry.Checkpoint);
        Assert.Equal("Two drawings", remaining[1].Entry.Description);
        Assert.Equal(2, (await _store.LoadVersionAsync(path, remaining[1])).Drawings.Count);
        var drawings = await _store.ListVersionsAsync(path, original.Id, false);
        Assert.Equal(2, drawings.Count);
        Assert.Equal(2, (await _store.LoadVersionAsync(path, drawings[0])).Drawings.Single().Layers.Count);
        Assert.True(remaining[0].Bytes > drawings[0].Bytes);
        Assert.Equal(6, (await _store.ReadHistoryAsync(path)).Count);
    }

    [Fact]
    public async Task StandaloneHistoryRespectsSizeAndCountWithoutDeletingSiblingsOrNamedWork()
    {
        var path = Path.Combine(_root.FullName, "Part.dfdraw");
        var other = Path.Combine(_root.FullName, "Other.dfdraw");
        var part = await _store.CreateStandaloneDrawingAsync(path);
        var sibling = await _store.CreateStandaloneDrawingAsync(other);
        await _store.SaveDrawingAsync(other, sibling);
        await _store.CreateCheckpointAsync(path, new(null, [part]), "Approved");
        _store.HistoryLimit = 1;
        part.Layers.Add(new DrawingLayer());
        await _store.SaveDrawingAsync(path, part);
        await _store.SaveDrawingAsync(path, part);
        var versions = await _store.ListVersionsAsync(path, part.Id, false);
        Assert.Equal(2, versions.Count);
        Assert.Equal(2, versions[0].Entry.Revision);
        Assert.Single((await _store.LoadVersionAsync(path, versions[1])).Drawings.Single().Layers);
        _store.HistoryByteLimit = 1;
        await _store.SaveDrawingAsync(path, part);
        Assert.Equal("Approved", Assert.Single(await _store.ListVersionsAsync(path, part.Id, false)).Entry.Checkpoint);
        Assert.Single(await _store.ListVersionsAsync(other, sibling.Id, false));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_root.FullName, ".datumforge", "history", "drawing"), "*.json").Length);
    }

    [Fact]
    public async Task LegacyDrawingHistorySkipsMissingAndUntrustedPaths()
    {
        var path = Path.Combine(_root.FullName, "Legacy.dfdraw");
        var drawing = await _store.CreateStandaloneDrawingAsync(path);
        var folder = Directory.CreateDirectory(Path.Combine(_root.FullName, ".datumforge", "history", "drawing"));
        var relative = $".datumforge/history/drawing/{drawing.Id:N}.r000001.20260102030405000.json";
        File.Copy(path, Path.Combine(_root.FullName, relative));
        var entry = new HistoryEntry("drawing", drawing.Id, 1, DateTimeOffset.UtcNow, relative);
        var unsafeEntry = entry with { RelativePath = "Legacy.dfdraw" };
        var index = Path.Combine(folder.Parent!.FullName, "index.json");
        await File.WriteAllTextAsync(index, System.Text.Json.JsonSerializer.Serialize(new[] { entry, unsafeEntry },
            new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }));
        var saved = Assert.Single(await _store.ListVersionsAsync(path, drawing.Id, false));
        Assert.Equal(drawing.Id, (await _store.LoadVersionAsync(path, saved)).Drawings.Single().Id);
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.LoadVersionAsync(path, new(unsafeEntry, 0)));
        File.Delete(Path.Combine(_root.FullName, relative));
        Assert.Empty(await _store.ListVersionsAsync(path, drawing.Id, false));
        await _store.SaveDrawingAsync(path, drawing);
        Assert.True(File.Exists(path));
    }
}
