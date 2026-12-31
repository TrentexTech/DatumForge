using DatumForge.App.ViewModels;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class RecoveryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DatumForge.Recovery.");
    private readonly ProjectStore _store = new();
    private MainViewModel Open() => new(_store, new UserSettingsStore(_root.FullName));
    public void Dispose() => _root.Delete(true);

    [Fact]
    public async Task RecoverySettingsValidateBeforeApplyingAndPersist()
    {
        using var owner = Open();
        var editor = new SettingsViewModel(owner);
        Assert.False(editor.HasChanges);
        Assert.Equal("30", editor.RecoverySeconds);
        editor.RecoverySeconds = "0";
        Assert.False(await editor.SaveAsync());
        Assert.Equal(30, owner.UserSettings.Preferences.RecoverySeconds);
        editor.RecoverySeconds = "45";
        editor.HistoryCount = "2";
        editor.HistoryMiB = "invalid";
        Assert.True(editor.HasValidationMessage);
        editor.HistoryMiB = "128";
        Assert.True(await editor.SaveAsync());
        Assert.False(editor.HasChanges);
        Assert.Equal(2, _store.HistoryLimit);
        Assert.Equal(128 * 1024 * 1024, _store.HistoryByteLimit);
        using var reopened = Open();
        Assert.Equal(45, reopened.UserSettings.Preferences.RecoverySeconds);
        Assert.Equal(2, reopened.UserSettings.Preferences.HistoryCount);
        Assert.Equal(128, reopened.UserSettings.Preferences.HistoryMiB);
    }

    [Fact]
    public async Task DrawingChangedAfterRestoreBlocksSaveAndKeepsRecoveryAvailable()
    {
        var path = Path.Combine(_root.FullName, "Part.dfdraw");
        using (var app = Open())
        {
            await app.CreateStandaloneDrawingAsync(path);
            app.AddLayerCommand.Execute(null);
            await app.SaveRecoveryCopiesAsync();
        }
        using var owner = Open();
        await owner.RestoreRecoveryAsync(Assert.Single(await owner.DiscoverRecoveryAsync()));
        var other = await _store.LoadDrawingAsync(path);
        other.Layers.Single().Name = "Other session";
        await _store.SaveDrawingAsync(path, other);
        Assert.False(await owner.SaveActiveAsync());
        Assert.True(owner.HasUnsavedWork);
        Assert.Equal("Other session", (await _store.LoadDrawingAsync(path)).Layers.Single().Name);
        Assert.Single(Directory.GetFiles(Path.Combine(_root.FullName, "Temp"), "*.draft"));
        var history = new MainViewModel.VersionHistory(owner, false);
        await history.CheckpointAsync("Rescued", null);
        var version = Assert.Single(await history.ListAsync(), item => item.Entry.Checkpoint == "Rescued");
        Assert.Equal(2, (await history.LoadAsync(version)).Drawings.Single().Layers.Count);
    }

    [Fact]
    public async Task ChangedProjectMemberStopsRestoreSaveBeforeWritingAnyOtherMember()
    {
        var workspace = await _store.CreateAsync(_root.FullName, "Workshop");
        workspace.AddDrawing("Second");
        await _store.SaveAsync(workspace);
        var firstPath = Path.Combine(_root.FullName, workspace.Project.Drawings[0].RelativePath);
        var secondPath = Path.Combine(_root.FullName, workspace.Project.Drawings[1].RelativePath);
        using (var app = Open())
        {
            await app.OpenProjectAsync(workspace.ProjectFilePath);
            app.AddLayerCommand.Execute(null);
            await app.SaveRecoveryCopiesAsync();
        }
        using var owner = Open();
        await owner.RestoreRecoveryAsync(Assert.Single(await owner.DiscoverRecoveryAsync()));
        var firstBytes = await File.ReadAllBytesAsync(firstPath);
        var second = await _store.LoadDrawingAsync(secondPath);
        await _store.SaveDrawingAsync(secondPath, second);
        Assert.False(await owner.SaveActiveAsync());
        Assert.True(owner.HasUnsavedWork);
        Assert.Equal(firstBytes, await File.ReadAllBytesAsync(firstPath));
        Assert.Equal(second.Revision, (await _store.LoadDrawingAsync(secondPath)).Revision);
        Assert.Equal(workspace.Project.Revision, (await _store.LoadProjectAsync(workspace.ProjectFilePath)).Project.Revision);
    }

    [Fact]
    public async Task CrashRestoresWholeProjectAndExistingDrawingUntilSaved()
    {
        var path = Path.Combine(_root.FullName, "Part.dfdraw");
        string manifest;
        using (var app = Open())
        {
            await app.CreateStandaloneDrawingAsync(path);
            app.AddLayerCommand.Execute(null);
            await app.CreateProjectAsync(Path.Combine(_root.FullName, "Project"), "Workshop");
            manifest = app.SelectedProjectTab!.Workspace!.ProjectFilePath;
            app.AddLayerCommand.Execute(null);
            Assert.True(app.AddDrawing("Pending"));
            app.AddLayerCommand.Execute(null);
            await app.SaveRecoveryCopiesAsync();
            using var concurrent = Open();
            Assert.Empty(await concurrent.DiscoverRecoveryAsync());
        }

        using var owner = Open();
        var pending = await owner.DiscoverRecoveryAsync();
        Assert.Equal(2, pending.Count);
        foreach (var copy in pending) await owner.RestoreRecoveryAsync(copy);
        var project = Assert.Single(owner.ProjectTabs, t => t.Workspace != null).Workspace!;
        Assert.Equal(2, project.Project.Layouts.Count);
        Assert.Equal(2, project.Drawings.Count);
        Assert.All(project.Drawings.Values, d => Assert.Equal(2, d.Layers.Count));
        Assert.Single((await _store.LoadProjectAsync(manifest)).Drawings);
        Assert.Single((await _store.LoadDrawingAsync(path)).Layers);
        Assert.True(owner.HasUnsavedWork);
        Assert.True(await owner.SaveAllUnsavedWorkAsync(), owner.StatusText);
        Assert.Equal(2, (await _store.LoadDrawingAsync(path)).Layers.Count);
        Assert.Equal(2, (await _store.LoadProjectAsync(manifest)).Drawings.Count);
        Assert.Empty(Directory.GetFiles(Path.Combine(_root.FullName, "Temp")));
    }

    [Fact]
    public async Task StaleRecoveryCanBeSavedSeparatelyWithoutOverwritingEitherFile()
    {
        var path = Path.Combine(_root.FullName, "Part.dfdraw");
        using (var app = Open())
        {
            await app.CreateStandaloneDrawingAsync(path);
            app.AddLayerCommand.Execute(null);
            await app.SaveRecoveryCopiesAsync();
        }
        var disk = await _store.LoadDrawingAsync(path);
        await _store.SaveDrawingAsync(path, disk);
        using var owner = Open();
        var copy = Assert.Single(await owner.DiscoverRecoveryAsync());
        await Assert.ThrowsAsync<InvalidDataException>(() => owner.RestoreRecoveryAsync(copy));
        await Assert.ThrowsAsync<IOException>(() => owner.SaveRecoveryCopyAsync(copy, path));
        var target = Path.Combine(_root.FullName, "Rescued.dfdraw");
        await owner.SaveRecoveryCopyAsync(copy, target);
        var rescued = await _store.LoadDrawingAsync(target);
        Assert.NotEqual(disk.Id, rescued.Id);
        Assert.Equal(2, rescued.Layers.Count);
        Assert.Single((await _store.LoadDrawingAsync(path)).Layers);
        Assert.Empty(Directory.GetFiles(Path.Combine(_root.FullName, "Temp")));
    }

    [Fact]
    public async Task ProjectCopyRemapsDrawingAndLayoutIdsInANewFolder()
    {
        var original = await _store.CreateAsync(_root.FullName, "Source");
        original.AddDrawing("Second");
        var copy = await _store.SaveProjectCopyAsync(DocumentSnapshot.Capture(original), Path.Combine(_root.FullName, "Copy.dfproj"));
        var saved = await _store.LoadProjectAsync(copy.ProjectFilePath);
        Assert.NotEqual(original.Project.Id, saved.Project.Id);
        Assert.Equal(2, saved.Drawings.Count);
        Assert.All(saved.Project.Layouts, l => Assert.Contains(l.ActiveDrawingId!.Value, saved.Drawings.Keys));
        Assert.Empty(saved.Drawings.Keys.Intersect(original.Drawings.Keys));
        Assert.Single((await _store.LoadProjectAsync(original.ProjectFilePath)).Drawings);
    }
}
