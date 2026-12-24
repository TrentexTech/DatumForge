using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using DatumForge.App.ViewModels;

namespace DatumForge.App.Views;

public partial class LayerPropertiesDialog : Window
{
    private static readonly string[] Colors =
    [
        "#E8EDF2", "#FF6666", "#FF9D42", "#FFDA55", "#B6E65A", "#53DF88",
        "#3ADABA", "#46D9F0", "#539DFF", "#9884FF", "#DA78F7", "#FF75AF",
        "#899DAA", "#CD3E43", "#D76925", "#CA9C28", "#749E29", "#28A462",
        "#178B7B", "#1597B4", "#326BD6", "#6852CE", "#AC47C7", "#D03D84"
    ];

    public LayerPropertiesDialog()
    {
        InitializeComponent();
        foreach (var hex in Colors)
        {
            var swatch = new Button
            {
                Content = new Border { Background = new SolidColorBrush(Color.Parse(hex)), Width = 24, Height = 20, CornerRadius = new(3) }
            };
            AutomationProperties.SetName(swatch, hex);
            ToolTip.SetTip(swatch, hex);
            swatch.Click += (_, _) =>
            {
                if (DataContext is LayerEditorViewModel editor) editor.ColorText = hex;
            };
            Palette.Children.Add(swatch);
        }

        foreach (var weight in new[] { 0.13, 0.18, 0.25, 0.35, 0.50, 0.70, 1.00, 1.40, 2.00 })
        {
            var value = weight.ToString("0.00");
            var preset = new Button { Content = value, Height = 34 };
            preset.Click += (_, _) =>
            {
                if (DataContext is LayerEditorViewModel editor) editor.WeightText = value;
            };
            WeightPresets.Children.Add(preset);
        }

        Opened += (_, _) =>
        {
            LayerName.Focus();
            LayerName.SelectAll();
        };
    }

    private void Apply_OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LayerEditorViewModel editor && editor.TryApply()) Close();
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
