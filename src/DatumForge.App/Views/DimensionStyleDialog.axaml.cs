using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class DimensionStyleDialog : Window
{
    public DimensionStyleDialog() : this(DimensionStyle.Classic) { }

    public DimensionStyleDialog(DimensionStyle style)
    {
        InitializeComponent();
        Precision.ItemsSource = new[] { "Auto (up to 3)", "0", "1", "2", "3", "4", "5", "6" };
        LoadStyle(style);
    }

    private void LoadStyle(DimensionStyle style)
    {
        Filled.IsChecked = style.FilledArrows;
        Inline.IsChecked = style.InlineText;
        HideUnits.IsChecked = style.HideUnits;
        Precision.SelectedIndex = (style.Precision ?? -1) + 1;
    }

    private void Classic_OnClick(object? sender, RoutedEventArgs e) => LoadStyle(DimensionStyle.Classic);
    private void Technical_OnClick(object? sender, RoutedEventArgs e) => LoadStyle(DimensionStyle.Technical);
    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
    private void Apply_OnClick(object? sender, RoutedEventArgs e) => Close(new DimensionStyle(
        Filled.IsChecked == true, Inline.IsChecked == true, HideUnits.IsChecked == true,
        Precision.SelectedIndex <= 0 ? null : Precision.SelectedIndex - 1));
}
