using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;

namespace DatumForge.App.Controls;

public partial class LayersPanel : UserControl
{
    public LayersPanel() => InitializeComponent();

    private void MoveSelection_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LayerItemViewModel item } ||
            DataContext is not MainViewModel owner) return;

        MoveToLayer.Flyout?.Hide();
        owner.MoveSelectionToLayer(item);
    }

    private async void DeleteLayer_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LayerItemViewModel item } ||
            DataContext is not MainViewModel owner || TopLevel.GetTopLevel(this) is not Window window) return;

        var dialog = new DeleteLayerDialog { DataContext = new LayerDeletionViewModel(owner, item) };
        await dialog.ShowDialog(window);
    }

    private async void EditLayer_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LayerItemViewModel item } ||
            DataContext is not MainViewModel owner || TopLevel.GetTopLevel(this) is not Window window) return;

        var dialog = new LayerPropertiesDialog { DataContext = new LayerEditorViewModel(owner, item) };
        await dialog.ShowDialog(window);
    }
}
