using Avalonia;
using Avalonia.Media;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private void DrawHatch(DrawingContext context, IPen pen, DrawingEntity entity)
    {
        if (entity.Hatch?.Pattern != HatchPattern.Solid)
        {
            foreach (var stroke in HatchGeometry.Strokes(entity))
                DrawSegment(context, pen, ToScreen(stroke.Start), ToScreen(stroke.End));
            return;
        }
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.SetFillRule(FillRule.EvenOdd);
            foreach (var loop in HatchGeometry.Contours(entity))
            {
                if (loop.Kind == EntityKind.Circle)
                {
                    var c = ToScreen(loop.Points[0]);
                    var r = loop.Radius * EffectiveZoom;
                    var size = new Size(r, r);
                    path.BeginFigure(new(c.X + r, c.Y), true);
                    path.ArcTo(new(c.X - r, c.Y), size, 0, false, SweepDirection.Clockwise);
                    path.ArcTo(new(c.X + r, c.Y), size, 0, false, SweepDirection.Clockwise);
                }
                else
                {
                    path.BeginFigure(ToScreen(loop.Points[0]), true);
                    foreach (var point in loop.Points.Skip(1)) path.LineTo(ToScreen(point));
                }
                path.EndFigure(true);
            }
        }
        context.DrawGeometry(pen.Brush, null, geometry);
    }
}
