using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DatumForge.App.Controls;

public sealed class WorkspaceTabStrip : ListBox
{
    protected override Type StyleKeyOverride => typeof(ListBox);

    public WorkspaceTabStrip()
    {
        AddHandler(ScrollViewer.ScrollChangedEvent, OnScrollChanged);
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey)
    {
        var container = base.CreateContainerForItemOverride(item, index, recycleKey);
        ToolTip.AddToolTipOpeningHandler(container, OnTabTipOpening);
        return container;
    }

    private static void OnTabTipOpening(object? sender, CancelRoutedEventArgs e)
    {
        if (sender is not ListBoxItem item || e.Source != item) return;
        var label = item.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("tab-label"));
        // A dirty tab also explains its unsaved mark, even when the name fits.
        if (label is null || !Equals(label.Text, ToolTip.GetTip(item)) ||
            label.TextLayout.TextLines.Any(line => line.HasCollapsed)) return;
        // A tab can also be partly outside the strip after scrolling.
        if (item.FindAncestorOfType<ScrollViewer>() is { } scroll && label.TranslatePoint(default, scroll) is { } origin &&
            origin.X >= 0 && origin.X + label.Bounds.Width <= scroll.Viewport.Width)
            e.Cancel = true;
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroll) return;
        // Compare with the whole strip so the arrows disappear as soon as the tabs fit.
        PseudoClasses.Set(":overflow", scroll.Extent.Width > Bounds.Width);
        PseudoClasses.Set(":at-start", scroll.Offset.X <= 0);
        PseudoClasses.Set(":at-end", scroll.Offset.X >= scroll.ScrollBarMaximum.X);

        // A narrower window or a new unsaved mark can push the close button out of reach.
        // Defer scrolling so the new offset raises its own ScrollChanged notification.
        if ((e.ViewportDelta.X < 0 || e.ExtentDelta.X > 0) && SelectedIndex >= 0)
            Dispatcher.UIThread.Post(() =>
            {
                if (SelectedIndex >= 0) ContainerFromIndex(SelectedIndex)?.BringIntoView();
            }, DispatcherPriority.Loaded);
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Delta.X != 0 || e.Delta.Y == 0 ||
            Scroll is not ScrollViewer scroll || scroll.ScrollBarMaximum.X <= 0) return;
        scroll.Offset = new Vector(scroll.Offset.X - e.Delta.Y * 80, 0);
        e.Handled = true;
    }
}
