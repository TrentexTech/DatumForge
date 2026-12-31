using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace DatumForge.App;

internal static class AppFonts
{
    internal static readonly Typeface Lettering = new("fonts:Drawing#osifont, fonts:Inter#Inter");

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
