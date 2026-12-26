using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace DatumForge.App.Controls;

// Keep the native hover timer and popup positioning. Keyboard navigation uses the same tip.
internal sealed class ToolTipInteraction
{
    private Control? _active;
    private bool _pointerDown;

    private static ToolTipInteraction? Current => (Application.Current as App)?.Tips;

    public static void Register()
    {
        ToolTip.IsOpenProperty.Changed.AddClassHandler<Control>((target, change) =>
            Current?.Track(target, change.NewValue is true));
        InputElement.GotFocusEvent.AddClassHandler<Control>((target, e) =>
        {
            if (e.Source == target && e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional
                && ToolTip.GetTip(target) is not null && !HasPopup(target) && !RepeatsLabel(target))
                ToolTip.SetIsOpen(target, true);
        });
        InputElement.LostFocusEvent.AddClassHandler<Control>((target, e) =>
        {
            if (e.Source == target && Current?._active == target && !target.IsPointerOver)
                ToolTip.SetIsOpen(target, false);
        });
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((root, e) =>
        {
            if (Current?._active is not { } target || TopLevel.GetTopLevel(target) != root) return;
            ToolTip.SetIsOpen(target, false);
            if (e.Key == Key.Escape) e.Handled = true;
        }, RoutingStrategies.Tunnel);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) =>
        {
            if (Current is not { } tips) return;
            tips._pointerDown = true;
            tips.Dismiss();
        }, RoutingStrategies.Tunnel);
        InputElement.PointerReleasedEvent.AddClassHandler<TopLevel>((_, _) =>
        {
            if (Current is { } tips) tips._pointerDown = false;
        }, RoutingStrategies.Tunnel);
        InputElement.PointerCaptureLostEvent.AddClassHandler<Control>((_, e) =>
        {
            if (e.Pointer.Captured is null && Current is { } tips) tips._pointerDown = false;
        });
        ToolTip.ToolTipOpeningEvent.AddClassHandler<Control>((target, e) =>
        {
            if (Current?._pointerDown == true || HasPopup(target) || RepeatsLabel(target)) e.Cancel = true;
        }, RoutingStrategies.Direct | RoutingStrategies.Bubble);
    }

    private static bool RepeatsLabel(Control target) =>
        target is Button { Content: TextBlock label } && Equals(ToolTip.GetTip(target), label.Text) &&
        label.Bounds.Width > 0 && !label.TextLayout.TextLines.Any(line => line.HasCollapsed);

    private static bool HasPopup(Control target) => target is Button { Flyout.IsOpen: true }
        || target.ContextFlyout?.IsOpen == true || target.ContextMenu?.IsOpen == true;

    private void Track(Control target, bool open)
    {
        if (open)
        {
            if (_active != target) Dismiss();
            _active = target;
        }
        else if (_active == target) _active = null;
    }

    private void Dismiss()
    {
        if (_active is { } target) ToolTip.SetIsOpen(target, false);
    }
}
