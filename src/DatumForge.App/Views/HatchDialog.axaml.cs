using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class HatchDialog : ModalDialog
{
    public sealed record Result(Guid[] Boundaries, string Command);

    private readonly DrawingEntity[] _selection;
    private DrawingEntity[] _sources;
    private HatchPattern _pattern;
    private Result? _result;

    public HatchDialog() : this(new DrawingCommandEngine(new DrawingDocument())) { }

    public HatchDialog(DrawingCommandEngine engine)
    {
        InitializeComponent();
        var drawing = engine.Drawing!;
        _sources = _selection = drawing.Entities.Where(e => engine.Selection.Contains(e.Id)).ToArray();
        RestoreSelection.IsEnabled = _selection.Length > 0;
        LayerInfo.Text = drawing.GetActiveLayer() is { } layer ? $"{layer.Name}  ·  {drawing.Units}" : "No editable layer";
        PreviewCanvas.Layout = new() { GridOpacity = .12, SnappingAidsEnabled = false };
        PreviewCanvas.Drawing = new()
        {
            Units = drawing.Units,
            ActiveLayerId = drawing.ActiveLayerId,
            DimensionStyle = drawing.DimensionStyle,
            LetteringFont = drawing.LetteringFont,
            Layers = drawing.Layers.Select(l => l.Clone()).ToList(),
            Entities = drawing.Entities.Select(e => e.Clone()).ToList()
        };
        PreviewCanvas.SizeChanged += (_, _) => PreviewCanvas.Navigate("ZoomAll");
        PreviewCanvas.AddHandler(PointerPressedEvent, PickRegion, RoutingStrategies.Tunnel);
        foreach (var pattern in Enum.GetValues<HatchPattern>())
        {
            var button = new RadioButton
            {
                GroupName = "HatchPattern",
                Classes = { "option" },
                IsChecked = pattern == _pattern,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 10,
                    Children =
                    {
                        new Swatch(pattern) { Width = 64, Height = 22 },
                        new TextBlock { Text = pattern.ToString(), VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            };
            AutomationProperties.SetName(button, pattern.ToString());
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked != true) return;
                _pattern = pattern;
                Refresh();
            };
            Patterns.Children.Add(button);
        }
        foreach (var input in new[] { LineSpacing, Degrees, OriginX, OriginY })
            input.TextChanged += (_, _) => Refresh();
        Centered.IsCheckedChanged += (_, _) => Refresh();
        Associative.IsCheckedChanged += (_, _) => Refresh();
        Refresh();
    }

    private void PickRegion(object? sender, PointerPressedEventArgs e)
    {
        var pointer = e.GetCurrentPoint(PreviewCanvas);
        if (!pointer.Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        _sources = HatchGeometry.PickRegion(PreviewCanvas.Drawing!, PreviewCanvas.ToWorld(pointer.Position));
        Refresh();
    }

    private void Selection_OnClick(object? sender, RoutedEventArgs e)
    {
        _sources = _selection;
        Refresh();
    }

    private static double Number(TextBox field) =>
        double.TryParse(field.Text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value : double.NaN;

    private void Refresh()
    {
        _result = null;
        PreviewCanvas.PropertyPreview = null;
        ApplyHatch.IsEnabled = false;
        var lines = LineSettings.IsEnabled = _pattern != HatchPattern.Solid;
        var spacing = lines ? Number(LineSpacing) : 3;
        var angle = lines ? Number(Degrees) : 45;
        var associative = Associative.IsChecked == true;
        CadPoint? origin = lines && Centered.IsChecked != true ? new(Number(OriginX), Number(OriginY)) : null;
        if (PreviewCanvas.Drawing!.GetActiveLayer() is null)
            Feedback.Text = "Choose a visible, unlocked layer first.";
        else if (_sources.Length == 0)
            Feedback.Text = "Pick inside a closed shape. Join loose lines first.";
        else if (HatchGeometry.Create(_sources, _pattern, spacing, angle, origin, associative) is not { } hatch)
            Feedback.Text = "Select only closed shapes or pick a region in the preview.";
        else if (HatchGeometry.Problem(hatch) is { } problem)
            Feedback.Text = problem;
        else
        {
            var p = hatch.Points[0];
            var command = FormattableString.Invariant($"HATCH {spacing:R} {angle:R} {_pattern} {p.X:R} {p.Y:R} {(associative ? "On" : "Off")}");
            _result = new(_sources.Select(e => e.Id).ToArray(), command);
            PreviewCanvas.PropertyPreview = [hatch];
            Feedback.Text = _sources.Length == 1 ? "1 closed boundary" : $"{_sources.Length} closed boundaries";
            ApplyHatch.IsEnabled = true;
        }
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
    private void Apply_OnClick(object? sender, RoutedEventArgs e)
    {
        Refresh();
        if (_result is not null) Close(_result);
    }

    private sealed class Swatch(HatchPattern pattern) : Control
    {
        public override void Render(DrawingContext context)
        {
            var box = new Rect(Bounds.Size);
            var pen = new Pen(Brushes.Turquoise, 1.3);
            context.FillRectangle(pattern == HatchPattern.Solid ? pen.Brush! : Brushes.Black, box);
            if (pattern == HatchPattern.Solid) return;
            var rectangle = new DrawingEntity { Kind = EntityKind.Rectangle, Points = [default, new(box.Width, box.Height)] };
            if (HatchGeometry.Create([rectangle], pattern, 13, 45) is not { } sample) return;
            using var clip = context.PushClip(box);
            foreach (var line in HatchGeometry.Strokes(sample))
                context.DrawLine(pen, new(line.Start.X, box.Height - line.Start.Y), new(line.End.X, box.Height - line.End.Y));
        }
    }
}
