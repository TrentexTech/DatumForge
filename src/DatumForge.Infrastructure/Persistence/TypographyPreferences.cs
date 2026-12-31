using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

public sealed record TypographyPreferences
{
    public string InterfaceFont { get; init; } = "Inter";
    public int InterfaceSize { get; init; } = 13;
    public string CommandFont { get; init; } = "JetBrains Mono";
    public int CommandSize { get; init; } = 13;
    public DrawingLettering Drawing { get; init; } = new();

    internal TypographyPreferences Normalized()
    {
        var defaults = new TypographyPreferences();
        return this with
        {
            InterfaceFont = FontFamilyName.Normalize(InterfaceFont, defaults.InterfaceFont),
            CommandFont = FontFamilyName.Normalize(CommandFont, defaults.CommandFont),
            InterfaceSize = InterfaceSize is >= 11 and <= 16 ? InterfaceSize : defaults.InterfaceSize,
            CommandSize = CommandSize is >= 10 and <= 24 ? CommandSize : defaults.CommandSize,
            Drawing = new(FontFamilyName.Normalize(Drawing?.Family, FontFamilyName.DrawingDefault),
                Drawing?.LabelHeightMm is >= 1 and <= 25 ? Drawing.LabelHeightMm : defaults.Drawing.LabelHeightMm)
        };
    }
}

public sealed record DrawingLettering(string Family = FontFamilyName.DrawingDefault, double LabelHeightMm = 3.5)
{
    internal DimensionStyle Style => DimensionStyle.Classic with { LabelHeightMm = LabelHeightMm };
}
