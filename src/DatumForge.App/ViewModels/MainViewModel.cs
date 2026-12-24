using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Core.Services;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly ProjectStore _store;
    private readonly UserSettingsStore _userSettingsStore;
    private readonly HashSet<Guid> _dirtyProjectIds = [];
    private readonly Dictionary<Guid, DrawingTabViewModel> _dirtyStandaloneDrawings = [];

    public MainViewModel() : this(new ProjectStore(), new UserSettingsStore()) { }

    public MainViewModel(ProjectStore store, UserSettingsStore userSettingsStore)
    {
        _store = store;
        _userSettingsStore = userSettingsStore;
        UserSettings = _userSettingsStore.Load();
        ProjectTabs.Add(ProjectTabViewModel.Welcome);
        SelectedProjectTab = ProjectTabs[0];
        RefreshRecentItems();
        if (!string.IsNullOrWhiteSpace(_userSettingsStore.RecoveryNotice))
            StatusText = _userSettingsStore.RecoveryNotice;
    }

    public UserSettings UserSettings { get; }
    public string UserDataDirectory => _userSettingsStore.DataDirectoryPath;
    public ObservableCollection<ProjectTabViewModel> ProjectTabs { get; } = [];
    public ObservableCollection<DrawingTabViewModel> DrawingTabs { get; } = [];
    public ObservableCollection<LayoutDefinition> Layouts { get; } = [];
    public ObservableCollection<LayerItemViewModel> Layers { get; } = [];
    public ObservableCollection<RecentFileEntry> RecentProjects { get; } = [];
    public ObservableCollection<RecentFileEntry> RecentDrawings { get; } = [];

    [ObservableProperty] public partial ProjectTabViewModel? SelectedProjectTab { get; set; }
    [ObservableProperty] public partial DrawingTabViewModel? SelectedDrawingTab { get; set; }
    [ObservableProperty] public partial LayoutDefinition? SelectedLayout { get; set; }
    [ObservableProperty] public partial string ActiveTool { get; set; } = "Select";
    [ObservableProperty] public partial string StatusText { get; set; } = "Ready";
    [ObservableProperty] public partial string? WarningMessage { get; set; }
    [ObservableProperty] public partial string ProjectSummary { get; set; } = "No project open";
    [ObservableProperty] public partial int EntityCount { get; set; }
    [ObservableProperty] public partial int SelectedEntityCount { get; set; }
    [ObservableProperty] public partial int ViewportRevision { get; set; }
    [ObservableProperty] public partial int LayoutRevision { get; set; }
    [ObservableProperty] public partial string CoordinateInputText { get; set; } = string.Empty;
    [ObservableProperty] public partial string SelectedRibbonTab { get; set; } = "File";

    public bool IsWelcomeVisible => SelectedProjectTab?.IsWelcome != false;
    public bool IsWorkspaceVisible => !IsWelcomeVisible;
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningMessage);
    public bool HasRecentProjects => RecentProjects.Count > 0;
    public bool HasRecentDrawings => RecentDrawings.Count > 0;
    public bool HasNoRecentItems => !HasRecentProjects && !HasRecentDrawings;
    public bool HasUnsavedWork => _dirtyProjectIds.Count > 0 || _dirtyStandaloneDrawings.Count > 0;
    private IEnumerable<ProjectTabViewModel> DirtyProjectTabs =>
        ProjectTabs.Where(tab => tab.Workspace is { } workspace && _dirtyProjectIds.Contains(workspace.Project.Id));

    public bool IsFileRibbonTab => SelectedRibbonTab == "File";
    public bool IsInsertRibbonTab => SelectedRibbonTab == "Insert";
    public bool IsModifyRibbonTab => SelectedRibbonTab == "Modify";
    public bool IsViewRibbonTab => SelectedRibbonTab == "View";
    public string UnsavedWorkSummary
    {
        get
        {
            var names = DirtyProjectTabs
                .Select(tab => tab.Title)
                .Concat(_dirtyStandaloneDrawings.Values.Select(tab => tab.Document.Name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return names.Length == 1
                ? $"{names[0]} has unsaved changes."
                : $"{names.Length} items have unsaved changes: {string.Join(", ", names)}.";
        }
    }

    public DrawingDocument? ActiveDrawing => SelectedDrawingTab?.Document;
    public string WindowTitle => SelectedProjectTab?.Workspace is { } workspace ? $"{workspace.Project.Name} — DatumForge" : "DatumForge";
    public string UnitSymbol => ActiveDrawing is { } drawing ? DimensionGeometry.UnitSymbol(drawing.Units) : "—";
    public string ZoomStatus => SelectedLayout is null ? "—" : $"{SelectedLayout.Zoom:P0}";
    public string SaveToolTip => BuildShortcutToolTip("Save", KeyBindingDefaults.Save);

    partial void OnSelectedProjectTabChanged(ProjectTabViewModel? value)
    {
        RefreshWorkspace(value?.Workspace);
        OnPropertyChanged(nameof(IsWelcomeVisible));
        OnPropertyChanged(nameof(IsWorkspaceVisible));
        OnPropertyChanged(nameof(WindowTitle));
    }

    partial void OnSelectedDrawingTabChanged(DrawingTabViewModel? value)
    {
        ResetSelection();
        EntityCount = value?.Document.Entities.Count ?? 0;
        RefreshLayers(value?.Document);
        if (value?.Document is { } drawing)
        {
            var matchingLayout = Layouts.FirstOrDefault(layout => layout.ActiveDrawingId == drawing.Id);
            if (matchingLayout is null && value.IsStandalone)
            {
                matchingLayout = new LayoutDefinition { Name = drawing.Name, ActiveDrawingId = drawing.Id };
                Layouts.Add(matchingLayout);
            }
            if (matchingLayout is not null) SelectedLayout = matchingLayout;
        }
        OnPropertyChanged(nameof(ActiveDrawing));
        OnPropertyChanged(nameof(UnitSymbol));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    partial void OnWarningMessageChanged(string? value) => OnPropertyChanged(nameof(HasWarning));

    partial void OnSelectedRibbonTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsFileRibbonTab));
        OnPropertyChanged(nameof(IsInsertRibbonTab));
        OnPropertyChanged(nameof(IsModifyRibbonTab));
        OnPropertyChanged(nameof(IsViewRibbonTab));
    }

    partial void OnSelectedLayoutChanged(LayoutDefinition? value)
    {
        RefreshViewportModules();
        RefreshLayoutState();
    }

    public async Task CreateProjectAsync(string directory, string name)
    {
        var workspace = await _store.CreateAsync(directory, name);
        await OpenWorkspaceAsync(workspace);
        StatusText = $"Created {name}";
    }

    public async Task OpenProjectAsync(string path)
    {
        var workspace = await _store.LoadProjectAsync(path);
        await OpenWorkspaceAsync(workspace);
        StatusText = $"Opened {Path.GetFileName(path)}";
    }

    public async Task OpenDrawingAsync(string path)
    {
        var drawing = await _store.LoadDrawingAsync(path);
        var activeProjectId = SelectedProjectTab?.Workspace?.Project.Id;
        var assessment = DrawingAssociationInspector.Assess(drawing, activeProjectId);
        WarningMessage = assessment.Message;
        if (SelectedProjectTab?.Workspace is null)
        {
            var looseTab = ProjectTabs.FirstOrDefault(tab => tab.IsLooseDrawings);
            if (looseTab is null)
            {
                looseTab = ProjectTabViewModel.LooseDrawings;
                ProjectTabs.Add(looseTab);
            }
            SelectedProjectTab = looseTab;
            ProjectSummary = "Opened independently from a project";
        }
        var tab = new DrawingTabViewModel(drawing, path, true);
        DrawingTabs.Add(tab);
        SelectedDrawingTab = tab;
        UserSettings.RememberDrawing(path, drawing.Name);
        await SaveRecentItemsAsync();
        StatusText = assessment.RequiresWarning ? "Drawing opened outside its project" : $"Opened {drawing.Name}";
    }

    public Task SaveUserSettingsAsync() => _userSettingsStore.SaveAsync(UserSettings);

    public void SaveUserSettings() => _userSettingsStore.Save(UserSettings);

    public async Task UpdateKeyBindingsAsync(IReadOnlyDictionary<string, string> keyBindings)
    {
        UserSettings.KeyBindings = new Dictionary<string, string>(keyBindings, StringComparer.OrdinalIgnoreCase);
        UserSettings.Normalize();
        await SaveUserSettingsAsync();
        OnPropertyChanged(nameof(SaveToolTip));
        OnPropertyChanged(nameof(UndoToolTip));
        OnPropertyChanged(nameof(RedoToolTip));
        OnPropertyChanged(nameof(EraseToolTip));
        OnPropertyChanged(nameof(ArcToolTip));
        OnPropertyChanged(nameof(GridToolTip));
        OnPropertyChanged(nameof(OrthoToolTip));
        OnPropertyChanged(nameof(PolarToolTip));
        OnPropertyChanged(nameof(GridSnapToolTip));
        OnPropertyChanged(nameof(ObjectSnapToolTip));
    }

    public async Task<bool> SaveAllUnsavedWorkAsync()
    {
        try
        {
            foreach (var tab in DirtyProjectTabs.ToArray())
                await SaveProjectAsync(tab.Workspace!);

            foreach (var tab in _dirtyStandaloneDrawings.Values.ToArray())
                await SaveStandaloneDrawingAsync(tab);

            StatusText = $"Saved all work at {DateTime.Now:t}";
            return true;
        }
        catch (Exception exception)
        {
            StatusText = $"Could not save all work: {exception.Message}";
            return false;
        }
        finally
        {
            NotifyUnsavedWorkChanged();
        }
    }

    private async Task SaveProjectAsync(ProjectWorkspace workspace)
    {
        await _store.SaveAsync(workspace);
        _dirtyProjectIds.Remove(workspace.Project.Id);
    }

    private async Task SaveStandaloneDrawingAsync(DrawingTabViewModel tab)
    {
        await _store.SaveDrawingAsync(tab.SourcePath, tab.Document);
        _dirtyStandaloneDrawings.Remove(tab.Document.Id);
    }

    [RelayCommand]
    private Task OpenRecentProjectAsync(RecentFileEntry? entry) =>
        OpenRecentAsync(entry, "project", OpenProjectAsync, UserSettings.ForgetProject);

    [RelayCommand]
    private Task OpenRecentDrawingAsync(RecentFileEntry? entry) =>
        OpenRecentAsync(entry, "drawing", OpenDrawingAsync, UserSettings.ForgetDrawing);

    private async Task OpenRecentAsync(RecentFileEntry? entry, string kind, Func<string, Task> open, Func<string, bool> forget)
    {
        if (entry is null) return;
        if (!File.Exists(entry.Path))
        {
            forget(entry.Path);
            await SaveRecentItemsAsync();
            StatusText = $"Removed missing {kind}: {entry.DisplayName}";
            return;
        }

        try { await open(entry.Path); }
        catch (Exception exception) { StatusText = $"Could not open recent {kind}: {exception.Message}"; }
    }

    [RelayCommand]
    private void SelectRibbonTab(string? tab)
    {
        if (tab is "File" or "Insert" or "Modify" or "View") SelectedRibbonTab = tab;
    }

    public void NotifyViewportChanged()
    {
        if (SelectedLayout is null) return;
        if (SelectedProjectTab?.Workspace?.Project is { } project)
            UserSettings.RememberProjectView(project.Id, SelectedLayout.Id, SelectedLayout.Zoom, SelectedLayout.Pan);
        OnPropertyChanged(nameof(ZoomStatus));
        StatusText = $"View updated · {SelectedLayout.Zoom:P0} zoom";
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (SelectedDrawingTab is { IsStandalone: true } standaloneTab)
        {
            await SaveStandaloneDrawingAsync(standaloneTab);
            NotifyUnsavedWorkChanged();
            StatusText = $"Saved {standaloneTab.Document.Name} revision {standaloneTab.Document.Revision} at {DateTime.Now:t}";
            return;
        }

        if (SelectedProjectTab?.Workspace is not { } workspace)
        {
            StatusText = "Open a project before saving";
            return;
        }

        await SaveProjectAsync(workspace);
        NotifyUnsavedWorkChanged();
        StatusText = $"Saved revision {workspace.Project.Revision} at {DateTime.Now:t}";
        ProjectSummary = BuildSummary(workspace);
    }

    [RelayCommand]
    private async Task CloseProjectTabAsync(ProjectTabViewModel? tab)
    {
        if (tab?.Workspace is not { } workspace || !ProjectTabs.Contains(tab)) return;

        try
        {
            await SaveProjectAsync(workspace);
            NotifyUnsavedWorkChanged();
            foreach (var drawing in workspace.Drawings.Values)
                _editJournal.Clear(drawing.Id);

            var wasSelected = ReferenceEquals(SelectedProjectTab, tab);
            var tabIndex = ProjectTabs.IndexOf(tab);
            ProjectTabs.Remove(tab);
            if (wasSelected)
                SelectedProjectTab = ProjectTabs[Math.Max(0, tabIndex - 1)];
            StatusText = $"Saved and closed {tab.Title}";
        }
        catch (Exception exception)
        {
            StatusText = $"Could not close {tab.Title}: {exception.Message}";
        }
    }

    [RelayCommand]
    private void AddLayout()
    {
        var workspace = SelectedProjectTab?.Workspace;
        if (workspace is null) return;
        var layout = new LayoutDefinition
        {
            Name = $"Layout {workspace.Project.Layouts.Count}",
            ActiveDrawingId = ActiveDrawing?.Id,
            ShowGrid = SelectedLayout?.ShowGrid ?? true,
            SnappingAidsEnabled = SelectedLayout?.SnappingAidsEnabled ?? true,
            SnapToGrid = SelectedLayout?.SnapToGrid ?? true,
            SnapToObjects = SelectedLayout?.SnapToObjects ?? true,
            ObjectSnaps = SelectedLayout?.ObjectSnaps ??
                (ObjectSnapMode.Endpoint | ObjectSnapMode.Midpoint | ObjectSnapMode.Center |
                 ObjectSnapMode.Intersection | ObjectSnapMode.Quadrant),
            GridSpacing = SelectedLayout?.GridSpacing ?? 25,
            PolarIncrementDegrees = SelectedLayout?.PolarIncrementDegrees ?? 45,
            ViewportModules = SelectedLayout?.ViewportModules
                .Select(module => new ViewportModuleDefinition { Kind = module.Kind, Size = module.Size })
                .ToList() ?? ViewportModuleDefinition.CreateDefault()
        };
        workspace.Project.Layouts.Add(layout);
        Layouts.Add(layout);
        SelectedLayout = layout;
        MarkActiveWorkDirty();
        ProjectSummary = BuildSummary(workspace);
        StatusText = $"Added {layout.Name}";
    }

    [RelayCommand]
    private void AddLayer()
    {
        if (ActiveDrawing is null) return;
        var layer = new DrawingLayer { Name = $"Layer {ActiveDrawing.Layers.Count}" };
        ActiveDrawing.Layers.Add(layer);
        Layers.Add(new LayerItemViewModel(layer, OnLayerChanged));
        MarkActiveWorkDirty();
        StatusText = $"Added {layer.Name}";
    }

    [RelayCommand]
    private void DismissWarning() => WarningMessage = null;

    private async Task OpenWorkspaceAsync(ProjectWorkspace workspace)
    {
        var tab = ProjectTabs.FirstOrDefault(item => item.Workspace?.Project.Id == workspace.Project.Id);
        if (tab is null)
        {
            RestoreProjectViews(workspace.Project);
            tab = new ProjectTabViewModel(workspace.Project.Name, workspace);
            ProjectTabs.Add(tab);
        }

        SelectedProjectTab = tab;
        UserSettings.RememberProject(workspace.ProjectFilePath, workspace.Project.Name);
        await SaveRecentItemsAsync();
    }

    private void RestoreProjectViews(ProjectDocument project)
    {
        foreach (var layout in project.Layouts)
        {
            if (!UserSettings.TryGetProjectView(project.Id, layout.Id, out var view)) continue;
            layout.Zoom = view.Zoom;
            layout.Pan = view.Pan;
        }
    }

    private void RefreshWorkspace(ProjectWorkspace? workspace)
    {
        DrawingTabs.Clear();
        Layouts.Clear();
        Layers.Clear();
        ViewportModules.Clear();
        SelectedDrawingTab = null;
        SelectedLayout = null;

        if (workspace is null)
        {
            ProjectSummary = SelectedProjectTab?.IsLooseDrawings == true ? "Opened independently from a project" : "No project open";
            return;
        }

        foreach (var layout in workspace.Project.Layouts) Layouts.Add(layout);
        foreach (var reference in workspace.Project.Drawings)
            if (workspace.Drawings.TryGetValue(reference.DrawingId, out var drawing))
                DrawingTabs.Add(new DrawingTabViewModel(drawing, reference.RelativePath, false));

        SelectedDrawingTab = DrawingTabs.FirstOrDefault();
        SelectedLayout = Layouts.FirstOrDefault();
        ProjectSummary = BuildSummary(workspace);
    }

    private void RefreshLayers(DrawingDocument? drawing)
    {
        Layers.Clear();
        if (drawing is null) return;
        foreach (var layer in drawing.Layers) Layers.Add(new LayerItemViewModel(layer, OnLayerChanged));
    }

    private void OnLayerChanged()
    {
        MarkActiveWorkDirty();
        ViewportRevision++;
    }

    private void MarkActiveWorkDirty()
    {
        if (SelectedDrawingTab is { IsStandalone: true } standaloneTab)
            _dirtyStandaloneDrawings[standaloneTab.Document.Id] = standaloneTab;
        else if (SelectedProjectTab?.Workspace is { } workspace)
            _dirtyProjectIds.Add(workspace.Project.Id);
        else
            return;

        NotifyUnsavedWorkChanged();
    }

    private void NotifyUnsavedWorkChanged()
    {
        OnPropertyChanged(nameof(HasUnsavedWork));
        OnPropertyChanged(nameof(UnsavedWorkSummary));
    }

    private Task SaveRecentItemsAsync()
    {
        RefreshRecentItems();
        return SaveUserSettingsAsync();
    }

    private void RefreshRecentItems()
    {
        RecentProjects.Clear();
        foreach (var entry in UserSettings.RecentProjects) RecentProjects.Add(entry);
        RecentDrawings.Clear();
        foreach (var entry in UserSettings.RecentDrawings) RecentDrawings.Add(entry);
        OnPropertyChanged(nameof(HasRecentProjects));
        OnPropertyChanged(nameof(HasRecentDrawings));
        OnPropertyChanged(nameof(HasNoRecentItems));
    }

    private static string BuildSummary(ProjectWorkspace workspace) =>
        $"{workspace.Project.Drawings.Count} drawing(s) · {workspace.Project.Layouts.Count} layout(s) · revision {workspace.Project.Revision}";

    private string BuildShortcutToolTip(string label, string actionId)
    {
        var gesture = UserSettings.KeyBindings.GetValueOrDefault(actionId, string.Empty);
        return string.IsNullOrWhiteSpace(gesture) ? label : $"{label} ({gesture})";
    }
}
