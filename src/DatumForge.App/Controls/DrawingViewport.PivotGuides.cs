using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using static DatumForge.Core.Commands.DrawingCommandEngine;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private static readonly ImmutablePen TransformOriginalPen = new(0xFF65D6FF, 2);
    private static readonly ImmutablePen TransformPreviewPen = new(0xFF73E7BF, 2);
    private static readonly ImmutablePen TargetRay = new(0xFF73E7BF, 1.25, new ImmutableDashStyle([3, 3], 0));
    private static readonly ImmutablePen PivotPen = new(0xFFFFCA72, 2);

    private void DrawPivotGuides(DrawingContext context, CadPoint pivot)
    {
        var center = ToScreen(pivot);
        if (_anchor is { } reference)
            DrawSegment(context, TransformPen, center, ToScreen(reference));
        if (_target is { } target && _measurementError is null)
        {
            DrawSegment(context, _anchor is null ? TransformPen : TargetRay, center, ToScreen(target.Point));
            if (_anchor is { } start)
            {
                if (ActiveTool == "Scale") DrawScaleArrow(context, pivot, start, target.Point);
                else DrawRotationArc(context, pivot, start, target);
            }
        }

        DrawFixedPoint(context, center);
    }

    private void DrawFixedPoint(DrawingContext context, Point center)
    {
        // A filled bullseye distinguishes a fixed point from the open reference cross.
        if (!MarkerVisible(center, 12)) return;
        context.DrawEllipse(Brushes.Black, Outline, center, 9, 9);
        context.DrawEllipse(null, PivotPen, center, 9, 9);
        context.DrawEllipse(SnapColor, null, center, 3.5, 3.5);
    }

    private void DrawMirrorAxis(DrawingContext context, Point start, Point end)
    {
        var delta = end - start;
        var distance = double.Hypot(delta.X, delta.Y);
        if (!double.IsFinite(distance) || distance == 0) return;
        var direction = delta / distance;
        // Center the infinite guide on the viewport, even if both picks are off screen.
        var offset = new Rect(Bounds.Size).Center - start;
        var middle = start + direction * (offset.X * direction.X + offset.Y * direction.Y);
        var reach = direction * double.Hypot(Bounds.Width, Bounds.Height);
        DrawSegment(context, TransformPen, middle - reach, middle + reach);
        DrawSegment(context, PivotPen, start, end);
    }

    private void DrawScaleArrow(DrawingContext context, CadPoint pivot, CadPoint reference, CadPoint target)
    {
        // Only the pointer's distance matters. Show where the reference actually moves.
        var factor = EntityGeometry.ScaleBetween(pivot, reference, target);
        if (!double.IsFinite(factor) || factor <= 0 || Math.Abs(factor - 1) < 1e-9) return;
        var center = ToScreen(pivot);
        var start = ToScreen(reference);
        var end = center + (start - center) * factor;
        DrawTransformArrow(context, start, end, ToScreen(target));
    }

    private void DrawTransformArrow(DrawingContext context, Point start, Point end, Point cursor)
    {
        var distance = double.Hypot(end.X - start.X, end.Y - start.Y);
        if (!double.IsFinite(distance) || distance < 18) return;

        // Leave the arrowhead clear of the crosshair.
        var clearance = double.Hypot(cursor.X - end.X, cursor.Y - end.Y) < 16 ? 17 : 4;
        var available = distance - clearance - 10;
        if (available < 4) return;
        var direction = (end - start) / distance;
        var normal = new Point(-direction.Y, direction.X);
        var length = Math.Min(9, available * 0.6);
        var tip = end - direction * clearance;
        DrawSegment(context, PivotPen, start + direction * 10, tip);
        DrawArrowhead(context, PivotPen, tip, direction * -1, normal, length, length * 0.5);
    }

    private void DrawRotationArc(DrawingContext context, CadPoint pivot, CadPoint reference, PointerTarget target)
    {
        var sweep = EntityGeometry.AngleBetween(pivot, reference, target.Point);
        if (!double.IsFinite(sweep)) return;
        // Equivalent target points can describe opposite sweeps, e.g. +270° and -90°.
        if (target.AngleText is { } angle && TryNumber(angle, out var degrees))
            sweep = (degrees % 360) * Math.PI / 180;
        if (Math.Abs(sweep) < 1e-9) return;

        var start = Math.Atan2(reference.Y - pivot.Y, reference.X - pivot.X);
        var reach = Math.Min(EntityGeometry.Distance(pivot, reference), EntityGeometry.Distance(pivot, target.Point));
        var radius = Math.Clamp(reach * EffectiveZoom * 0.55, 24, 64);
        var center = ToScreen(pivot);
        // Screen Y increases downwards.
        DrawCurve(context, PivotPen, center, radius, -start, -sweep);
        var length = Math.Min(8, radius * Math.Abs(sweep) * 0.4);
        if (length < 2) return;
        var normal = new Point(Math.Cos(start + sweep), -Math.Sin(start + sweep));
        var backwards = new Point(-normal.Y, normal.X) * Math.Sign(sweep);
        DrawArrowhead(context, PivotPen, center + normal * radius, backwards, normal, length, length * 0.5);
    }
}
