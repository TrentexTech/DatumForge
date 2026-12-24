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
        RefreshProperties(keepVertex: true);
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
        Commands.CreateLayer($"Layer {number}");
    }

    public bool DeleteLayer(LayerItemViewModel item, LayerItemViewModel? destination = null, bool deleteObjects = false)
    {
        if (!Layers.Contains(item) || (destination is not null && !Layers.Contains(destination))) return false;
        return Commands.DeleteLayer(item.Layer.Id, destination?.Layer.Id, deleteObjects).Success;
    }

    public void MoveSelectionToLayer(LayerItemViewModel destination)
    {
        if (HasSelection && Layers.Contains(destination)) Commands.MoveSelectionToLayer(destination.Layer.Id);
    }

    private void ActivateLayer(LayerItemViewModel item)
    {
        if (item != ActiveLayer && Layers.Contains(item)) Commands.SetCurrentLayer(item.Layer.Id);
    }

    private void LayersChanged()
    {
        if (ActiveDrawing is not { } drawing) return;
        if (drawing.Layers.Count > Layers.Count)
        {
            Layers.Add(new LayerItemViewModel(drawing.Layers[^1], OnLayerChanged, ActivateLayer));
            OnPropertyChanged(nameof(HasMultipleLayers));
        }
        SyncActiveLayer();
        MarkActiveWorkDirty();
    }

    private void OnLayerChanged()
    {
        var previous = ActiveLayer;
        SyncActiveLayer();
        ResetSelection();
        MarkActiveWorkDirty();
        ViewportRevision++;
        RedoCommand.NotifyCanExecuteChanged();
        if (ActiveLayer != previous)
            StatusText = ActiveLayer is null ? "Show or unlock a layer to draw" : $"Drawing on {ActiveLayer.Name}";
    }
}
