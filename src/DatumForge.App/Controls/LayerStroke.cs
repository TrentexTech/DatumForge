using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed class LayerStroke : Control
{
    private static readonly ImmutableDashStyle Dashed = new([8, 5], 0);
    private static readonly ImmutableDashStyle Dotted = new([1, 4], 0);
    private static readonly ImmutableDashStyle DashDot = new([8, 4, 1, 4], 0);
    private static readonly ImmutableDashStyle Center = new([12, 4, 2, 4], 0);

    internal static IDashStyle? Dashes(CadLineType type) => type switch
    {
        CadLineType.Dashed => Dashed,
        CadLineType.Dotted => Dotted,
        CadLineType.DashDot => DashDot,
        CadLineType.Center => Center,
        _ => null
    };

    public static readonly StyledProperty<CadLineType> LineTypeProperty =
        AvaloniaProperty.Register<LayerStroke, CadLineType>(nameof(LineType));
    public static readonly StyledProperty<Color> ColorProperty =
        AvaloniaProperty.Register<LayerStroke, Color>(nameof(Color), Colors.LightGray);
    public static readonly StyledProperty<double> WeightProperty =
        AvaloniaProperty.Register<LayerStroke, double>(nameof(Weight), 0.25);

    static LayerStroke() => AffectsRender<LayerStroke>(LineTypeProperty, ColorProperty, WeightProperty);

    public CadLineType LineType { get => GetValue(LineTypeProperty); set => SetValue(LineTypeProperty, value); }
    public Color Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public double Weight { get => GetValue(WeightProperty); set => SetValue(WeightProperty, value); }

    public override void Render(DrawingContext context)
    {
        if (Weight <= 0) return;
        var pen = new Pen(new SolidColorBrush(Color), Math.Clamp(Weight * 6, 1, 12), dashStyle: Dashes(LineType));
        var y = Bounds.Height / 2;
        context.DrawLine(pen, new Point(0, y), new Point(Bounds.Width, y));
    }
}
