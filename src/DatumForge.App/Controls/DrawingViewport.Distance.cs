using Avalonia;
using Avalonia.Input;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    // One edit buffer for typing on the canvas and editing in the command bar.
    public static readonly StyledProperty<string?> CommandTextProperty =
        AvaloniaProperty.Register<DrawingViewport, string?>(nameof(CommandText));

    public string? CommandText { get => GetValue(CommandTextProperty); set => SetValue(CommandTextProperty, value); }

    private string? _measurementError;
    private CadPoint? _rectanglePointer;

    private bool PickingSide => ActiveTool is "Offset" or "Fillet" or "Chamfer";
    private ChamferDistances? ChamferInput => EditingMeasurement
        ? DrawingCommandEngine.ParseChamferDistances(CommandText!) ?? default(ChamferDistances)
        : Engine.ChamferSize;
    private double? SideMeasurement => EditingMeasurement
        ? DrawingCommandEngine.TryNumber(CommandText!, out var distance) ? distance : 0
        : ActiveTool == "Fillet" ? Engine.FilletRadius : Engine.OffsetDistance;

    private string? MeasurementLabel => _grip?.Measurement ?? (ActiveTool switch
    {
        "Offset" when !Engine.IsSelectingTargets => "Offset",
        "Fillet" when !Engine.IsSelectingTargets => "Radius",
        "Chamfer" when !Engine.IsSelectingTargets => EditingSecondField ? "Distance 2" : "Distance 1",
        _ when _anchor is null => null,
        "Circle" => "Radius",
        "EllipticalArc" when Engine.ArcEllipse is not null => Engine.EllipseStart.HasValue ? "Sweep" : "Start parameter",
        "Ellipse" or "EllipticalArc" => Engine.EllipseAxis is null ? "First radius" : "Second radius",
        "Polygon" => Engine.Polygon.Mode switch
        {
            PolygonMode.Edge => "Edge length",
            PolygonMode.Circumscribed => "To side",
            _ => "To vertex"
        },
        _ when Engine.PlacingAngle => "Radius",
        "Rectangle" => EditingSecondField ? "Height" : "Width",
        "Array" => "Spacing",
        _ when Engine.DimensionEnd is not null => "Offset",
        "Spline" => "Chord length",
        "Bezier" => "Distance",
        "Line" or "Polyline" or "Mirror" => "Length",
        "Dimension" or "DimHorizontal" or "DimVertical" or "Move" or "Copy" or "Stretch" => "Distance",
        "Rotate" or "Gear" => "Rotation",
        "Scale" when Engine.UsesPickedPivot => "Factor",
        _ => null
    });

    private bool CanEnterDirection => _grip is { IsRadius: false } || _anchor is not null && Engine.DimensionEnd is null &&
        (ActiveTool is "Line" or "Polyline" or "Spline" or "Bezier" or "Polygon" or "Dimension" or "DimHorizontal" or "DimVertical" or "Move" or "Copy" or "Stretch" or "Array" or "Mirror" ||
            ActiveTool is "Ellipse" or "EllipticalArc" && Engine.EllipseAxis is null);

    // Keep incomplete entries (e.g. "50<-" or "1e") editable without
    // intercepting commands, Cartesian coordinates or @relative coordinates.
    private bool IsMeasurementText(string? text, string? tool = null) =>
        DrawingCommandEngine.IsMeasurementText(text, (tool ?? ActiveTool) is "Rectangle" or "Chamfer");

    private bool HasPlacementInput => Engine.IsPlacingDraft && !string.IsNullOrWhiteSpace(CommandText);
    private bool EditingMeasurement => MeasurementLabel is not null && IsMeasurementText(CommandText);

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || _zoomWindow || string.IsNullOrEmpty(e.Text) || _lastPanPosition is not null) return;
        if (Engine.IsPlacingDraft && _anchor is null && e.Text.AsSpan().IndexOfAnyExcept("0123456789.+-,@<eE°") < 0)
        {
            SetCurrentValue(CommandTextProperty, CommandText + e.Text);
            e.Handled = true;
            return;
        }
        if (MeasurementLabel is null) return;

        // Decimal keys can produce a comma on localized keyboards. The command
        // bar still treats a comma as the separator in an X,Y coordinate pair.
        var input = e.Text.Replace(',', '.');
        if (HasMeasurementPair)
        {
            e.Handled = EditMeasurementField(input);
            return;
        }

        var text = (EditingMeasurement ? CommandText : "") + input;
        if (!IsMeasurementText(text)) return;
        SetCurrentValue(CommandTextProperty, text);
        e.Handled = true;
    }

    private bool HandleMeasurementKey(KeyEventArgs e)
    {
        if (HasMeasurementPair && e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift &&
            (EditingMeasurement || string.IsNullOrWhiteSpace(CommandText)))
        {
            SwitchMeasurementField();
            return true;
        }

        if (!EditingMeasurement && !HasPlacementInput)
        {
            if (!Engine.IsPlacingDraft || e.Key != Key.Enter) return false;
            SubmitCoordinate("");
            return true;
        }
        switch (e.Key)
        {
            case Key.Back:
                if (HasMeasurementPair) EditMeasurementField("", backspace: true);
                else SetCurrentValue(CommandTextProperty, CommandText![..^1]);
                return true;
            case Key.Enter:
                SubmitCoordinate(CommandText);
                return true;
            default:
                return false;
        }
    }

    private void ClearMeasurement(string? previousTool = null)
    {
        // A shared session may already have consumed the last point or changed tools.
        if (IsMeasurementText(CommandText, previousTool)) SetCurrentValue(CommandTextProperty, string.Empty);
        _editingFirstOfPair = false;
        _replaceField = false;
        _rectanglePointer = null;
    }

    private MeasurementContext MeasurementInput(CadPoint? raw, out PointerTarget? aim)
    {
        var rectangle = ActiveTool == "Rectangle";
        if (rectangle) raw ??= _rectanglePointer;
        aim = raw is { } point ? ResolvePointerPoint(point, forDistance: !rectangle, track: !rectangle) : null;
        return new(raw, aim?.Point);
    }

    private PointerTarget? PreviewMeasurement(string input, CadPoint? pointer, out string? error)
    {
        var context = MeasurementInput(pointer, out var aim);
        var target = _grip is { } grip
            ? Engine.ResolveGripMeasurement(grip, input, context, out error, preview: true)
            : Engine.ResolveMeasurement(input, context, out error, preview: true);
        if (target is not { } value) return null;
        DirectionSnap? direction = !Engine.PlacingAngle && Engine.DimensionEnd is null && Engine.EllipseAxis is null &&
            value.Distance is not null && value.AngleText is null &&
            aim is { Mode: not "Free" } source && source.Point != _anchor
            ? new DirectionSnap(source.Point, source.Mode, source.ObjectKind)
            : null;
        return new PointerTarget(value.Point, "Typed", Distance: value.Distance, Direction: direction,
            AngleText: value.AngleText, TransformValue: value.TransformValue);
    }
}
