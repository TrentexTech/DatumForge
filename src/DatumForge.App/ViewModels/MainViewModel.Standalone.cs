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
        var layer = new DrawingLayer();
        AddTemporaryTab(new DrawingDocument { Name = "", Layers = [layer], ActiveLayerId = layer.Id });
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
            if (firstSave) await _store.SaveNewDrawingAsync(path, tab.Document);
            else await _store.SaveDrawingAsync(path, tab.Document);
            tab.Saved(path, version);
            if (!tab.IsDirty) _dirtyStandaloneDrawings.Remove(tab.Document.Id);
            NotifyUnsavedWorkChanged();
            StatusText = $"Saved {tab.Name} revision {tab.Document.Revision} at {DateTime.Now:t}";
            if (firstSave)
            {
                RemoveRecovery(tab);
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
        RemoveRecovery(tab);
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
            var recovered = await _recovery.RecoverAsync();
            foreach (var drawing in recovered)
            {
                AddTemporaryTab(drawing);
                MarkActiveWorkDirty();
            }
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
                if (!tab.IsTemporary || !tab.IsDirty || tab.EditVersion == tab.RecoveryVersion ||
                    !_dirtyStandaloneDrawings.ContainsKey(tab.Document.Id)) continue;
                var version = tab.EditVersion;
                try
                {
                    await _recovery.WriteAsync(tab.Document);
                    tab.RecoveryVersion = version;
                }
                catch (Exception exception) { StatusText = $"Could not back up {tab.Name}: {exception.Message}"; }
            }
        }
        finally { _writingRecovery = false; }
    }

    private void RemoveRecovery(DrawingTabViewModel tab)
    {
        try { _recovery.Remove(tab.Document.Id); }
        catch (Exception exception) { StatusText = $"Could not remove recovery copy for {tab.Name}: {exception.Message}"; }
    }

    public void DiscardRecoveryCopies()
    {
        foreach (var tab in _dirtyStandaloneDrawings.Values) RemoveRecovery(tab);
    }

    public void Dispose() => _recovery.Dispose();
}
