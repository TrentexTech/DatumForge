using Avalonia.Data.Converters;

namespace DatumForge.App.Controls;

public static class CardStateMark
{
    public static readonly FuncValueConverter<double, double> HorizontalLength =
        new(width => Math.Clamp(width * 0.25, 14, 64));

    public static readonly FuncValueConverter<double, double> VerticalLength =
        new(height => Math.Clamp(height * 0.35, 16, 40));
}
