using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using DatumForge.Core.Editing;

namespace DatumForge.App.Controls;

public sealed class ObjectSnapIcon : Control
{
    public static readonly StyledProperty<IBrush> StrokeProperty =
        AvaloniaProperty.Register<ObjectSnapIcon, IBrush>(nameof(Stroke), Brushes.Orange);

    static ObjectSnapIcon() => AffectsRender<ObjectSnapIcon>(StrokeProperty);

    public IBrush Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    public ObjectSnapKind Kind { get; set; }

    public override void Render(DrawingContext context) => Draw(context, new Rect(Bounds.Size).Center, Kind, new Pen(Stroke, 1.6));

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
            case ObjectSnapKind.Perpendicular:
                context.DrawLine(pen, new Point(point.X - size, point.Y + 5), new Point(point.X + size, point.Y + 5));
                context.DrawLine(pen, new Point(point.X - 3, point.Y - size), new Point(point.X - 3, point.Y + 5));
                context.DrawLine(pen, new Point(point.X - 3, point.Y - 1), new Point(point.X + 3, point.Y - 1));
                context.DrawLine(pen, new Point(point.X + 3, point.Y - 1), new Point(point.X + 3, point.Y + 5));
                break;
            case ObjectSnapKind.Tangent:
                context.DrawLine(pen, new Point(point.X - size, point.Y - 5), new Point(point.X + size, point.Y - 5));
                context.DrawEllipse(null, pen, new Point(point.X, point.Y + 1), 6, 6);
                break;
            case ObjectSnapKind.Extension:
                context.DrawLine(pen, new Point(point.X - size, point.Y + size), new Point(point.X - 2, point.Y + 2));
                context.DrawLine(pen, new Point(point.X + 1, point.Y - 1), new Point(point.X + size, point.Y - size));
                context.DrawLine(pen, new Point(point.X + 1, point.Y - size), new Point(point.X + size, point.Y - size));
                context.DrawLine(pen, new Point(point.X + size, point.Y - size), new Point(point.X + size, point.Y - 1));
                break;
            case ObjectSnapKind.Parallel:
                context.DrawLine(pen, new Point(point.X - size, point.Y + 5), new Point(point.X + 3, point.Y - size));
                context.DrawLine(pen, new Point(point.X - 3, point.Y + size), new Point(point.X + size, point.Y - 5));
                break;
            case ObjectSnapKind.Nearest:
                context.DrawLine(pen, new Point(point.X - size, point.Y - 2), new Point(point.X + size, point.Y - 2));
                context.DrawLine(pen, new Point(point.X - size, point.Y + 2), new Point(point.X + size, point.Y + 2));
                break;
        }
    }
}
