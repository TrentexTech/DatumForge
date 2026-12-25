using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using static DatumForge.Core.Commands.DrawingCommandEngine;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private static readonly ImmutablePen RotationOriginalPen = new(0xFF65D6FF, 2);
    private static readonly ImmutablePen RotationPreviewPen = new(0xFF73E7BF, 2);
    private static readonly ImmutablePen RotationRay = new(0xFF73E7BF, 1.25, new ImmutableDashStyle([3, 3], 0));
    private static readonly ImmutablePen RotationArc = new(0xFFFFCA72, 2);

    private void DrawRotationGuides(DrawingContext context, CadPoint pivot)
    {
        var center = ToScreen(pivot);
        if (_anchor is { } reference)
            DrawSegment(context, TransformPen, center, ToScreen(reference));
        if (_target is { } target && _measurementError is null)
        {
            DrawSegment(context, _anchor is null ? TransformPen : RotationRay, center, ToScreen(target.Point));
            if (_anchor is { } start)
                DrawRotationArc(context, pivot, start, target);
        }

        // A filled bullseye distinguishes the fixed pivot from the open reference cross.
        if (!MarkerVisible(center, 12)) return;
        context.DrawEllipse(Brushes.Black, Outline, center, 9, 9);
        context.DrawEllipse(null, RotationArc, center, 9, 9);
        context.DrawEllipse(SnapColor, null, center, 3.5, 3.5);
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
        DrawCurve(context, RotationArc, center, radius, -start, -sweep);
        var length = Math.Min(8, radius * Math.Abs(sweep) * 0.4);
        if (length < 2) return;
        var normal = new Point(Math.Cos(start + sweep), -Math.Sin(start + sweep));
        var backwards = new Point(-normal.Y, normal.X) * Math.Sign(sweep);
        DrawArrowhead(context, RotationArc, center + normal * radius, backwards, normal, length, length * 0.5);
    }
}
