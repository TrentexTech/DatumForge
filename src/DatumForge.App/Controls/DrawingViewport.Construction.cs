using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using CadRectangleGeometry = DatumForge.Core.Editing.RectangleGeometry;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private const string NoLayerMessage = "Drawing needs a visible, unlocked layer.";
    private bool NeedsEditableLayer => ActiveTool is ("Line" or "Polyline" or "Circle" or "Arc" or "Rectangle" or "Text" or "Dimension")
        && Drawing is not null && Drawing.GetActiveLayer() is null;

    public CoordinateSubmissionResult SubmitCoordinate(string? input)
    {
        if (Drawing is null) return CoordinateSubmissionResult.Failure("Open a drawing before entering coordinates.");
        if (NeedsEditableLayer) return CoordinateSubmissionResult.Failure(NoLayerMessage);
        if (IsAwaitingTextEntry) return FinishText(input);
        if (ActiveTool == "Select") return CoordinateSubmissionResult.Failure("Choose a drawing or modify tool before entering coordinates.");
        if (ActiveTool == "Polyline" && string.IsNullOrWhiteSpace(input)) return FinishPolyline();
        CadPoint point;
        double? distance = null;
        if (MeasurementLabel is not null && IsMeasurementText(input))
        {
            var target = ResolveMeasurement(input!, _lastPointerPosition is { } mouse ? ToWorld(mouse) : null, out var message);
            if (target is null) return CoordinateSubmissionResult.Failure(message!);
            point = target.Value.Point;
            distance = target.Value.Distance;
        }
        else if (!CoordinateParser.TryResolve(input, _anchor, out point, out var error))
            return CoordinateSubmissionResult.Failure(error);

        ClearMeasurement();
        var result = ProcessInputPoint(point, distance);
        RefreshPointerFeedback();
        return result;
    }

    private CoordinateSubmissionResult ProcessInputPoint(CadPoint point, double? distance = null)
    {
        _snapGuide = null;
        if (Enum.TryParse<EntityTransformKind>(ActiveTool, out var transformKind))
        {
            if (_selectedEntityIds.Count == 0)
                return CoordinateSubmissionResult.Failure("Select entities before entering transform coordinates.");
            if (_anchor is null)
            {
                _anchor = point;
                InvalidateVisual();
                return CoordinateSubmissionResult.Accepted($"Reference point set to {FormatPoint(point)}; enter the target point.");
            }

            var reference = _anchor.Value;
            _anchor = null;
            TransformRequested?.Invoke(this, new EntityTransformRequestedEventArgs(
                transformKind, [.. _selectedEntityIds], reference, point));
            InvalidateVisual();
            return CoordinateSubmissionResult.CompletedInput("Transform applied.");
        }

        if (ActiveTool == "Text") return BeginText(point);
        if (ActiveTool == "Arc") return ProcessArcPoint(point);
        if (ActiveTool == "Polyline") return ProcessPolylinePoint(point);

        if (_anchor is null)
        {
            _anchor = point;
            InvalidateVisual();
            return CoordinateSubmissionResult.Accepted($"First point set to {FormatPoint(point)}; enter the next point.");
        }

        var first = _anchor.Value;
        var radius = distance ?? EntityGeometry.Distance(first, point);
        if (ActiveTool == "Circle" && radius == 0)
            return CoordinateSubmissionResult.Failure("Choose a point away from the circle center.");
        if (ActiveTool == "Dimension" && !DimensionGeometry.TryCreate(first, point, out _))
            return CoordinateSubmissionResult.Failure("A dimension needs two distinct points.");

        _anchor = null;
        var kind = ActiveTool switch
        {
            "Circle" => EntityKind.Circle,
            "Rectangle" => EntityKind.Rectangle,
            "Dimension" => EntityKind.Dimension,
            _ => EntityKind.Line
        };
        var points = kind == EntityKind.Rectangle
            ? CadRectangleGeometry.FromOppositeCorners(first, point).ToList()
            : new List<CadPoint> { first, point };
        return AddEntity(kind, points, radius);
    }

    private CoordinateSubmissionResult ProcessPolylinePoint(CadPoint point)
    {
        if (!_polyline.TryAddVertex(point))
            return CoordinateSubmissionResult.Failure("Choose a point different from the previous polyline vertex.");

        _anchor = point;
        InvalidateVisual();
        return CoordinateSubmissionResult.Accepted(
            $"Polyline vertex {_polyline.Vertices.Count} set to {FormatPoint(point)}; add another point or press Enter to finish.");
    }

    private CoordinateSubmissionResult BeginText(CadPoint point)
    {
        _anchor = point;
        InvalidateVisual();
        TextEntryRequested?.Invoke(this, EventArgs.Empty);
        return CoordinateSubmissionResult.Accepted(
            $"Text insertion point set to {FormatPoint(point)}; enter the text content.");
    }

    private CoordinateSubmissionResult FinishText(string? input)
    {
        var content = input?.Trim();
        if (string.IsNullOrWhiteSpace(content))
            return CoordinateSubmissionResult.Failure("Enter text content, or press Escape to cancel.");
        if (_anchor is not { } insertion)
            return CoordinateSubmissionResult.Failure("Choose a text insertion point first.");

        var result = AddEntity(EntityKind.Text, [insertion], text: content, textHeight: TextGeometry.DefaultHeight);
        if (!result.Success) return result;

        _anchor = null;
        RefreshPointerFeedback();
        InvalidateVisual();
        return result;
    }

    private CoordinateSubmissionResult FinishPolyline()
    {
        if (NeedsEditableLayer) return CoordinateSubmissionResult.Failure(NoLayerMessage);
        if (!_polyline.TryComplete(out var points))
            return CoordinateSubmissionResult.Failure("A polyline needs at least two distinct vertices.");

        _snapGuide = null;
        ClearMeasurement();
        _anchor = null;
        var result = AddEntity(EntityKind.Polyline, points);
        RefreshPointerFeedback();
        return result;
    }

    private string ArcPointPrompt => (ArcOrder, _arcStart) switch
    {
        (ArcPointOrder.StartEndMid, null) or (ArcPointOrder.StartMidEnd, not null) => "Pick end point",
        _ => "Pick a point on the arc"
    };

    private bool TryPendingArc(CadPoint candidate, out CadArc arc, out (CadPoint Start, CadPoint Mid, CadPoint End) points)
    {
        arc = default;
        points = default;
        if (_arcStart is not { } start || _anchor is not { } second) return false;
        points = ArcOrder == ArcPointOrder.StartEndMid ? (start, candidate, second) : (start, second, candidate);
        return ArcGeometry.TryCreate(points.Start, points.Mid, points.End, out arc);
    }

    private CoordinateSubmissionResult ProcessArcPoint(CadPoint point)
    {
        if (_anchor is not { } previous)
        {
            _anchor = point;
            InvalidateVisual();
            return CoordinateSubmissionResult.Accepted($"Arc start set to {FormatPoint(point)}. {ArcPointPrompt}.");
        }

        if (_arcStart is null)
        {
            if (point == previous) return CoordinateSubmissionResult.Failure("Choose a point different from the arc start.");
            _arcStart = previous;
            _anchor = point;
            InvalidateVisual();
            return CoordinateSubmissionResult.Accepted($"Second point set to {FormatPoint(point)}. {ArcPointPrompt}.");
        }

        if (!TryPendingArc(point, out var arc, out var points))
            return CoordinateSubmissionResult.Failure("An arc needs three distinct, non-collinear points.");

        _anchor = null;
        _arcStart = null;
        return AddEntity(EntityKind.Arc, [points.Start, points.Mid, points.End], arc.Radius);
    }

    private CoordinateSubmissionResult AddEntity(
        EntityKind kind,
        List<CadPoint> points,
        double radius = 0,
        string? text = null,
        double textHeight = 0)
    {
        var layer = Drawing!.GetActiveLayer();
        if (layer is null) return CoordinateSubmissionResult.Failure(NoLayerMessage);
        var entity = new DrawingEntity
        {
            Kind = kind,
            LayerId = layer.Id,
            Points = points,
            Radius = radius,
            Text = text,
            TextHeight = textHeight
        };
        Drawing.Entities.Add(entity);
        EntityCreated?.Invoke(this, new EntityCreatedEventArgs(entity));
        InvalidateVisual();
        return CoordinateSubmissionResult.CompletedInput(kind == EntityKind.Polyline
            ? $"Polyline created with {points.Count} vertices."
            : $"{kind} created.");
    }
}
