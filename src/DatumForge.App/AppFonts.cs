using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using DatumForge.Core.Models;

namespace DatumForge.App;

internal static class AppFonts
{
    private static readonly Dictionary<string, FontFamily> Bundled = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Inter"] = new("fonts:Inter#Inter"),
        ["JetBrains Mono"] = new("avares://DatumForge.App/Assets/Fonts#JetBrains Mono"),
        [FontFamilyName.DrawingDefault] = new("fonts:Drawing#osifont, fonts:Inter#Inter")
    };

    internal static IEnumerable<string> Families => Bundled.Keys.Concat(
        FontManager.Current.SystemFonts.Select(font => font.Name).Where(FontFamilyName.IsValid))
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase);

    internal static FontFamily? Find(string name)
    {
        if (Bundled.TryGetValue(name, out var family)) return family;
        // Only accept an installed family. Never parse document or settings text as a font URI.
        return FontManager.Current.SystemFonts.FirstOrDefault(font =>
            string.Equals(font.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    internal static FontFamily Resolve(string name, string fallback) => Find(name) ?? Bundled[fallback];

    public static AppBuilder WithDatumForgeFonts(this AppBuilder builder) =>
        builder.WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
            .ConfigureFonts(manager => RegisterLettering(manager,
                Path.Combine(AppContext.BaseDirectory, "Fonts", "osifont-lgpl3fe.ttf")));

    internal static void RegisterLettering(FontManager manager, string path)
    {
        // The font is replaceable. Let the family list fall back to Inter if it is unavailable.
        try
        {
            manager.AddFontCollection(new EmbeddedFontCollection(new Uri("fonts:Drawing"), new Uri(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Cannot read drawing font: {0}", ex.Message);
        }
    }
}
