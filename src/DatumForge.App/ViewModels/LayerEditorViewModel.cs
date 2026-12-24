using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.ViewModels;

public partial class LayerEditorViewModel : ViewModelBase
{
    private readonly MainViewModel _owner;
    private readonly LayerItemViewModel _item;

    public LayerEditorViewModel(MainViewModel owner, LayerItemViewModel item)
    {
        _owner = owner;
        _item = item;
        Name = item.Name;
        ColorText = item.Color;
        LineType = item.Layer.LineType;
        WeightText = item.Layer.LineWeightMm.ToString(CultureInfo.CurrentCulture);
    }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Error))]
    public partial string? Name { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Error), nameof(PreviewColor))]
    public partial string? ColorText { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Error), nameof(PreviewWeight))]
    public partial string? WeightText { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Error))]
    public partial CadLineType LineType { get; set; }

    public IReadOnlyList<CadLineType> LineTypes { get; } = Enum.GetValues<CadLineType>();
    public Color PreviewColor => ParsedColor ?? Colors.Transparent;
    public double PreviewWeight => ParsedWeight ?? 0;
    private string TrimmedName => Name?.Trim() ?? "";

    private Color? ParsedColor
    {
        get
        {
            var text = ColorText?.Trim() ?? "";
            if (text == _item.Color && Color.TryParse(text, out var existing)) return existing;
            if (!text.StartsWith('#')) text = "#" + text;
            return text.Length == 7 && Color.TryParse(text, out var color) ? color : null;
        }
    }

    private double? ParsedWeight
    {
        get
        {
            var text = WeightText?.Trim().Replace(',', '.');
            if (!double.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                    CultureInfo.InvariantCulture, out var weight) || !(weight > 0)) return null;
            // The renderer uses single-precision stroke widths, including at maximum zoom.
            return float.IsFinite((float)(weight * 3 * ViewportNavigation.MaximumZoom)) ? weight : null;
        }
    }

    public string? Error
    {
        get
        {
            if (!_owner.Layers.Contains(_item)) return "This layer is no longer in the active drawing.";
            var name = TrimmedName;
            if (name.Length == 0) return "Enter a layer name.";
            if (name != _item.Name && _owner.Layers.Any(other =>
                other != _item && string.Equals(other.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
                return "Another layer already has that name.";
            if (ParsedColor is null) return "Enter a six-digit color such as #36B58A.";
            if (!Enum.IsDefined(LineType)) return "Choose a line type.";
            if (ParsedWeight is null) return "Enter a valid positive line weight in millimeters.";
            return null;
        }
    }

    public bool TryApply()
    {
        if (Error is not null) return false;
        var color = PreviewColor;
        var hex = Color.TryParse(_item.Color, out var original) && original == color
            ? _item.Color
            : $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        _owner.UpdateLayerProperties(_item, TrimmedName, hex, LineType, PreviewWeight);
        return true;
    }
}
