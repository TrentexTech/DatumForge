using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    internal sealed class VersionHistory
    {
        private readonly MainViewModel _owner;
        private readonly ProjectTabViewModel _tab;
        private readonly DrawingTabViewModel _drawing;
        private readonly ProjectWorkspace? _workspace;
        private readonly int _version;
        private readonly string _path;
        private readonly Guid _id;
        private SavedVersion? _latest;
        public DocumentSnapshot Current { get; }
        public Guid DrawingId => _drawing.Document.Id;
        public bool IsProject => Current.Project != null;
        public bool CanSwitchScope => _workspace != null;

        internal VersionHistory(MainViewModel owner, bool project)
        {
            _owner = owner;
            _tab = owner.SelectedProjectTab!;
            _drawing = owner.SelectedDrawingTab ?? throw new InvalidOperationException("Open a drawing first.");
            if (_drawing.IsTemporary) throw new InvalidOperationException("Save the drawing first to start version history.");
            _workspace = _drawing.IsStandalone ? null : _tab.Workspace;
            _version = EditVersion;
            _path = _workspace?.ProjectFilePath ?? _drawing.SourcePath;
            Current = ProjectStore.Clone(project && _workspace != null
                ? DocumentSnapshot.Capture(_workspace) : new(null, [_drawing.Document]));
            _id = Current.Project?.Id ?? DrawingId;
        }

        private int EditVersion => _workspace == null ? _drawing.EditVersion : _tab.EditVersion;
        private void CheckActive()
        {
            if (_owner.SelectedDrawingTab != _drawing || _owner.SelectedProjectTab != _tab ||
                _drawing.IsSaving || _workspace?.IsSaving == true || EditVersion != _version)
                throw new InvalidOperationException("The active work changed. Reopen Version History.");
        }

        public async Task<IReadOnlyList<SavedVersion>> ListAsync(bool includeLatest = false)
        {
            var versions = await _owner._store.ListVersionsAsync(_path, _id, IsProject);
            if (!includeLatest) return versions;
            var path = IsProject ? _path : _drawing.SourcePath;
            if (!File.Exists(path)) return versions;
            var revision = Current.Project?.Revision ?? Current.Drawings.Single().Revision;
            var time = Current.Project?.UpdatedAtUtc ?? Current.Drawings.Single().UpdatedAtUtc;
            var bytes = new FileInfo(path).Length;
            if (IsProject) bytes += _tab.Drawings.Where(t => !t.IsStandalone && File.Exists(t.SourcePath))
                .Sum(t => new FileInfo(t.SourcePath).Length);
            _latest = new(new(IsProject ? "project" : "drawing", _id, revision, time, ""), bytes);
            return versions.Append(_latest).OrderByDescending(v => v.Entry.CreatedAtUtc).ToArray();
        }

        public async Task<DocumentSnapshot> LoadAsync(SavedVersion version)
        {
            if (version != _latest) return await _owner._store.LoadVersionAsync(_path, version);
            var snapshot = IsProject ? DocumentSnapshot.Capture(await _owner._store.LoadProjectAsync(_path))
                : new DocumentSnapshot(null, [await _owner._store.LoadDrawingAsync(_drawing.SourcePath)]);
            snapshot.Validate();
            if ((snapshot.Project?.Id ?? snapshot.Drawings.Single().Id) != _id)
                throw new InvalidDataException("The saved file has changed identity.");
            return snapshot;
        }

        public Task CheckpointAsync(string name, string? description)
        {
            CheckActive();
            return _owner._store.CreateCheckpointAsync(_path, Current, name, description);
        }

        public async Task OpenCopyAsync(DocumentSnapshot snapshot, string? projectDestination)
        {
            CheckActive();
            if (snapshot.Project == null)
            {
                _owner.AddTemporaryTab(ProjectStore.DetachedCopy(snapshot.Drawings.Single()));
                _owner.MarkActiveWorkDirty();
                _owner.StatusText = "Opened an independent drawing copy · unsaved";
            }
            else
            {
                if (projectDestination == null) return;
                var copy = await _owner._store.SaveProjectCopyAsync(snapshot, projectDestination);
                await _owner.OpenWorkspaceAsync(copy, $"Opened project copy {copy.Project.Name}");
            }
        }

        public async Task RestoreAsync(DocumentSnapshot snapshot)
        {
            CheckActive();
            var restored = ProjectStore.Clone(snapshot);
            restored.Validate();
            if (IsProject != (restored.Project != null) || (restored.Project?.Id ?? restored.Drawings.Single().Id) != _id)
                throw new InvalidDataException("This version belongs to a different document.");
            if (_workspace == null ? _drawing.IsDirty : _owner._dirtyProjectIds.Contains(_workspace.Project.Id))
            {
                await CheckpointAsync($"Before restore {DateTime.Now:g}", "Unsaved work preserved before restoring a revision.");
                CheckActive();
            }

            if (IsProject)
            {
                var staged = _workspace!.StageVersion(restored);
                var replacement = new ProjectTabViewModel(staged.Project.Name, staged)
                {
                    RecoveryKey = _tab.RecoveryKey,
                    EditVersion = _version
                };
                replacement.LastDrawing = replacement.Drawings.FirstOrDefault(d => d.Document.Id == DrawingId);
                foreach (var tab in _tab.Drawings.Where(t => t.IsStandalone)) replacement.Drawings.Add(tab);
                foreach (var drawing in _workspace.Drawings.Values) _owner.Commands.ClearHistory(drawing.Id);
                _owner.RestoreProjectViews(staged.Project);
                _owner.ProjectTabs[_owner.ProjectTabs.IndexOf(_tab)] = replacement;
                _owner.SelectedProjectTab = replacement;
            }
            else
            {
                var document = restored.Drawings.Single();
                document.Revision = _drawing.Revision;
                document.UpdatedAtUtc = _drawing.Document.UpdatedAtUtc;
                document.ProjectId = _drawing.Document.ProjectId;
                document.Name = _drawing.Name;
                _workspace?.ReplaceDrawing(document);
                if (_workspace != null) _workspace.RequiresExplicitSave = true;
                var replacement = new DrawingTabViewModel(document, _drawing.SourcePath, _drawing.IsStandalone)
                {
                    RecoveryKey = _drawing.RecoveryKey,
                    IsRestored = true,
                    LastLayout = document.ModelLayout ?? _drawing.LastLayout
                };
                _owner.Commands.ClearHistory(DrawingId);
                _tab.Drawings[_tab.Drawings.IndexOf(_drawing)] = replacement;
                _owner.SelectedDrawingTab = replacement;
            }
            _owner.MarkActiveWorkDirty();
            _owner.StatusText = $"Restored {snapshot.Name} · review before saving";
        }
    }
}
