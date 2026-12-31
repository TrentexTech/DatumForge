using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App;

internal static class AppFonts
{
    private static readonly Dictionary<string, FontFamily> Bundled = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Inter"] = new("fonts:Inter#Inter"),
        ["JetBrains Mono"] = new("avares://DatumForge.App/Assets/Fonts#JetBrains Mono"),
        [FontFamilyName.DrawingDefault] = new("fonts:Drawing#osifont, fonts:Inter#Inter")
    };

    // A failed lookup can add a name to SystemFonts with a null glyph typeface.
    // Probe the collection directly so the application's default cannot mask a miss.
    private static bool CanLoad(FontFamily family)
    {
        var manager = FontManager.Current;
        try
        {
            if (family.Key is null)
                return manager.SystemFonts.TryGetGlyphTypeface(family.Name, FontStyle.Normal, FontWeight.Normal,
                    FontStretch.Normal, out var systemFace) && systemFace.GlyphCount > 0;

            if (!manager.TryGetGlyphTypeface(new Typeface(family), out var face) || face.GlyphCount == 0)
                return false;
            // An absent osifont file may still resolve to the secondary Inter face.
            return !family.FamilyNames.HasFallbacks ||
                face.FamilyName.Equals(family.FamilyNames.PrimaryFamilyName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            System.Diagnostics.Trace.TraceWarning("Cannot load font {0}: {1}", family.Name, ex.Message);
            return false;
        }
    }

    private static IEnumerable<FontFamily> Installed => FontManager.Current.SystemFonts
        .Where(font => FontFamilyName.IsValid(font.Name) && !Bundled.ContainsKey(font.Name));

    internal static IEnumerable<string> Families => Bundled.Values.Concat(Installed)
        .Where(CanLoad).Select(font => font.FamilyNames.PrimaryFamilyName)
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase);

    internal static FontFamily Resolve(string name, string fallback)
    {
        // Never parse document or settings text as a font URI. Probe only the requested family here.
        var family = Bundled.GetValueOrDefault(name) ?? Installed.FirstOrDefault(font =>
            string.Equals(font.Name, name, StringComparison.OrdinalIgnoreCase));
        if (family is not null && CanLoad(family)) return family;
        var preferred = Bundled[fallback];
        return !ReferenceEquals(preferred, family) && CanLoad(preferred) ? preferred : Bundled["Inter"];
    }

    internal static void Apply(TypographyPreferences preferences)
    {
        if (Application.Current is not { } app) return;
        var defaults = new TypographyPreferences();
        var resources = app.Resources;
        resources["DfUiFont"] = Resolve(preferences.InterfaceFont, defaults.InterfaceFont);
        resources["DfCommandFont"] = Resolve(preferences.CommandFont, defaults.CommandFont);
        resources["DfCommandSize"] = (double)preferences.CommandSize;
        resources["DfBodySize"] = (double)preferences.InterfaceSize;
        double Scale(double size) => Math.Round(size * preferences.InterfaceSize / defaults.InterfaceSize);
        resources["DfCaptionSize"] = Scale(10);
        resources["DfCompactSize"] = Scale(11);
        resources["DfDetailSize"] = Scale(12);
        resources["DfHeadingSize"] = Scale(16);
        resources["DfTitleSize"] = Scale(20);
    }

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
