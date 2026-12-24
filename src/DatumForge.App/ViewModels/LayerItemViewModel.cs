using DatumForge.Core.Models;

namespace DatumForge.App.ViewModels;

public class LayerItemViewModel : ViewModelBase
{
    private readonly Action? _onChanged;

    public LayerItemViewModel(DrawingLayer layer, Action? onChanged = null)
    {
        Layer = layer;
        _onChanged = onChanged;
    }

    public DrawingLayer Layer { get; }
    public string Name => Layer.Name;
    public string Color => Layer.Color;
    public string LineType => Layer.LineType.ToString();
    public string LineWeight => $"{Layer.LineWeightMm:0.00} mm";
    public string Opacity => $"{Layer.Opacity:P0}";

    public bool IsVisible
    {
        get => Layer.IsVisible;
        set
        {
            if (SetProperty(Layer.IsVisible, value, Layer, static (layer, enabled) => layer.IsVisible = enabled))
                _onChanged?.Invoke();
        }
    }

    public bool IsLocked
    {
        get => Layer.IsLocked;
        set
        {
            if (SetProperty(Layer.IsLocked, value, Layer, static (layer, enabled) => layer.IsLocked = enabled))
                _onChanged?.Invoke();
        }
    }
}
