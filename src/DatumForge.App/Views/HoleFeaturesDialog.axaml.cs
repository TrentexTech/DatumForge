using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class HoleFeaturesDialog : ModalDialog
{
    internal sealed record Result(Guid[] Circles, string Command, bool Place);
    private sealed record PitchChoice(MetricThread Thread, bool Coarse)
    {
        public override string ToString() => $"{Thread.Pitch:G} · {(Coarse ? "Coarse" : "Fine")}";
    }

    private sealed record CircleRow(DrawingEntity Circle, int Number, string Unit)
    {
        internal double Size => Circle.Radius * 2 / (Circle.View?.Scale ?? 1);
        public override string ToString() =>
            $"#{Number:D3}    Ø{Size:G6} {Unit}    ({Circle.Points[0].X:G6}, {Circle.Points[0].Y:G6})";
    }

    private readonly DrawingDocument _drawing;
    private readonly CircleRow[] _circles;
    private readonly string _unit;
    private readonly bool _canPlace;
    private readonly Dictionary<string, (string? Diameter, string? Detail)> _sizes = [];
    private DraftTool? _type;
    private string? _otherOpening;
    private string? _tapOpening;
    private bool IsTap => _type?.Code == "TAP";
    private MetricThread? ThreadPreset => IsTap ? (ThreadPitch.SelectedItem as PitchChoice)?.Thread : null;
    private double? ClearanceDiameter => !IsTap && ScrewSize.SelectedIndex > 0 && ClearanceFit.SelectedItem is HoleFit fit
        ? MetricClearance.Sizes[ScrewSize.SelectedIndex - 1].Diameter(fit) : null;
    private bool _changing;
    private bool _manualView;
    private Guid[] _focus = [];
    private bool IncludeNote => AddSizeNote.IsChecked == true;
    private bool UseExisting => Existing.IsChecked == true;
    private bool PlaceOnCanvas => !UseExisting && _canPlace;

    public HoleFeaturesDialog() : this(new DrawingCommandEngine(new DrawingDocument()), false) { }

    internal HoleFeaturesDialog(DrawingCommandEngine engine, bool canPlace)
    {
        InitializeComponent();
        _drawing = engine.Drawing!;
        _canPlace = canPlace;
        _unit = DimensionGeometry.UnitSymbol(_drawing.Units);
        LayerInfo.Text = $"{_drawing.GetActiveLayer()?.Name ?? "No editable layer"}  ·  {_drawing.Units}";
        var visible = _drawing.Layers.Where(l => l.IsDrawable()).Select(l => l.Id).ToHashSet();
        _circles = _drawing.Entities.Select((e, i) => new CircleRow(e, i + 1, _unit))
            .Where(r => r.Circle.Kind == EntityKind.Circle && r.Circle.IsViewVisible && visible.Contains(r.Circle.LayerId))
            .ToArray();
        Circles.ItemsSource = _circles;
        foreach (var row in _circles.Where(r => engine.Selection.Contains(r.Circle.Id))) Circles.SelectedItems!.Add(row);
        Existing.IsEnabled = _circles.Length != 0;
        Existing.IsChecked = Circles.SelectedItems!.Count > 0;
        NewHole.IsChecked = !UseExisting;
        Side.ItemsSource = new[] { "Right", "Left" };
        Side.SelectedIndex = 0;
        Opening.Text = Length("8");
        CenterX.Text = CenterY.Text = "0";
        ScrewSize.ItemsSource = MetricClearance.Sizes.Select(s => s.Name).Prepend("Custom").ToArray();
        ScrewSize.SelectedIndex = 0;
        ClearanceFit.ItemsSource = Enum.GetValues<HoleFit>();
        ClearanceFit.SelectedItem = HoleFit.Normal;
        ScrewSize.SelectionChanged += (_, _) => UpdatePreset();
        ClearanceFit.SelectionChanged += (_, _) => UpdatePreset();
        ThreadSize.ItemsSource = MetricThread.Coarse.Select(t => t.Name).Prepend("Custom").ToArray();
        ThreadSize.SelectedIndex = 0;
        ThreadSize.SelectionChanged += (_, _) => UpdatePreset(changeThreadSize: true);
        ThreadPitch.SelectionChanged += (_, _) => UpdatePreset();
        CenterXLabel.Text = $"Center X ({_unit})";
        CenterYLabel.Text = $"Center Y ({_unit})";
        PreviewCanvas.Layout = new() { GridOpacity = .12 };
        PreviewCanvas.SizeChanged += (_, _) => Fit();
        PreviewCanvas.AddHandler(PointerWheelChangedEvent, (_, _) => _manualView = true, RoutingStrategies.Tunnel);
        PreviewCanvas.AddHandler(PointerPressedEvent, Pick, RoutingStrategies.Tunnel);
        foreach (var box in new[] { Opening, CenterX, CenterY, Diameter, Detail })
            box.TextChanging += (_, _) =>
            {
                if (_changing) return;
                if (ThreadPreset != null && (box == Opening || box == Diameter || box == Detail))
                    ThreadSize.SelectedIndex = 0;
                else if (box == Opening && ClearanceDiameter != null)
                    ScrewSize.SelectedIndex = 0;
                else Refresh();
            };
        AddCenterMarks.IsCheckedChanged += (_, _) => Refresh();
        AddSizeNote.IsCheckedChanged += (_, _) => Refresh();
        Side.SelectionChanged += (_, _) => Refresh();
        Circles.SelectionChanged += (_, _) => Refresh();
        Existing.IsCheckedChanged += (_, _) =>
        {
            _manualView = false;
            Refresh();
        };
        RadioButton[] buttons = [Through, Counterbore, Countersink, TappedHole];
        foreach (var (button, tool) in buttons.Zip(DraftCatalog.Holes))
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked == true) ChangeType(tool);
            };
        (UseExisting ? Counterbore : Through).IsChecked = true;
    }

    private string Length(string millimeters) => Length(double.Parse(millimeters, CultureInfo.InvariantCulture));

    private string Length(double millimeters) => (millimeters / _drawing.Units.MillimetersPerUnit()).ToString("G12");

    private void UpdatePreset(bool changeThreadSize = false)
    {
        if (_changing) return;
        _changing = true;
        if (changeThreadSize) SetPitchChoices();
        ApplyPreset();
        _changing = false;
        Refresh();
    }

    private void SetPitchChoices()
    {
        if (ThreadSize.SelectedIndex <= 0)
        {
            ThreadPitch.ItemsSource = null;
            return;
        }

        var coarse = MetricThread.Coarse[ThreadSize.SelectedIndex - 1];
        ThreadPitch.ItemsSource = MetricThread.Fine.Where(t => t.Diameter == coarse.Diameter)
            .Select(t => new PitchChoice(t, false)).Prepend(new(coarse, true)).ToArray();
        ThreadPitch.SelectedIndex = 0;
    }

    private void ApplyPreset()
    {
        if (ThreadPreset is { } thread)
        {
            Diameter.Text = thread.Diameter.ToString();
            Detail.Text = thread.Pitch.ToString();
            Opening.Text = Length(thread.Drill);
        }
        else if (ClearanceDiameter is { } clearance)
            Opening.Text = Length(clearance);
    }

    private void ChangeType(DraftTool tool)
    {
        _changing = true;
        if (_type is { Code: not "THROUGH" }) _sizes[_type.Code] = (Diameter.Text, Detail.Text);
        // Keep the tap drill independent of the opening shared by the other hole types.
        if (IsTap)
        {
            _tapOpening = Opening.Text;
            Opening.Text = _otherOpening;
        }
        _type = tool;
        if (IsTap)
        {
            _otherOpening = Opening.Text;
            if (_tapOpening != null) Opening.Text = _tapOpening;
            else if (!UseExisting)
            {
                ThreadSize.SelectedItem = "M10";
                SetPitchChoices();
            }
        }
        ClearanceFields.IsVisible = !IsTap;
        ThreadField.IsVisible = IsTap;
        Grid.SetColumn(OpeningField, IsTap ? 1 : 0);
        Grid.SetColumnSpan(OpeningField, IsTap ? 1 : 2);
        FeatureFields.IsVisible = tool.Code != "THROUGH";
        if (FeatureFields.IsVisible)
        {
            var a = tool.Fields[0];
            var b = tool.Fields[1];
            DiameterLabel.Text = tool.Code == "TAP" ? a.Name : $"{a.Name} ({_unit})";
            DetailLabel.Text = tool.Code == "COUNTERBORE" ? $"{b.Name} ({_unit})" : b.Name;
            AutomationProperties.SetName(Diameter, DiameterLabel.Text);
            AutomationProperties.SetName(Detail, DetailLabel.Text);
            if (!_sizes.TryGetValue(tool.Code, out var saved))
                saved = (tool.Code == "TAP" ? a.Value : Length(a.Value), tool.Code == "COUNTERBORE" ? Length(b.Value) : b.Value);
            (Diameter.Text, Detail.Text) = saved;
            ApplyPreset();
        }
        _changing = false;
        Refresh();
    }

    private void Pick(object? sender, PointerPressedEventArgs e)
    {
        var pointer = e.GetCurrentPoint(PreviewCanvas);
        if (!pointer.Properties.IsLeftButtonPressed)
        {
            if (pointer.Properties.IsMiddleButtonPressed) _manualView = true;
            return;
        }
        e.Handled = true;
        var point = PreviewCanvas.ToWorld(pointer.Position);
        if (!UseExisting)
        {
            _manualView = true;
            CenterX.Text = point.X.ToString("R");
            CenterY.Text = point.Y.ToString("R");
            Refresh();
            return;
        }
        double RimDistance(CircleRow row) => Math.Abs(EntityGeometry.Distance(point, row.Circle.Points[0]) - row.Circle.Radius);
        var hit = _circles.MinBy(RimDistance);
        if (hit == null || RimDistance(hit) * PreviewCanvas.Layout!.Zoom > 10)
        {
            Instructions.Text = "Click the edge of a circle, or choose it from the list on the left.";
            return;
        }
        var picks = Circles.SelectedItems!;
        if (picks.Contains(hit)) picks.Remove(hit);
        else picks.Add(hit);
    }

    private static string Value(TextBox box) => "\"" + (box.Text ?? "").Trim().Replace("\"", "\"\"") + "\"";

    private string Command(DraftTool type)
    {
        var feature = type.Code == "THROUGH" ? "" : $"{type.Code} {Value(Diameter)} {Value(Detail)}";
        var side = IncludeNote ? Side.SelectedItem : "None";
        var command = UseExisting
            ? $"DRAFT {(feature.Length == 0 ? "THROUGH" : feature)} {side}"
            : $"DRAFT HOLE {Value(Opening)} {Value(CenterX)} {Value(CenterY)} {side} {feature}".TrimEnd();
        return AddCenterMarks.IsChecked == true ? command : command + " NOMARK";
    }

    private Result? Refresh()
    {
        if (_changing || _type == null) return null;
        var selected = UseExisting ? Circles.SelectedItems!.Cast<CircleRow>().ToArray() : [];
        var ids = selected.Select(r => r.Circle.Id).ToHashSet();
        Hint.Text = UseExisting && _type.Code == "THROUGH"
            ? "Choose a screw size and fit to compare the clearance with the selected openings. The circles keep their diameters."
            : _type.Hint;
        ThreadPitch.IsVisible = ThreadPreset != null;
        Detail.IsVisible = ThreadPreset == null;
        var suggested = ThreadPreset?.Drill ?? ClearanceDiameter;
        ClearanceFit.IsEnabled = ScrewSize.SelectedIndex > 0;
        SizeFields.IsVisible = IsTap || !UseExisting || suggested != null;
        OpeningField.IsVisible = !UseExisting || suggested != null;
        Opening.IsReadOnly = UseExisting;
        OpeningLabel.Text = !IsTap && UseExisting ? $"Suggested clearance Ø ({_unit})" :
            !IsTap ? $"Opening diameter ({_unit})" :
            UseExisting ? $"Suggested drill ({_unit})" : $"Tap drill Ø ({_unit})";
        AutomationProperties.SetName(Opening, OpeningLabel.Text);
        CenterFields.IsVisible = !UseExisting;
        CircleFields.IsVisible = UseExisting;
        ClearPicks.IsEnabled = ids.Count > 0;
        SelectedSize.Text = selected.Length switch
        {
            0 => "Choose circles of the same size",
            1 => $"Opening Ø{selected[0].Size:G6} {_unit}",
            _ => $"{ids.Count} circles selected"
        };
        Instructions.Text = UseExisting ? "Click a circle edge or a list row to select it. Click again to remove it. Gold marks your selection."
            : "Click the preview to set the center, or enter X and Y. Scroll to zoom.";
        CreateAt.IsVisible = PlaceOnCanvas;
        ApplyDraft.Content = UseExisting ? "Apply to circles" : PlaceOnCanvas ? "Place in drawing" : "Create at X,Y";

        // Run the same command on copies. Keep the rest of the drawing as context for picking.
        var preview = new DrawingDocument
        {
            Layers = _drawing.Layers.Select(l => l.Clone()).ToList(),
            Units = _drawing.Units,
            ActiveLayerId = _drawing.ActiveLayerId,
            DimensionStyle = _drawing.DimensionStyle,
            LetteringFont = _drawing.LetteringFont,
            Entities = _drawing.Entities.Select(e => e.Clone()).ToList()
        };
        var session = new DrawingCommandEngine(preview);
        session.SetSelection(ids);
        var command = Command(_type);
        var result = session.Execute(command);
        var gold = new DrawingLayer { Color = "#FFCA72" };
        var blue = new DrawingLayer { Color = "#38BDD0" };
        preview.Layers.AddRange([gold, blue]);
        foreach (var e in preview.Entities)
        {
            if (ids.Contains(e.Id)) e.LayerId = gold.Id;
            else if (result.Success && session.Selection.Contains(e.Id)) e.LayerId = blue.Id;
        }
        PreviewCanvas.Drawing = preview;
        _focus = result.Success ? session.Selection.ToArray() : ids.ToArray();
        FitHole.IsEnabled = _focus.Length > 0;
        Fit();
        Side.IsEnabled = IncludeNote;
        Note.Text = IncludeNote && result.Success ? preview.Entities[^1].Text : "";
        ApplyDraft.IsEnabled = CreateAt.IsEnabled = result.Success;
        var needsPick = UseExisting && ids.Count == 0;
        var mismatch = suggested is { } expected && selected.Any(row =>
            Math.Abs(row.Size * _drawing.Units.MillimetersPerUnit() - expected) > 1e-6);
        var suggestion = IsTap ? $"drill for {ThreadSize.SelectedItem} × {Detail.Text}" :
            $"clearance for {ScrewSize.SelectedItem} ({ClearanceFit.SelectedItem})";
        Feedback.Classes.Set("warning", result.Success && mismatch);
        Feedback.Classes.Set("problem", !result.Success && !needsPick);
        Feedback.Text = needsPick ? "Choose one or more circles of the same diameter for the openings." :
            !result.Success ? result.Message :
            mismatch ? $"The suggested {suggestion} is Ø{Opening.Text} {_unit}. Applying keeps the existing Ø{selected[0].Size:G6} {_unit} opening." :
            UseExisting ? $"Keep {ids.Count} existing {(ids.Count == 1 ? "circle" : "circles")} and add the details shown in blue." :
            PlaceOnCanvas ? "Choose Place in drawing to snap the center, or Create at X,Y to use the coordinates shown." : "Create the hole at the entered center.";
        return result.Success ? new(ids.ToArray(), command, PlaceOnCanvas) : null;
    }

    private void Fit()
    {
        if (_manualView) return;
        if (!UseExisting && _focus.Length > 0) PreviewCanvas.FitPreview(_focus);
        else PreviewCanvas.Navigate("ZoomAll");
    }

    private void FitHole_OnClick(object? sender, RoutedEventArgs e)
    {
        _manualView = true;
        PreviewCanvas.FitPreview(_focus);
    }

    private void FitAll_OnClick(object? sender, RoutedEventArgs e)
    {
        _manualView = true;
        PreviewCanvas.Navigate("ZoomAll");
    }

    private void Clear_OnClick(object? sender, RoutedEventArgs e) => Circles.SelectedItems!.Clear();
    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();

    private void CreateAt_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Refresh() is { } result) Close(result with { Place = false });
    }

    private void Apply_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Refresh() is { } result) Close(result);
    }
}
