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
}

public sealed class DrawingTabViewModel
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
    public string SourcePath { get; }
    public bool IsStandalone { get; }
    internal LayoutDefinition? LastLayout { get; set; }
    public string Title => IsStandalone && Document.ProjectId is not null ? $"{Document.Name}  ⚠" : Document.Name;
}
