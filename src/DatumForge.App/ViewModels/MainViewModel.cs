using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Core.Services;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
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
        _recovery = new DrawingRecoveryStore(userSettingsStore.DataDirectoryPath);
        UserSettings = _userSettingsStore.Load();
        ApplyHistoryLimits();
        ToolTips = BuildToolTips();
        Commands.ArcOrder = ArcOrder;
        Commands.Executed += OnCommandExecuted;
        ProjectTabs.Add(ProjectTabViewModel.CreateWelcome());
        SelectedProjectTab = ProjectTabs[0];
        RefreshRecentItems();
        if (!string.IsNullOrWhiteSpace(_userSettingsStore.RecoveryNotice))
            StatusText = _userSettingsStore.RecoveryNotice;
    }

    public UserSettings UserSettings { get; }
    public string UserDataDirectory => _userSettingsStore.DataDirectoryPath;
    public ObservableCollection<ProjectTabViewModel> ProjectTabs { get; } = [];
    public ObservableCollection<DrawingTabViewModel> DrawingTabs { get; private set; } = [];
    public ObservableCollection<LayoutDefinition> Layouts { get; } = [];
    public IReadOnlyList<RecentFileEntry> RecentProjects => UserSettings.RecentProjects;
    public IReadOnlyList<RecentFileEntry> RecentDrawings => UserSettings.RecentDrawings;

    [ObservableProperty] public partial ProjectTabViewModel? SelectedProjectTab { get; set; }
    [ObservableProperty] public partial DrawingTabViewModel? SelectedDrawingTab { get; set; }
    [ObservableProperty] public partial LayoutDefinition? SelectedLayout { get; set; }
    public string ActiveTool
    {
        get => Commands.IsPlacingGear ? "Gear" : Commands.IsPlacingHole ? "Hole" : Commands.Tool.ToString();
        set => SelectTool(value);
    }
    [ObservableProperty] public partial string StatusText { get; set; } = "Ready";
    [ObservableProperty] public partial string? WarningMessage { get; set; }
    [ObservableProperty] public partial string ProjectSummary { get; set; } = "No project open";
    [ObservableProperty] public partial int EntityCount { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection), nameof(ArraySummary))]
    public partial int SelectedEntityCount { get; set; }
    public bool HasSelection => SelectedEntityCount > 0;
    [ObservableProperty] public partial int ViewportRevision { get; set; }
    [ObservableProperty] public partial int LayoutRevision { get; set; }
    [ObservableProperty] public partial string CoordinateInputText { get; set; } = string.Empty;
    [ObservableProperty] public partial string SelectedRibbonTab { get; set; } = "File";

    public bool IsWelcomeVisible => SelectedProjectTab?.IsWelcome != false;
    public bool IsWorkspaceVisible => !IsWelcomeVisible;
    public bool HasProject => SelectedProjectTab?.Workspace is not null;
    public bool CanAddLayout => HasProject && SelectedDrawingTab is { IsStandalone: false };
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningMessage);
    public bool HasRecentProjects => RecentProjects.Count > 0;
    public bool HasRecentDrawings => RecentDrawings.Count > 0;
    public bool HasNoRecentItems => !HasRecentProjects && !HasRecentDrawings;
    public bool HasUnsavedWork => _dirtyProjectIds.Count > 0 || _dirtyStandaloneDrawings.Count > 0;
    private IEnumerable<ProjectTabViewModel> DirtyProjectTabs =>
        ProjectTabs.Where(tab => tab.Workspace is { } workspace && _dirtyProjectIds.Contains(workspace.Project.Id));

    public bool IsFileRibbonTab => SelectedRibbonTab == "File";
    public bool IsInsertRibbonTab => SelectedRibbonTab == "Insert";
    public bool IsAnnotateRibbonTab => SelectedRibbonTab == "Annotate";
    public bool IsModifyRibbonTab => SelectedRibbonTab == "Modify";
    public bool IsDraftingRibbonTab => SelectedRibbonTab == "Drafting";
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
    public bool CanGoBack => SelectedLayout is { } layout && ViewportHistory.For(layout).CanGoBack;
    public bool CanGoForward => SelectedLayout is { } layout && ViewportHistory.For(layout).CanGoForward;
    public string ZoomStatus => SelectedLayout is not { } layout ? "—" :
        layout.Zoom < .01 ? $"{layout.Zoom * 100:0.####}%" : $"{layout.Zoom:P0}";
    public string SaveToolTip => BuildShortcutToolTip("Save", KeyBindingDefaults.Save);

    public Func<string, Task<string?>>? RequestSvgPathAsync { get; set; }
    private bool _desktopLettering;
    internal void UseDesktopLettering()
    {
        _desktopLettering = true;
        var metrics = new DrawingTextMetrics(ActiveDrawing?.LetteringFont ?? FontFamilyName.DrawingDefault);
        metrics.ApplyTo(Commands);
    }

    public async Task<bool> ImportSvgAsync(string path)
    {
        var target = ActiveDrawing;
        var project = SelectedProjectTab;
        try
        {
            var result = await SvgDrawingImporter.ReadAsync(path, target?.Units);
            if (ActiveDrawing != target || SelectedProjectTab != project)
            {
                StatusText = "SVG import cancelled because the active drawing changed.";
                return false;
            }
            if (target is null)
                AddTemporaryTab(new DrawingDocument
                {
                    Name = result.Drawing.Name,
                    Units = result.Drawing.Units,
                    LetteringFont = result.Drawing.LetteringFont,
                    DimensionStyle = result.Drawing.DimensionStyle,
                    Layers = [new DrawingLayer()]
                });
            var edit = Commands.ImportGeometry(result.Drawing);
            if (!edit.Success)
            {
                StatusText = edit.Message;
                return false;
            }
            CoordinateInputText = "";
            StatusText = $"Imported {result.Drawing.Entities.Count} objects from {Path.GetFileName(path)} · unsaved";
            if (result.Warnings.Count > 0)
            {
                InspectionReport = string.Join(Environment.NewLine, result.Warnings);
                StatusText += " · " + string.Join(" ", result.Warnings);
            }
            return true;
        }
        catch (Exception exception)
        {
            StatusText = $"Could not import SVG: {exception.Message}";
            return false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasDrawing))]
    private async Task ExportSvgAsync()
    {
        if (ActiveDrawing is not { } drawing || RequestSvgPathAsync is null) return;
        try
        {
            if (!SvgDrawingExporter.HasPrintableGeometry(drawing))
            {
                StatusText = "No geometry on visible, printable layers to export.";
                return;
            }
            var name = ProjectStore.SafeFileName(drawing.Name) + SvgDrawingExporter.Extension;
            var path = await RequestSvgPathAsync(name);
            if (string.IsNullOrWhiteSpace(path) || ActiveDrawing != drawing)
            {
                StatusText = "SVG export cancelled.";
                return;
            }
            await SvgDrawingExporter.SaveAsync(path, drawing, Commands.MeasureTextInEms);
            StatusText = $"Exported {drawing.Name} to {Path.GetFileName(path)}";
        }
        catch (Exception exception) { StatusText = $"Could not export SVG: {exception.Message}"; }
    }

    partial void OnSelectedProjectTabChanged(ProjectTabViewModel? value)
    {
        RefreshWorkspace(value);
        WelcomeMessage = null;
        if (IsWelcomeVisible) ResetFileFilters();
        OnPropertyChanged(nameof(HasProject));
        OnPropertyChanged(nameof(ImportDrawingTip));
        OnPropertyChanged(nameof(CanAddLayout));
        OnPropertyChanged(nameof(IsWelcomeVisible));
        OnPropertyChanged(nameof(IsWorkspaceVisible));
        OnPropertyChanged(nameof(WindowTitle));
    }

    partial void OnSelectedDrawingTabChanged(DrawingTabViewModel? value)
    {
        Commands.SetDrawing(value?.Document);
        if (_desktopLettering) UseDesktopLettering();
        InspectionReport = null;
        ResetSelection();
        NotifyToolChanged();
        CoordinateInputText = string.Empty;
        EntityCount = value?.Document.Entities.Count ?? 0;
        RefreshLayers(value?.Document);
        SelectedLayout = null;
        Layouts.Clear();
        WarningMessage = null;
        if (value is not null)
        {
            if (SelectedProjectTab is { } tab && DrawingTabs.Contains(value)) tab.LastDrawing = value;
            var project = SelectedProjectTab?.Workspace?.Project;
            if (value.IsStandalone)
            {
                WarningMessage = DrawingAssociationInspector.Assess(value.Document, project?.Id).Message;
                Layouts.Add(value.Document.ModelLayout ?? value.LastLayout ?? new LayoutDefinition { ActiveDrawingId = value.Document.Id });
            }
            else if (project is not null)
                foreach (var layout in project.Layouts.Where(layout => layout.ActiveDrawingId == value.Document.Id))
                    Layouts.Add(layout);
            else
                Layouts.Add(value.LastLayout ?? new LayoutDefinition { ActiveDrawingId = value.Document.Id });
            SelectedLayout = value.LastLayout ?? Layouts.FirstOrDefault();
            StatusText = $"Drawing · {value.Document.Name}";
        }
        OnPropertyChanged(nameof(CanAddLayout));
        OnPropertyChanged(nameof(ActiveDrawing));
        ExportSvgCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(EraseToolTip));
        OnPropertyChanged(nameof(UnitSymbol));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    partial void OnWarningMessageChanged(string? value) => OnPropertyChanged(nameof(HasWarning));

    partial void OnSelectedRibbonTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsFileRibbonTab));
        OnPropertyChanged(nameof(IsInsertRibbonTab));
        OnPropertyChanged(nameof(IsAnnotateRibbonTab));
        OnPropertyChanged(nameof(IsModifyRibbonTab));
        OnPropertyChanged(nameof(IsDraftingRibbonTab));
        OnPropertyChanged(nameof(IsViewRibbonTab));
    }

    partial void OnSelectedLayoutChanged(LayoutDefinition? value)
    {
        Commands.Layout = value;
        if (value is not null && SelectedDrawingTab is { } tab) tab.LastLayout = value;
        RefreshViewportModules();
        RefreshLayoutState();
    }

    private DrawingLettering NewLettering => UserSettings.Preferences.Typography.Drawing;

    public async Task CreateProjectAsync(string directory, string name) =>
        await OpenWorkspaceAsync(await _store.CreateAsync(directory, name, lettering: NewLettering), $"Created {name}");

    public async Task CreateProjectInNewFolderAsync(string parent, string name, string firstDrawingName, ProjectSettings settings)
    {
        var workspace = await _store.CreateInNewFolderAsync(parent, name, firstDrawingName, settings, lettering: NewLettering);
        await OpenWorkspaceAsync(workspace, $"Created {workspace.Project.Name}");
    }

    public async Task OpenProjectAsync(string path)
    {
        var workspace = await _store.LoadProjectAsync(path);
        await OpenWorkspaceAsync(workspace, $"Opened {Path.GetFileName(path)}");
    }

    private (ProjectTabViewModel Project, DrawingTabViewModel Drawing)? FindOpenDrawing(string fullPath)
    {
        foreach (var projectTab in ProjectTabs)
        {
            var existing = projectTab.Drawings.FirstOrDefault(tab => string.Equals(tab.SourcePath, fullPath,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
            if (existing is not null) return (projectTab, existing);
        }
        return null;
    }

    public async Task OpenDrawingAsync(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (FindOpenDrawing(fullPath) is { } existing)
        {
            SelectedProjectTab = existing.Project;
            SelectedDrawingTab = existing.Drawing;
            return;
        }
        var drawing = await _store.LoadDrawingAsync(fullPath);
        if (!HasProject) SelectStandaloneWorkspace();
        await ShowStandaloneDrawingAsync(drawing, fullPath);
    }

    public string? NewDrawingPathError(string fullPath)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (ProjectTabs.Any(tab => tab.Drawings.Any(drawing => string.Equals(drawing.SourcePath, fullPath, comparison)) ||
            tab.Workspace is { } workspace && workspace.Project.Drawings.Any(reference =>
                string.Equals(Path.GetFullPath(reference.RelativePath, workspace.RootDirectory), fullPath, comparison))))
            return "An open drawing or project already uses this file. Choose a different name or folder.";
        return Path.Exists(fullPath) ? "This file already exists. Choose a different name or folder." : null;
    }

    public async Task CreateStandaloneDrawingAsync(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (NewDrawingPathError(fullPath) is { } error) throw new IOException(error);
        var drawing = await _store.CreateStandaloneDrawingAsync(fullPath, lettering: NewLettering);
        SelectStandaloneWorkspace();
        await ShowStandaloneDrawingAsync(drawing, fullPath);
    }

    private void SelectStandaloneWorkspace()
    {
        var looseTab = ProjectTabs.FirstOrDefault(tab => tab.IsLooseDrawings);
        if (looseTab is null)
        {
            looseTab = ProjectTabViewModel.CreateLooseDrawings();
            ProjectTabs.Add(looseTab);
        }
        SelectedProjectTab = looseTab;
    }

    private async Task ShowStandaloneDrawingAsync(DrawingDocument drawing, string fullPath)
    {
        var tab = new DrawingTabViewModel(drawing, fullPath, true);
        DrawingTabs.Add(tab);
        SelectedDrawingTab = tab;
        UserSettings.RememberDrawing(fullPath, drawing.Name);
        StatusText = HasWarning ? "Drawing opened outside its project" : $"Opened {drawing.Name}";
        try { await SaveRecentItemsAsync(); }
        catch (Exception exception) { StatusText = $"Opened {drawing.Name} but could not save recent files: {exception.Message}"; }
    }

    public Task SaveUserSettingsAsync() => _userSettingsStore.SaveAsync(UserSettings);

    public void SaveUserSettings() => _userSettingsStore.Save(UserSettings);

    private void ApplyHistoryLimits()
    {
        _store.HistoryLimit = UserSettings.Preferences.HistoryCount;
        _store.HistoryByteLimit = UserSettings.Preferences.HistoryMiB * 1024L * 1024;
    }

    public Task UpdateKeyBindingsAsync(IReadOnlyDictionary<string, string> keyBindings) =>
        UpdateSettingsAsync(keyBindings, UserSettings.Preferences);

    internal async Task UpdateSettingsAsync(IReadOnlyDictionary<string, string> keyBindings, UserPreferences preferences)
    {
        // Normalization trims recent lists. Keep the live lists intact until the write succeeds.
        var pending = new UserSettings
        {
            Preferences = preferences,
            KeyBindings = new Dictionary<string, string>(keyBindings, StringComparer.OrdinalIgnoreCase),
            RecentProjects = [.. UserSettings.RecentProjects],
            RecentDrawings = [.. UserSettings.RecentDrawings],
            Window = UserSettings.Window,
            PrintPresets = UserSettings.PrintPresets,
            DrawingTemplates = UserSettings.DrawingTemplates,
            DefaultDrawingTemplate = UserSettings.DefaultDrawingTemplate,
            ProjectViews = UserSettings.ProjectViews
        };
        await _userSettingsStore.SaveAsync(pending);
        UserSettings.KeyBindings = pending.KeyBindings;
        UserSettings.Preferences = pending.Preferences;
        ApplyHistoryLimits();
        UserSettings.RecentProjects = pending.RecentProjects;
        UserSettings.RecentDrawings = pending.RecentDrawings;
        RefreshRecentItems();
        Commands.ArcOrder = ArcOrder;
        OnPropertyChanged(nameof(ArcOrder));
        OnPropertyChanged(nameof(IsArcEndSecond));
        OnPropertyChanged(nameof(SaveToolTip));
        OnPropertyChanged(nameof(UndoToolTip));
        OnPropertyChanged(nameof(RedoToolTip));
        ToolTips = BuildToolTips();
        OnPropertyChanged(nameof(ToolTips));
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
                if (!await SaveStandaloneDrawingAsync(tab)) return false;

            if (HasUnsavedWork) return false;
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
        var tab = ProjectTabs.Single(t => t.Workspace == workspace);
        var version = tab.EditVersion;
        await _store.SaveAsync(workspace);
        foreach (var drawing in tab.Drawings) drawing.NotifyRevisionChanged();
        if (tab.EditVersion != version)
            throw new InvalidOperationException("The project changed while saving. Save again to include the latest edits.");
        _dirtyProjectIds.Remove(workspace.Project.Id);
        workspace.RequiresExplicitSave = false;
        RemoveRecovery(tab.RecoveryKey, tab.Title);
    }

    [RelayCommand]
    private void SelectRibbonTab(string? tab)
    {
        if (tab is "File" or "Insert" or "Annotate" or "Modify" or "Drafting" or "View") SelectedRibbonTab = tab;
    }

    public void NotifyViewportChanged()
    {
        if (SelectedLayout is null) return;
        if (SelectedDrawingTab is { IsStandalone: false } && SelectedProjectTab?.Workspace?.Project is { } project)
            UserSettings.RememberProjectView(project.Id, SelectedLayout.Id, SelectedLayout.Zoom, SelectedLayout.Pan);
        NotifyViewState();
        StatusText = $"View updated · {ZoomStatus} zoom";
    }

    private void NotifyViewState()
    {
        OnPropertyChanged(nameof(ZoomStatus));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
    }

    [RelayCommand]
    private Task SaveAsync() => SaveActiveAsync();

    internal async Task<bool> SaveActiveAsync()
    {
        if (SelectedDrawingTab is { IsStandalone: true } standaloneTab)
            return await SaveStandaloneDrawingAsync(standaloneTab);

        if (SelectedProjectTab?.Workspace is not { } workspace)
        {
            StatusText = "Open a project before saving";
            return false;
        }

        try { await SaveProjectAsync(workspace); }
        catch (Exception exception)
        {
            StatusText = $"Could not save {workspace.Project.Name}: {exception.Message}";
            return false;
        }
        NotifyUnsavedWorkChanged();
        StatusText = $"Saved revision {workspace.Project.Revision} at {DateTime.Now:t}";
        if (SelectedProjectTab?.Workspace == workspace) ProjectSummary = BuildSummary(workspace);
        return true;
    }

    internal Func<string, Task<bool?>>? ConfirmRestoredProjectCloseAsync { get; set; }

    [RelayCommand]
    private async Task CloseProjectTabAsync(ProjectTabViewModel? tab)
    {
        if (tab?.Workspace is not { } workspace || !ProjectTabs.Contains(tab)) return;

        try
        {
            var save = true;
            if (workspace.RequiresExplicitSave)
            {
                if (ConfirmRestoredProjectCloseAsync == null ||
                    await ConfirmRestoredProjectCloseAsync(tab.Title) is not { } confirmed) return;
                save = confirmed;
            }
            if (save) await SaveProjectAsync(workspace);
            else
            {
                _dirtyProjectIds.Remove(workspace.Project.Id);
                RemoveRecovery(tab.RecoveryKey, tab.Title);
            }
            NotifyUnsavedWorkChanged();
            foreach (var drawing in workspace.Drawings.Values)
                Commands.ClearHistory(drawing.Id);

            var wasSelected = ReferenceEquals(SelectedProjectTab, tab);
            var tabIndex = ProjectTabs.IndexOf(tab);
            ProjectTabs.Remove(tab);
            if (wasSelected)
                SelectedProjectTab = ProjectTabs[Math.Max(0, tabIndex - 1)];
            StatusText = save ? $"Saved and closed {tab.Title}" : $"Closed {tab.Title} without saving";
        }
        catch (Exception exception)
        {
            StatusText = $"Could not close {tab.Title}: {exception.Message}";
        }
    }

    public bool AddDrawing(string name)
    {
        if (SelectedProjectTab?.Workspace is not { } workspace) return false;
        if (workspace.DrawingNameError(name) is { } error)
        {
            StatusText = error;
            return false;
        }

        ShowNewProjectDrawing(workspace, workspace.AddDrawing(name, NewLettering), "Added");
        return true;
    }

    public async Task<bool> ImportDrawingAsync(string path)
    {
        if (SelectedProjectTab?.Workspace is not { } workspace)
        {
            StatusText = "Open a project before importing a drawing.";
            return false;
        }

        DrawingDocument drawing;
        try
        {
            if (!string.Equals(Path.GetExtension(path), ProjectStore.DrawingExtension, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Choose a {ProjectStore.DrawingExtension} file.");
            var fullPath = Path.GetFullPath(path);
            var source = FindOpenDrawing(fullPath)?.Drawing.Document ?? await _store.LoadDrawingAsync(fullPath);
            if (SelectedProjectTab?.Workspace != workspace)
            {
                StatusText = "Import cancelled because the active project changed.";
                return false;
            }
            drawing = workspace.ImportDrawing(source, DrawingTabs.Where(tab => tab.IsStandalone).Select(tab => tab.Name));
        }
        catch (Exception exception)
        {
            StatusText = $"Could not import drawing: {exception.Message}";
            return false;
        }

        ShowNewProjectDrawing(workspace, drawing, "Imported");
        return true;
    }

    private void ShowNewProjectDrawing(ProjectWorkspace workspace, DrawingDocument drawing, string action)
    {
        var tab = new DrawingTabViewModel(workspace, workspace.Project.Drawings[^1], drawing);
        DrawingTabs.Add(tab);
        SelectedDrawingTab = tab;
        MarkActiveWorkDirty();
        ProjectSummary = BuildSummary(workspace);
        StatusText = $"{action} {drawing.Name} to {workspace.Project.Name} · unsaved";
    }

    [RelayCommand]
    private void AddLayout()
    {
        var workspace = SelectedProjectTab?.Workspace;
        if (workspace is null || !CanAddLayout) return;
        var layout = new LayoutDefinition
        {
            Name = $"Layout {Layouts.Count}",
            ActiveDrawingId = ActiveDrawing?.Id,
            ShowLineWeights = SelectedLayout?.ShowLineWeights ?? true,
            ScaleLineWeights = SelectedLayout?.ScaleLineWeights ?? false,
            ShowMinorGrid = SelectedLayout?.ShowMinorGrid ?? true,
            GridOpacity = SelectedLayout?.GridOpacity ?? .2,
            ShowGrid = SelectedLayout?.ShowGrid ?? true,
            SnappingAidsEnabled = SelectedLayout?.SnappingAidsEnabled ?? true,
            SnapToGrid = SelectedLayout?.SnapToGrid ?? true,
            SnapToObjects = SelectedLayout?.SnapToObjects ?? true,
            ObjectSnaps = SelectedLayout?.ObjectSnaps ??
                (ObjectSnapMode.Endpoint | ObjectSnapMode.Midpoint | ObjectSnapMode.Center |
                 ObjectSnapMode.Intersection | ObjectSnapMode.Quadrant),
            GridSpacing = SelectedLayout?.GridSpacing ?? 25,
            PolarIncrementDegrees = SelectedLayout?.PolarIncrementDegrees ?? 45,
            TrackingPlane = SelectedLayout?.TrackingPlane ?? OrthoPlane.Standard,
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
    private void DismissWarning() => WarningMessage = null;

    private async Task OpenWorkspaceAsync(ProjectWorkspace workspace, string status)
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
        try
        {
            await SaveRecentItemsAsync();
            StatusText = status;
        }
        catch (Exception exception) { StatusText = $"{status} but could not save recent files: {exception.Message}"; }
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

    private void RefreshWorkspace(ProjectTabViewModel? tab)
    {
        SelectedDrawingTab = null;
        DrawingTabs = tab?.Drawings ?? [];
        OnPropertyChanged(nameof(DrawingTabs));
        SelectedDrawingTab = tab?.LastDrawing ?? DrawingTabs.FirstOrDefault();
        ProjectSummary = tab?.Workspace is { } workspace ? BuildSummary(workspace) :
            tab?.IsLooseDrawings == true ? "Opened independently from a project" : "No project open";
    }

    private void MarkActiveWorkDirty()
    {
        if (SelectedDrawingTab is { IsStandalone: true } standaloneTab)
        {
            standaloneTab.MarkDirty();
            _dirtyStandaloneDrawings[standaloneTab.Document.Id] = standaloneTab;
        }
        else if (SelectedProjectTab?.Workspace is { } workspace)
        {
            SelectedProjectTab.EditVersion++;
            _dirtyProjectIds.Add(workspace.Project.Id);
        }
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

    private static string BuildSummary(ProjectWorkspace workspace)
    {
        var drawings = workspace.Project.Drawings.Count;
        var layouts = workspace.Project.Layouts.Count;
        return $"{drawings} {(drawings == 1 ? "drawing" : "drawings")} · {layouts} {(layouts == 1 ? "layout" : "layouts")} · revision {workspace.Project.Revision}";
    }

    private string BuildShortcutToolTip(string label, string actionId)
    {
        var gesture = UserSettings.KeyBindings.GetValueOrDefault(actionId, string.Empty);
        return string.IsNullOrWhiteSpace(gesture) ? label : $"{label} ({gesture})";
    }
}
