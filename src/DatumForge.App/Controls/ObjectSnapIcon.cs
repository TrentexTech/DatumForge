using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DatumForge.Core.Editing;

namespace DatumForge.App.Controls;

public sealed class ObjectSnapIcon : Control
{
    private static readonly ImmutablePen MarkerPen = new(0xFFFFCA72, 1.6);

    public ObjectSnapKind Kind { get; set; }

    public override void Render(DrawingContext context) => Draw(context, new Rect(Bounds.Size).Center, Kind, MarkerPen);

    internal static void Draw(DrawingContext context, Point point, ObjectSnapKind kind, IPen pen)
    {
        const double size = 7;
        switch (kind)
        {
            case ObjectSnapKind.Endpoint:
                context.DrawRectangle(null, pen, new Rect(point.X - size, point.Y - size, size * 2, size * 2));
                break;
            case ObjectSnapKind.Midpoint:
                context.DrawLine(pen, new Point(point.X, point.Y - size), new Point(point.X + size, point.Y));
                context.DrawLine(pen, new Point(point.X + size, point.Y), new Point(point.X, point.Y + size));
                context.DrawLine(pen, new Point(point.X, point.Y + size), new Point(point.X - size, point.Y));
                context.DrawLine(pen, new Point(point.X - size, point.Y), new Point(point.X, point.Y - size));
                break;
            case ObjectSnapKind.Center:
                context.DrawEllipse(null, pen, new Rect(point.X - size, point.Y - size, size * 2, size * 2));
                break;
            case ObjectSnapKind.Intersection:
                context.DrawLine(pen, new Point(point.X - size, point.Y - size), new Point(point.X + size, point.Y + size));
                context.DrawLine(pen, new Point(point.X - size, point.Y + size), new Point(point.X + size, point.Y - size));
                break;
            case ObjectSnapKind.Quadrant:
                context.DrawLine(pen, new Point(point.X - size, point.Y), new Point(point.X + size, point.Y));
                context.DrawLine(pen, new Point(point.X, point.Y - size), new Point(point.X, point.Y + size));
                break;
            case ObjectSnapKind.Nearest:
                context.DrawLine(pen, new Point(point.X - size, point.Y - 2), new Point(point.X + size, point.Y - 2));
                context.DrawLine(pen, new Point(point.X - size, point.Y + 2), new Point(point.X + size, point.Y + 2));
                break;
        }
    }
}
