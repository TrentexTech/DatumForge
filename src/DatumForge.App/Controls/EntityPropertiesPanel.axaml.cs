using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DatumForge.App.ViewModels;

namespace DatumForge.App.Controls;

public partial class EntityPropertiesPanel : UserControl
{
    public EntityPropertiesPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, EditorKeyDown, RoutingStrategies.Tunnel);
    }

    private void EditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not EntityPropertiesViewModel editor || LayerPicker.IsDropDownOpen) return;
        if (e.Key == Key.Escape) editor.Cancel();
        else if (e.Key == Key.Enter && (e.Source is TextBox || LayerPicker.IsFocused && editor.Pending)) editor.Apply();
        else return;
        e.Handled = true;
    }
}
