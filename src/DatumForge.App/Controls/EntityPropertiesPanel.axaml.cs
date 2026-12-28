using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DatumForge.App.ViewModels;

namespace DatumForge.App.Controls;

public partial class EntityPropertiesPanel : UserControl
{
    public EntityPropertiesPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, EditorKeyDown, RoutingStrategies.Tunnel);
    }

    private void Fields_OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        // The pending-edit footer can reduce the viewport after the field already has focus.
        if (e.NewSize.Height >= e.PreviousSize.Height || sender is not ScrollViewer scroll) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (scroll.IsKeyboardFocusWithin && TopLevel.GetTopLevel(scroll)?.FocusManager?.GetFocusedElement() is Control field)
                field.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    private void EditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not EntityPropertiesViewModel editor || LayerPicker.IsDropDownOpen || TextAnchorPicker.IsDropDownOpen) return;
        if (e.Key == Key.Escape) editor.Cancel();
        else if (e.Key == Key.Enter && (e.Source is TextBox || (LayerPicker.IsFocused || TextAnchorPicker.IsFocused) && editor.Pending)) editor.Apply();
        else return;
        e.Handled = true;
    }
}
