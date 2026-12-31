using Avalonia;
using Avalonia.Media;

namespace DatumForge.App;

internal static class AppFonts
{
    // Use the collection registered by WithInterFont, even on systems with another Inter installed.
    public static AppBuilder WithDatumForgeFonts(this AppBuilder builder) =>
        builder.WithInterFont().With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });
}
