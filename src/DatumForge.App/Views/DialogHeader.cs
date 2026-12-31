using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DatumForge.App.Views;

/// <summary>Hosts the title and optional context without taking them out of the dialog's name scope.</summary>
public sealed class DialogHeader : ContentControl
{
    public static readonly StyledProperty<Geometry?> IconProperty =
        AvaloniaProperty.Register<DialogHeader, Geometry?>(nameof(Icon));

    public Geometry? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }
}
