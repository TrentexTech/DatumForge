using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class DimensionStyleDialog : ModalDialog
{
    public DimensionStyleDialog() : this(DimensionStyle.Classic) { }

    public DimensionStyleDialog(DimensionStyle style)
    {
        InitializeComponent();
        LabelHeight.ItemsSource = new[] { 1, 1.8, 2.5, 3, 3.5, 5, 7, 10, 14, 20, 25, style.LabelHeightMm }.Distinct().Order().ToArray();
        Precision.ItemsSource = Enumerable.Range(0, DimensionStyle.MaximumPrecision + 1)
            .Select(n => n.ToString()).Prepend("Auto (adaptive)").ToArray();
        LoadStyle(style);
    }

    private void LoadStyle(DimensionStyle style)
    {
        Filled.IsChecked = style.FilledArrows;
        LabelHeight.SelectedItem = style.LabelHeightMm;
        Inline.IsChecked = style.InlineText;
        HideUnits.IsChecked = style.HideUnits;
        Precision.SelectedIndex = (style.Precision ?? -1) + 1;
    }

    private void Classic_OnClick(object? sender, RoutedEventArgs e) => LoadStyle(DimensionStyle.Classic);
    private void Technical_OnClick(object? sender, RoutedEventArgs e) => LoadStyle(DimensionStyle.Technical);
    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
    private void Apply_OnClick(object? sender, RoutedEventArgs e) => Close(new DimensionStyle(
        Filled.IsChecked == true, Inline.IsChecked == true, HideUnits.IsChecked == true,
        Precision.SelectedIndex <= 0 ? null : Precision.SelectedIndex - 1)
    { LabelHeightMm = (double)LabelHeight.SelectedItem! });
}
