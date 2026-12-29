using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.App.ViewModels;

namespace DatumForge.App.Views;

public partial class DeleteLayerDialog : ModalDialog
{
    public DeleteLayerDialog() => InitializeComponent();

    private void Confirm_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LayerDeletionViewModel deletion && deletion.TryDelete()) Close();
        else ErrorText.IsVisible = true;
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
