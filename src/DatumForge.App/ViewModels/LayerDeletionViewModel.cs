using CommunityToolkit.Mvvm.ComponentModel;

namespace DatumForge.App.ViewModels;

public partial class LayerDeletionViewModel : ViewModelBase
{
    private readonly MainViewModel _owner;
    private readonly int _objectCount;

    public LayerDeletionViewModel(MainViewModel owner, LayerItemViewModel source)
    {
        _owner = owner;
        Source = source;
        _objectCount = owner.ActiveDrawing!.Entities.Count(entity => entity.LayerId == source.Layer.Id);
        Destinations = owner.Layers.Where(item => item != source && item.IsEditable).ToArray();
        Destination = Destinations.FirstOrDefault(item => item.IsActive) ?? Destinations.FirstOrDefault();
    }

    public LayerItemViewModel Source { get; }
    public IReadOnlyList<LayerItemViewModel> Destinations { get; }
    public bool HasObjects => _objectCount > 0;
    public bool HasDestination => Destinations.Count > 0;
    public string Summary => _objectCount switch
    {
        0 => "This layer is empty.",
        1 => "This layer contains 1 object.",
        _ => $"This layer contains {_objectCount} objects."
    };

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanConfirm))]
    public partial LayerItemViewModel? Destination { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanConfirm), nameof(ConfirmLabel))]
    public partial bool DeleteObjects { get; set; }

    public bool CanConfirm => !HasObjects || DeleteObjects || Destination is not null;
    public string ConfirmLabel => !HasObjects ? "Delete layer" :
        DeleteObjects ? "Delete layer and objects" : "Move objects and delete layer";

    public bool TryDelete()
    {
        if (!CanConfirm || _owner.ActiveDrawing?.Entities.Count(entity => entity.LayerId == Source.Layer.Id) != _objectCount)
            return false;
        return _owner.DeleteLayer(Source, HasObjects && !DeleteObjects ? Destination : null, DeleteObjects);
    }
}
