using System.Globalization;
using Avalonia.Media;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App;

internal sealed class DrawingTextMetrics(string family = FontFamilyName.DrawingDefault)
{
    private Typeface? _face;
    public Typeface Face => _face ??= new Typeface(AppFonts.Resolve(family, FontFamilyName.DrawingDefault));

    public FormattedText Format(string content, double size, IBrush brush) =>
        new(content, CultureInfo.InvariantCulture, Avalonia.Media.FlowDirection.LeftToRight, Face, size, brush);

    // Measure at a fixed size so font rounding cannot move the label as the viewport zooms.
    public double MeasureInEms(string line) =>
        Format(line, 100, Brushes.Black).WidthIncludingTrailingWhitespace / 100;

    public void ApplyTo(DrawingCommandEngine engine)
    {
        engine.MeasureTextInEms = MeasureInEms;
        engine.LineHeightInEms = Format("Mg", 100, Brushes.Black).Height / 100;
    }
}
