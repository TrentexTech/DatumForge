using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Models;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    public ObservableCollection<ViewportModuleItemViewModel> ViewportModules { get; } = [];

    public bool CanAddLayersModule => CanAddViewportModule(ViewportModuleKind.Layers);
    public bool CanAddViewerModule => CanAddViewportModule(ViewportModuleKind.Viewer);
    public bool CanAddPropertiesModule => CanAddViewportModule(ViewportModuleKind.Properties);

    [RelayCommand]
    private void AddViewportModule(string? kindName)
    {
        if (SelectedLayout is null || !Enum.TryParse<ViewportModuleKind>(kindName, true, out var kind) || !CanAddViewportModule(kind))
            return;

        var definition = new ViewportModuleDefinition { Kind = kind, Size = ViewportModuleDefinition.DefaultSize(kind) };
        SelectedLayout.ViewportModules.Add(definition);
        ViewportModules.Add(new ViewportModuleItemViewModel(this, definition));
        if (kind == ViewportModuleKind.Properties) RefreshProperties();
        UpdateViewportModulePositions();
        NotifyViewportModuleAvailabilityChanged();
        MarkActiveWorkDirty();
        StatusText = $"Added {kind} module to {SelectedLayout.Name}";
    }

    [RelayCommand]
    private void RemoveViewportModule(ViewportModuleItemViewModel? module)
    {
        if (SelectedLayout is null || module is null || !ViewportModules.Remove(module)) return;
        SelectedLayout.ViewportModules.Remove(module.Definition);
        if (module.IsProperties) PropertyEditor = null;
        UpdateViewportModulePositions();
        NotifyViewportModuleAvailabilityChanged();
        MarkActiveWorkDirty();
        StatusText = $"Removed {module.Title} module from {SelectedLayout.Name}";
    }

    [RelayCommand]
    private void MoveViewportModuleLeft(ViewportModuleItemViewModel? module) => MoveViewportModule(module, -1);

    [RelayCommand]
    private void MoveViewportModuleRight(ViewportModuleItemViewModel? module) => MoveViewportModule(module, 1);

    public void PersistViewportModuleSizes(IEnumerable<(ViewportModuleItemViewModel Module, double Size)> sizes)
    {
        if (SelectedLayout is null) return;
        var changed = false;
        foreach (var (module, size) in sizes)
        {
            var minimum = module.IsViewer ? 320 : 160;
            var normalized = Math.Clamp(size, minimum, 1600);
            if (Math.Abs(module.Definition.Size - normalized) < 0.5) continue;
            module.Definition.Size = normalized;
            changed = true;
        }

        if (!changed) return;
        MarkActiveWorkDirty();
        StatusText = $"Resized modules in {SelectedLayout.Name}";
    }

    private void RefreshViewportModules()
    {
        PropertyEditor = null;
        ViewportModules.Clear();
        if (SelectedLayout is not { } layout)
        {
            NotifyViewportModuleAvailabilityChanged();
            return;
        }

        layout.NormalizeViewportModules();
        foreach (var definition in layout.ViewportModules)
            ViewportModules.Add(new ViewportModuleItemViewModel(this, definition));
        RefreshProperties();
        UpdateViewportModulePositions();
        NotifyViewportModuleAvailabilityChanged();
    }

    private bool CanAddViewportModule(ViewportModuleKind kind) =>
        SelectedLayout is not null && ViewportModules.All(module => module.Definition.Kind != kind);

    private void MoveViewportModule(ViewportModuleItemViewModel? module, int offset)
    {
        if (SelectedLayout is null || module is null) return;
        var currentIndex = ViewportModules.IndexOf(module);
        var targetIndex = currentIndex + offset;
        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= ViewportModules.Count) return;

        ViewportModules.Move(currentIndex, targetIndex);
        SelectedLayout.ViewportModules.RemoveAt(currentIndex);
        SelectedLayout.ViewportModules.Insert(targetIndex, module.Definition);
        UpdateViewportModulePositions();
        MarkActiveWorkDirty();
        StatusText = $"Moved {module.Title} module in {SelectedLayout.Name}";
    }

    private void UpdateViewportModulePositions()
    {
        for (var index = 0; index < ViewportModules.Count; index++)
            ViewportModules[index].UpdatePosition(index, ViewportModules.Count);
    }

    private void NotifyViewportModuleAvailabilityChanged()
    {
        OnPropertyChanged(nameof(CanAddLayersModule));
        OnPropertyChanged(nameof(CanAddViewerModule));
        OnPropertyChanged(nameof(CanAddPropertiesModule));
        OnPropertyChanged(nameof(AddLayersTip));
        OnPropertyChanged(nameof(AddViewerTip));
        OnPropertyChanged(nameof(AddPropertiesTip));
    }
}

public sealed class ViewportModuleItemViewModel : ViewModelBase
{
    public ViewportModuleItemViewModel(MainViewModel owner, ViewportModuleDefinition definition)
    {
        Owner = owner;
        Definition = definition;
    }

    public MainViewModel Owner { get; }
    public ViewportModuleDefinition Definition { get; }
    public string Title => Definition.Kind.ToString().ToUpperInvariant();
    public bool IsLayers => Definition.Kind == ViewportModuleKind.Layers;
    public bool IsViewer => Definition.Kind == ViewportModuleKind.Viewer;
    public bool IsProperties => Definition.Kind == ViewportModuleKind.Properties;
    public bool CanMoveLeft { get; private set; }
    public bool CanMoveRight { get; private set; }

    public void UpdatePosition(int index, int count)
    {
        CanMoveLeft = index > 0;
        CanMoveRight = index < count - 1;
        OnPropertyChanged(nameof(CanMoveLeft));
        OnPropertyChanged(nameof(CanMoveRight));
    }
}
