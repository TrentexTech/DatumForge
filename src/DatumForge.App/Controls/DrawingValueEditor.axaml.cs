using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DatumForge.App.ViewModels;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed class DrawingValueFlyout : Flyout
{
    public bool IsAngle { get; set; }

    public DrawingValueFlyout()
    {
        var editor = new DrawingValueEditor();
        Content = editor;
        Opened += (_, _) => editor.BeginEdit(this);
    }
}

public partial class DrawingValueEditor : UserControl
{
    private static readonly double[] GridPresets = [1, 5, 10, 25, 50, 100];
    private static readonly double[] AnglePresets = [5, 10, 15, 30, 45, 90];

    private DrawingValueFlyout _flyout = null!;
    private LayoutDefinition? _editingLayout;
    private bool _editingAngle;

    public DrawingValueEditor() => InitializeComponent();

    internal void BeginEdit(DrawingValueFlyout flyout)
    {
        if (flyout.Target?.DataContext is not MainViewModel { SelectedLayout: { } layout } owner) return;
        _flyout = flyout;
        _editingLayout = layout;
        _editingAngle = flyout.IsAngle;
        ShowGrid.IsVisible = !_editingAngle;
        var current = _editingAngle ? layout.PolarIncrementDegrees : layout.GridSpacing;
        EditorTitle.Text = _editingAngle ? "Polar increment" : "Grid spacing";
        EditorUnit.Text = _editingAngle ? "Degrees" : owner.UnitSymbol;
        AutomationProperties.SetName(CustomValue, EditorTitle.Text);
        ValueError.IsVisible = false;
        CustomValue.Text = current.ToString(CultureInfo.InvariantCulture);
        Presets.Children.Clear();
        foreach (var value in _editingAngle ? AnglePresets : GridPresets)
        {
            var preset = new Button { Content = _editingAngle ? $"{value}°" : $"{value}" };
            preset.Classes.Add("preset");
            if (value == current) preset.Classes.Add("current");
            preset.Click += (_, _) => Apply(value);
            Presets.Children.Add(preset);
        }

        // Let the flyout finish assigning its initial focus before selecting the value.
        Dispatcher.UIThread.Post(() =>
        {
            if (!_flyout.IsOpen) return;
            CustomValue.Focus();
            CustomValue.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void Editor_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) _flyout.Hide();
        else if (e.Key == Key.Enter && CustomValue.IsFocused) ApplyCustom();
        else return;
        e.Handled = true;
    }

    private void CustomValue_OnTextChanged(object? sender, TextChangedEventArgs e) => ValueError.IsVisible = false;

    private void Apply_OnClick(object? sender, RoutedEventArgs e) => ApplyCustom();

    private void ApplyCustom()
    {
        var text = CustomValue.Text?.Trim().Replace(',', '.');
        Apply(decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? (double)value : double.NaN);
    }

    private void Apply(double value)
    {
        if (DataContext is not MainViewModel owner || owner.SelectedLayout != _editingLayout)
        {
            _flyout.Hide();
            return;
        }

        if (_editingAngle ? owner.TrySetPolarIncrement(value) : owner.TrySetGridSpacing(value))
        {
            _flyout.Hide();
            return;
        }

        ValueError.Text = _editingAngle ? "Enter an angle above 0° and up to 180°." : "Enter a spacing greater than zero.";
        ValueError.IsVisible = true;
        CustomValue.Focus();
        CustomValue.SelectAll();
    }
}
