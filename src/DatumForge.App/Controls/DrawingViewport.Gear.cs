using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private static readonly ImmutablePen GearPen = new(0xFF67D6AD, 1.5);
    private (IReadOnlyList<CadPoint> Profile, double Zoom, StreamGeometry Outline)? _gearPath;

    internal GearPreview? PendingGear => _constructionError is null && _measurementError is null
        ? Engine.PreviewGear(_target?.Point, _target?.TransformValue) : null;

    private void DrawGearPreview(DrawingContext context)
    {
        if (PendingGear is not { } gear) return;
        var center = ToScreen(gear.Center);
        var zoom = EffectiveZoom;
        var tip = ToScreen(gear.FirstTooth);
        if (_target is { } target) DrawAlignmentGuides(context, ToScreen(target.Point), false, 0.65);
        var radius = gear.TipRadius * zoom;
        if (!double.IsFinite(radius) || !double.IsFinite(center.X) || !double.IsFinite(center.Y)) return;
        if (center.X + radius < -2 || center.Y + radius < -2 ||
            center.X - radius > Bounds.Width + 2 || center.Y - radius > Bounds.Height + 2) return;

        // Only the rigid transform changes as the pointer moves. Keep stroke widths in screen units.
        if (_gearPath is not { } path || path.Profile != gear.Profile || path.Zoom != zoom)
        {
            Point Local(CadPoint p) => new(p.X * zoom, -p.Y * zoom);
            var outline = new StreamGeometry();
            using (var figure = outline.Open())
            {
                figure.BeginFigure(Local(gear.Profile[0]), false);
                for (var i = 1; i < gear.Profile.Count - 1; i++) figure.LineTo(Local(gear.Profile[i]));
                figure.EndFigure(true);
            }
            _gearPath = path = (gear.Profile, zoom, outline);
        }
        var pose = Matrix.CreateRotation(-double.DegreesToRadians(gear.Degrees % 360)) *
            Matrix.CreateTranslation(center.X, center.Y);
        using (context.PushTransform(pose)) context.DrawGeometry(null, GearPen, path.Outline);
        if (gear.BoreRadius > 0) DrawCurve(context, GearPen, center, gear.BoreRadius * zoom);
        DrawSegment(context, TransformPen, center, tip);
        if (MarkerVisible(tip, 4)) context.DrawEllipse(SnapColor, null, tip, 3, 3);
    }
}
