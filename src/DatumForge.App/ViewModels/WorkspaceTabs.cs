using System.Collections.ObjectModel;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public sealed class ProjectTabViewModel
{
    public static ProjectTabViewModel CreateWelcome() => new("Welcome", null, true, false);
    public static ProjectTabViewModel CreateLooseDrawings() => new("Standalone drawings", null, false, true);
    public ProjectTabViewModel(string title, ProjectWorkspace? workspace) : this(title, workspace, false, false) { }
    private ProjectTabViewModel(string title, ProjectWorkspace? workspace, bool isWelcome, bool isLooseDrawings)
    {
        Title = title;
        Workspace = workspace;
        IsWelcome = isWelcome;
        IsLooseDrawings = isLooseDrawings;
        if (workspace is null) return;
        foreach (var reference in workspace.Project.Drawings)
            if (workspace.Drawings.TryGetValue(reference.DrawingId, out var drawing))
                Drawings.Add(new DrawingTabViewModel(workspace, reference, drawing));
    }
    internal ObservableCollection<DrawingTabViewModel> Drawings { get; } = [];
    internal DrawingTabViewModel? LastDrawing { get; set; }
    public string Title { get; }
    public ProjectWorkspace? Workspace { get; }
    public bool IsWelcome { get; }
    public bool IsLooseDrawings { get; }
    public bool CanClose => Workspace is not null;
    internal Guid RecoveryKey { get; set; } = Guid.NewGuid();
    internal int EditVersion { get; set; }
    internal int RecoveryVersion { get; set; }
}

public sealed class DrawingTabViewModel : ViewModelBase
{
    internal DrawingTabViewModel(ProjectWorkspace workspace, DrawingReference reference, DrawingDocument drawing)
        : this(drawing, Path.GetFullPath(reference.RelativePath, workspace.RootDirectory), false) { }

    public DrawingTabViewModel(DrawingDocument document, string sourcePath, bool isStandalone)
    {
        Document = document;
        SourcePath = sourcePath;
        IsStandalone = isStandalone;
    }
    public DrawingDocument Document { get; }
    public string SourcePath { get; private set; }
    public bool IsStandalone { get; }
    public bool IsTemporary => IsStandalone && string.IsNullOrEmpty(SourcePath);
    public bool IsDirty { get; private set; }
    public string Name => Document.Name;
    public int Revision => Document.Revision;
    internal void NotifyRevisionChanged() => OnPropertyChanged(nameof(Revision));
    internal int EditVersion { get; private set; }
    internal Guid RecoveryKey { get; set; } = Guid.NewGuid();
    internal int RecoveryVersion { get; set; }
    internal bool IsSaving { get; set; }
    internal bool IsRestored { get; set; }
    internal LayoutDefinition? LastLayout { get; set; }
    public string Title => IsDirty ? $"{Name} (unsaved changes)" : Name;
    public bool HasProjectWarning => IsStandalone && Document.ProjectId is not null;

    internal void MarkDirty()
    {
        EditVersion++;
        if (IsDirty) return;
        IsDirty = true;
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(Title));
    }

    internal void Saved(string path, int version)
    {
        SourcePath = path;
        IsDirty = EditVersion != version;
        NotifyRevisionChanged();
        OnPropertyChanged(nameof(SourcePath));
        OnPropertyChanged(nameof(IsTemporary));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(Title));
    }
}
