using Avalonia;
using Avalonia.Input;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private readonly record struct GripHit(EntityGrip Handle, SelectionCursorKind Cursor);
    private GripHit? _hotGrip;
    private GripEdit? _grip;
    private SelectionCursorKind _activeGripCursor;
    private DrawingEntity? _gripPreview;
    private IPointer? _gripPointer;
    private Point? _gripPress;
    private string? _gripError;

    private GripHit? HitGrip(CadPoint point)
    {
        if (Drawing is not { } drawing || Engine.Selection.Count == 0 || PropertyPreview is { Count: > 0 })
            return null;
        var best = 6 / EffectiveZoom;
        var nearby = SpatialIndex?.Query(drawing, CadSelectionBounds.Around(point, best)) ?? drawing.Entities;
        GripHit? hit = null;
        foreach (var entity in nearby)
        {
            if (!entity.IsViewVisible || !Engine.Selection.Contains(entity.Id) ||
                !drawing.Layers.Any(l => l.Id == entity.LayerId && l.IsVisible && !l.IsLocked)) continue;
            foreach (var grip in EntityGrip.Handles(entity))
            {
                var distance = EntityGeometry.Distance(point, grip.Position);
                if (distance > best) continue;
                best = distance;
                hit = new(grip, GripCursor(entity.Kind, grip.Index));
            }
        }
        return hit;
    }

    private bool BeginGrip(Point position, IPointer pointer)
    {
        if (!string.IsNullOrWhiteSpace(CommandText) || HitGrip(ToWorld(position)) is not { } hit ||
            Engine.BeginGrip(hit.Handle) is not { } edit) return false;
        _grip = edit;
        _activeGripCursor = hit.Cursor;
        _gripPress = position;
        _gripPointer = pointer;
        _hoveredEntity = null;
        pointer.Capture(this);
        RefreshPointerFeedback();
        return true;
    }

    // Only the initial press has a dead zone. After moving away, even a one-pixel
    // adjustment back near the original point must use the real pointer position.
    private bool AtGripPress(Point point)
    {
        if (_gripPress is not { } press) return false;
        if (!ViewportSelectionBehavior.IsDrag(point.X - press.X, point.Y - press.Y)) return true;
        _gripPress = null;
        return false;
    }

    private void ReleaseGripPointer()
    {
        var pointer = _gripPointer;
        _gripPointer = null;
        if (pointer?.Captured == this) pointer.Capture(null);
    }

    private void EndGrip()
    {
        if (_grip is null) return;
        _grip = null;
        _gripPress = null;
        _gripPreview = null;
        _gripError = null;
        _snapGuide = null;
        ReleaseGripPointer();
        ClearMeasurement();
        RefreshPointerFeedback();
        InvalidateVisual();
    }

    private void PlaceGrip(Point position)
    {
        _gripPress = null;
        _lastPointerPosition = position;
        RefreshPointerFeedback();
        if (EditingMeasurement) SubmitCoordinate(CommandText);
        else if (_target is { } target) CommitGrip(target.Point);
    }

    private CommandResult SubmitGrip(string? input)
    {
        var edit = _grip!;
        if (IsMeasurementText(input))
        {
            var context = MeasurementInput(_lastPointerPosition is { } mouse ? ToWorld(mouse) : null, out _);
            var typed = Engine.ResolveGripMeasurement(edit, input!, context, out var error);
            if (typed is { } value) return CommitGrip(value.Point, edit.IsRadius ? value.Distance : null);
            return GripFailure(error!);
        }
        if (CoordinateParser.TryResolve(input, edit.Grip.Position, out var point, out var problem))
            return CommitGrip(point);
        return GripFailure(problem);
    }

    private CommandResult GripFailure(string message)
    {
        _gripError = message;
        InvalidateVisual();
        return CommandResult.Failure(message);
    }

    private CommandResult CommitGrip(CadPoint target, double? radius = null)
    {
        var result = Engine.ApplyGrip(_grip!, target, radius);
        if (!result.Success) return GripFailure(result.Message);
        EndGrip();
        return ProcessResult(result);
    }
}
