using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private static readonly ImmutablePen GuideSource = new(0xE6FFCA72, 2);
    private static readonly ImmutablePen GuidePath = new(0xC0FFCA72, 1, new ImmutableDashStyle([7, 4], 0));
    private SnapGuide? _snapGuide;

    private void AcquireSnapGuide(CadPoint pointer)
    {
        if (ActiveTool == "Select" && _grip is null || ActiveTool is "Split" or "Trim" or "Extend" || PickingSide ||
            Engine.PickingAngleLine || ActiveTool is "DimRadius" or "DimDiameter" && _anchor is null || Drawing is null ||
            Layout is not { SnappingAidsEnabled: true, SnapToObjects: true } layout) return;
        var modes = layout.ObjectSnaps & ObjectSnapper.GuideModes;
        if (TrackingOrigin is null) modes &= ~ObjectSnapMode.Parallel;
        if (modes == ObjectSnapMode.None) return;
        // Keep the last edge while the pointer moves out along its guide.
        _snapGuide = ObjectSnapper.AcquireGuide(Drawing, pointer, 6 / EffectiveZoom, modes, SpatialIndex, _snapGuide, _grip?.Grip.EntityId)
            ?? _snapGuide;
    }

    private void DrawSnapGuide(DrawingContext context)
    {
        if (_snapGuide is not { } guide || Layout is not { } layout || _lastPanPosition is not null ||
            _lastPointerPosition is null || _target?.AngleText is not null) return;

        if (guide.Arc is { } arc)
        {
            DrawArc(context, GuideSource, arc);
            DrawArc(context, GuidePath, arc with { SweepAngle = arc.SweepAngle - Math.CopySign(Math.Tau, arc.SweepAngle) });
            return;
        }

        var start = ToScreen(guide.Start);
        var end = ToScreen(guide.End);
        DrawSegment(context, GuideSource, start, end);
        var delta = end - start;
        var length = double.Hypot(delta.X, delta.Y);
        if (length == 0 || !double.IsFinite(length)) return;
        var unit = delta / length;
        var diagonal = double.Hypot(Bounds.Width, Bounds.Height);
        Point BeyondView(Point from, Vector direction) =>
            from + direction * (double.Hypot(from.X, from.Y) + diagonal);

        if (layout.ObjectSnaps.HasFlag(ObjectSnapMode.Extension))
        {
            DrawSegment(context, GuidePath, start, BeyondView(start, -unit));
            DrawSegment(context, GuidePath, end, BeyondView(end, unit));
        }
        if (layout.ObjectSnaps.HasFlag(ObjectSnapMode.Parallel) && TrackingOrigin is { } anchor)
        {
            var origin = ToScreen(anchor);
            DrawSegment(context, GuidePath, BeyondView(origin, -unit), BeyondView(origin, unit));
        }
    }
}
