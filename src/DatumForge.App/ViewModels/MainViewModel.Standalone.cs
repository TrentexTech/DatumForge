using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel : IDisposable
{
    private readonly DrawingRecoveryStore _recovery;
    private int _nextUntitled = 1;
    private bool _writingRecovery;

    public Func<DrawingTabViewModel, Task<string?>>? RequestSavePathAsync { get; set; }

    public void NewTemporaryDrawing()
    {
        AddTemporaryTab(ProjectStore.NewStandaloneDrawing(NewLettering));
        StatusText = $"Created {ActiveDrawing!.Name} · Save to choose a file";
    }

    private void AddTemporaryTab(DrawingDocument drawing)
    {
        SelectStandaloneWorkspace();
        // Keep recovered names, even if the files were discovered in a different order.
        while (string.IsNullOrWhiteSpace(drawing.Name) ||
               DrawingTabs.Any(tab => string.Equals(tab.Name, drawing.Name, StringComparison.OrdinalIgnoreCase)))
            drawing.Name = $"Untitled {_nextUntitled++}";
        var tab = new DrawingTabViewModel(drawing, string.Empty, true);
        DrawingTabs.Add(tab);
        SelectedDrawingTab = tab;
    }

    public async Task<bool> SaveStandaloneDrawingAsync(DrawingTabViewModel tab)
    {
        if (!tab.IsStandalone || tab.IsSaving) return false;
        tab.IsSaving = true;
        try
        {
            var firstSave = tab.IsTemporary;
            var path = tab.SourcePath;
            if (firstSave)
            {
                var chosen = RequestSavePathAsync is null ? null : await RequestSavePathAsync(tab);
                if (string.IsNullOrWhiteSpace(chosen))
                {
                    StatusText = $"Save cancelled for {tab.Name}";
                    return false;
                }
                path = Path.GetFullPath(chosen);
                if (NewDrawingPathError(path) is { } error) throw new IOException(error);
            }

            var version = tab.EditVersion;
            if (!firstSave && tab.IsRestored) await _store.CheckRestoredDrawingAsync(path, tab.Document);
            if (firstSave) await _store.SaveNewDrawingAsync(path, tab.Document);
            else await _store.SaveDrawingAsync(path, tab.Document);
            tab.IsRestored = false;
            tab.Saved(path, version);
            if (!tab.IsDirty)
            {
                _dirtyStandaloneDrawings.Remove(tab.Document.Id);
                RemoveRecovery(tab.RecoveryKey, tab.Name);
            }
            NotifyUnsavedWorkChanged();
            StatusText = $"Saved {tab.Name} revision {tab.Document.Revision} at {DateTime.Now:t}";
            if (firstSave)
            {
                UserSettings.RememberDrawing(path, tab.Name);
                try { await SaveRecentItemsAsync(); }
                catch (Exception exception) { StatusText = $"Saved {tab.Name} but could not update recent files: {exception.Message}"; }
            }
            return !tab.IsDirty;
        }
        catch (Exception exception)
        {
            StatusText = $"Could not save {tab.Name}: {exception.Message}";
            return false;
        }
        finally { tab.IsSaving = false; }
    }

    public void CloseStandaloneDrawing(DrawingTabViewModel tab, bool discard = false)
    {
        if (!tab.IsStandalone || tab.IsSaving || (tab.IsDirty && !discard) || !DrawingTabs.Contains(tab)) return;
        var index = DrawingTabs.IndexOf(tab);
        var wasActive = SelectedDrawingTab == tab;
        RemoveRecovery(tab.RecoveryKey, tab.Name);
        _dirtyStandaloneDrawings.Remove(tab.Document.Id);
        Commands.ClearHistory(tab.Document.Id);
        DrawingTabs.RemoveAt(index);
        if (wasActive)
            SelectedDrawingTab = DrawingTabs.Count == 0 ? null : DrawingTabs[Math.Min(index, DrawingTabs.Count - 1)];
        if (DrawingTabs.Count == 0 && SelectedProjectTab is { IsLooseDrawings: true } loose)
        {
            var previous = ProjectTabs.IndexOf(loose) - 1;
            ProjectTabs.Remove(loose);
            SelectedProjectTab = ProjectTabs[Math.Max(0, previous)];
        }
        NotifyUnsavedWorkChanged();
    }

    public async Task RecoverTemporaryDrawingsAsync()
    {
        try
        {
            var recovered = await DiscoverRecoveryAsync();
            foreach (var copy in recovered) await RestoreRecoveryAsync(copy);
            if (recovered.Count > 0) StatusText = recovered.Count == 1
                ? "Recovered one unsaved drawing. Save to keep it."
                : $"Recovered {recovered.Count} unsaved drawings. Save to keep them.";
            if (_recovery.RecoveryNotice is { } notice) WarningMessage = notice;
        }
        catch (Exception exception) { StatusText = $"Could not recover drawings: {exception.Message}"; }
    }

    public async Task SaveRecoveryCopiesAsync()
    {
        if (_writingRecovery) return;
        _writingRecovery = true;
        try
        {
            foreach (var tab in _dirtyStandaloneDrawings.Values.ToArray())
            {
                if (!tab.IsDirty || tab.IsSaving || tab.EditVersion == tab.RecoveryVersion ||
                    _dirtyStandaloneDrawings.GetValueOrDefault(tab.Document.Id) != tab) continue;
                var version = tab.EditVersion;
                try
                {
                    await _recovery.WriteAsync(tab.RecoveryKey, tab.SourcePath, new(null, [tab.Document]));
                    tab.RecoveryVersion = version;
                }
                catch (Exception exception) { StatusText = $"Could not back up {tab.Name}: {exception.Message}"; }
            }
            foreach (var tab in DirtyProjectTabs.ToArray())
            {
                var workspace = tab.Workspace!;
                var version = tab.EditVersion;
                if (version == tab.RecoveryVersion || workspace.IsSaving || !ProjectTabs.Contains(tab) ||
                    !_dirtyProjectIds.Contains(workspace.Project.Id)) continue;
                try
                {
                    await _recovery.WriteAsync(tab.RecoveryKey, workspace.ProjectFilePath, DocumentSnapshot.Capture(workspace));
                    tab.RecoveryVersion = version;
                }
                catch (Exception exception) { StatusText = $"Could not back up {tab.Title}: {exception.Message}"; }
            }
        }
        finally { _writingRecovery = false; }
    }

    private void RemoveRecovery(Guid key, string name)
    {
        try { _recovery.Remove(key); }
        catch (Exception exception) { WarningMessage = $"Could not remove recovery copy for {name}: {exception.Message}"; }
    }

    public void DiscardRecoveryCopies()
    {
        foreach (var tab in _dirtyStandaloneDrawings.Values) RemoveRecovery(tab.RecoveryKey, tab.Name);
        foreach (var tab in DirtyProjectTabs) RemoveRecovery(tab.RecoveryKey, tab.Title);
    }

    public void Dispose() => _recovery.Dispose();
}
