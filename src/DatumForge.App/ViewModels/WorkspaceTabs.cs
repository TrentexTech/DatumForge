using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public sealed class ProjectTabViewModel
{
    public static ProjectTabViewModel Welcome { get; } = new("Welcome", null, true, false);
    public static ProjectTabViewModel LooseDrawings { get; } = new("Standalone drawings", null, false, true);
    public ProjectTabViewModel(string title, ProjectWorkspace? workspace) : this(title, workspace, false, false) { }
    private ProjectTabViewModel(string title, ProjectWorkspace? workspace, bool isWelcome, bool isLooseDrawings)
    {
        Title = title;
        Workspace = workspace;
        IsWelcome = isWelcome;
        IsLooseDrawings = isLooseDrawings;
    }
    public string Title { get; }
    public ProjectWorkspace? Workspace { get; }
    public bool IsWelcome { get; }
    public bool IsLooseDrawings { get; }
    public bool CanClose => Workspace is not null;
}

public sealed class DrawingTabViewModel
{
    public DrawingTabViewModel(DrawingDocument document, string sourcePath, bool isStandalone)
    {
        Document = document;
        SourcePath = sourcePath;
        IsStandalone = isStandalone;
    }
    public DrawingDocument Document { get; }
    public string SourcePath { get; }
    public bool IsStandalone { get; }
    public string Title => IsStandalone ? $"{Document.Name}  ⚠" : Document.Name;
}
