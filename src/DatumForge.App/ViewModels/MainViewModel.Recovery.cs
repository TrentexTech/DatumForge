using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    internal async Task<IReadOnlyList<RecoveryCopy>> DiscoverRecoveryAsync()
    {
        var copies = await _recovery.DiscoverAsync();
        if (_recovery.RecoveryNotice is { } notice) WarningMessage = notice;
        return copies;
    }

    internal void DiscardRecovery(RecoveryCopy copy) => _recovery.Remove(copy.Key);

    internal async Task RestoreRecoveryAsync(RecoveryCopy copy)
    {
        if (copy.Snapshot.Project is { } project)
        {
            var workspace = await _store.RecoverProjectAsync(copy);
            workspace.RequiresExplicitSave = true;
            if (ProjectTabs.Any(tab => tab.Workspace?.Project.Id == project.Id) ||
                workspace.Drawings.Keys.Any(IsDrawingOpen))
                throw new InvalidOperationException("The project or one of its drawings is already open. Save a copy instead.");
            var tab = new ProjectTabViewModel(project.Name, workspace) { RecoveryKey = copy.Key };
            RestoreProjectViews(project);
            ProjectTabs.Add(tab);
            SelectedProjectTab = tab;
        }
        else
        {
            var drawing = copy.Snapshot.Drawings.Single();
            if (copy.SourcePath.Length > 0 &&
                !ProjectStore.SameRevision(await _store.LoadDrawingAsync(copy.SourcePath), drawing))
                throw new InvalidDataException("The saved drawing changed. Save a copy instead.");
            if (IsDrawingOpen(drawing.Id))
                throw new InvalidOperationException("This drawing is already open. Save a copy instead.");
            if (copy.SourcePath.Length == 0) AddTemporaryTab(drawing);
            else
            {
                SelectStandaloneWorkspace();
                var tab = new DrawingTabViewModel(drawing, copy.SourcePath, true) { IsRestored = true };
                DrawingTabs.Add(tab);
                SelectedDrawingTab = tab;
            }
            SelectedDrawingTab!.RecoveryKey = copy.Key;
        }
        MarkActiveWorkDirty();
        StatusText = $"Recovered {copy.Snapshot.Name} · unsaved";
    }

    private bool IsDrawingOpen(Guid id) => ProjectTabs.Any(tab => tab.Drawings.Any(d => d.Document.Id == id));

    internal async Task SaveRecoveryCopyAsync(RecoveryCopy copy, string path)
    {
        if (copy.Snapshot.Project is not null)
        {
            var workspace = await _store.SaveProjectCopyAsync(copy.Snapshot, path);
            await OpenWorkspaceAsync(workspace, $"Saved {workspace.Project.Name} as a copy");
        }
        else
        {
            if (NewDrawingPathError(path) is { } error) throw new IOException(error);
            var drawing = ProjectStore.DetachedCopy(copy.Snapshot.Drawings.Single());
            await _store.SaveNewDrawingAsync(path, drawing);
            SelectStandaloneWorkspace();
            await ShowStandaloneDrawingAsync(drawing, path);
        }
        DiscardRecovery(copy);
    }
}
