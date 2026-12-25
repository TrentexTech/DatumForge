using Avalonia;
using Avalonia.Controls;

namespace DatumForge.App.Controls;

/// <summary>Shares a field's visible validation message with assistive technology and styling.</summary>
public sealed class Field : AvaloniaObject
{
    public static readonly AttachedProperty<string?> ErrorProperty =
        AvaloniaProperty.RegisterAttached<Field, Control, string?>("Error");

    static Field()
    {
        ErrorProperty.Changed.AddClassHandler<Control>((control, _) =>
            control.Classes.Set("invalid", !string.IsNullOrEmpty(GetError(control))));
    }

    public static string? GetError(Control control) => control.GetValue(ErrorProperty);
    public static void SetError(Control control, string? value) => control.SetValue(ErrorProperty, value);
}
