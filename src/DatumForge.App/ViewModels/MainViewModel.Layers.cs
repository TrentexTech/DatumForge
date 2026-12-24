using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Models;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    public ObservableCollection<LayerItemViewModel> Layers { get; } = [];
    public LayerItemViewModel? ActiveLayer { get; private set; }
    public bool HasDrawing => ActiveDrawing is not null;
    public bool HasMultipleLayers => Layers.Count > 1;
    [ObservableProperty] public partial int LayerStyleRevision { get; set; }

    internal void UpdateLayerProperties(LayerItemViewModel item, string name, string color, CadLineType lineType, double weight)
    {
        var layer = item.Layer;
        if (layer.Name == name && layer.Color == color && layer.LineType == lineType && layer.LineWeightMm == weight) return;

        item.UpdateProperties(name, color, lineType, weight);
        MarkActiveWorkDirty();
        // A style change only needs a repaint. Geometry revisions also reset selection.
        LayerStyleRevision++;
        StatusText = $"Updated layer {name}";
    }

    private void RefreshLayers(DrawingDocument? drawing)
    {
        Layers.Clear();
        if (drawing is not null)
            foreach (var layer in drawing.Layers)
                Layers.Add(new LayerItemViewModel(layer, OnLayerChanged, ActivateLayer));
        SyncActiveLayer();
        OnPropertyChanged(nameof(HasDrawing));
        OnPropertyChanged(nameof(HasMultipleLayers));
    }

    private void SyncActiveLayer()
    {
        var current = ActiveDrawing?.GetActiveLayer();
        if (ActiveDrawing is { } drawing) drawing.ActiveLayerId = current?.Id;
        var next = current is null ? null : Layers.First(item => item.Layer == current);
        if (ActiveLayer == next) return;
        if (ActiveLayer is not null) ActiveLayer.IsActive = false;
        ActiveLayer = next;
        if (ActiveLayer is not null) ActiveLayer.IsActive = true;
        OnPropertyChanged(nameof(ActiveLayer));
    }

    [RelayCommand]
    private void AddLayer()
    {
        if (ActiveDrawing is not { } drawing) return;
        var number = drawing.Layers.Count;
        while (drawing.Layers.Any(l => string.Equals(l.Name, $"Layer {number}", StringComparison.OrdinalIgnoreCase)))
            number++;
        var layer = new DrawingLayer { Name = $"Layer {number}" };
        drawing.Layers.Add(layer);
        var item = new LayerItemViewModel(layer, OnLayerChanged, ActivateLayer);
        Layers.Add(item);
        OnPropertyChanged(nameof(HasMultipleLayers));
        ActivateLayer(item);
    }

    public bool DeleteLayer(LayerItemViewModel item, LayerItemViewModel? destination = null, bool deleteObjects = false)
    {
        if (ActiveDrawing is not { } drawing || !Layers.Contains(item) ||
            (destination is not null && !Layers.Contains(destination)) ||
            !_editJournal.DeleteLayer(drawing, item.Layer.Id, destination?.Layer.Id, deleteObjects)) return false;

        ActiveTool = "Select";
        ResetSelection();
        NotifyDrawingChanged($"Deleted layer {item.Name}");
        return true;
    }

    public void MoveSelectionToLayer(LayerItemViewModel destination)
    {
        if (ActiveDrawing is not { } drawing || !HasSelection || !Layers.Contains(destination)) return;
        if (!destination.IsEditable)
        {
            StatusText = "Choose a visible, unlocked destination layer";
            return;
        }

        var moved = _editJournal.MoveToLayer(drawing, _selectedEntityIds, destination.Layer.Id);
        if (moved == 0)
        {
            StatusText = $"Selection is locked or already on {destination.Name}";
            return;
        }

        var unchanged = SelectedEntityCount - moved;
        ActiveTool = "Select";
        ResetSelection();
        var status = $"Moved {moved} {(moved == 1 ? "object" : "objects")} to {destination.Name}";
        NotifyDrawingChanged(unchanged == 0 ? status : $"{status} · {unchanged} unchanged");
    }

    private void ActivateLayer(LayerItemViewModel item)
    {
        if (ActiveDrawing is not { } drawing || item == ActiveLayer || !Layers.Contains(item) ||
            !item.IsEditable) return;
        drawing.ActiveLayerId = item.Layer.Id;
        SyncActiveLayer();
        MarkActiveWorkDirty();
        StatusText = $"Drawing on {item.Name}";
    }

    private void OnLayerChanged()
    {
        var previous = ActiveLayer;
        SyncActiveLayer();
        MarkActiveWorkDirty();
        ViewportRevision++;
        RedoCommand.NotifyCanExecuteChanged();
        if (ActiveLayer != previous)
            StatusText = ActiveLayer is null ? "Show or unlock a layer to draw" : $"Drawing on {ActiveLayer.Name}";
    }
}
