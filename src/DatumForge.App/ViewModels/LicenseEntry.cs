namespace DatumForge.App.ViewModels;

internal sealed record LicenseEntry(string Name, string Version, string License, string Description,
    string Source, string Document, string? Notices = null)
{
    public string AccessibleName => $"{Name}, {Version}, {License}";
    public bool HasNotices => Notices is not null;

    // Keep the text out of the Settings view model and load only the document being read.
    public string ReadText(bool notices = false)
    {
        var file = notices ? Notices ?? throw new InvalidOperationException("No additional notices.") : Document;
        using var stream = typeof(LicenseEntry).Assembly.GetManifestResourceStream($"Licenses.{file}.txt")
            ?? throw new InvalidOperationException($"Missing license document for {Name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public bool Matches(string query) =>
        Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        License.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Description.Contains(query, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<LicenseEntry> All { get; } =
    [
        new("DatumForge", typeof(LicenseEntry).Assembly.GetName().Version!.ToString(3), "MIT",
            "Drawing workspace, geometry and file handling.",
            "https://github.com/TrentexTech/DatumForge", "DatumForge"),
        new("Inter", "3.019", "SIL OFL 1.1",
            "Bundled typeface for the interface and fallback for drawing lettering.",
            "https://github.com/rsms/inter", "Inter"),
        new("JetBrains Mono", "2.304", "SIL OFL 1.1",
            "Bundled Regular typeface for the command line, command history and script editor.",
            "https://github.com/JetBrains/JetBrainsMono", "JetBrainsMono"),
        new("osifont", "0.1.20221020", "LGPL-3.0 + FE",
            "Drawing text, dimensions and leaders. Distributed with the GPL font exception. Source is in Fonts/source.",
            "https://github.com/hikikomori82/osifont", "Osifont"),
        new("Avalonia", "12.1.4", "MIT",
            "Desktop UI, Fluent theme, platform backends and the Avalonia.Fonts.Inter package. See Inter for the font license.",
            "https://github.com/AvaloniaUI/Avalonia", "Avalonia"),
        new("CommunityToolkit.Mvvm", "8.4.2", "MIT",
            "View model bindings, change notifications and commands.",
            "https://github.com/CommunityToolkit/dotnet", "CommunityToolkit", "CommunityToolkit-notices"),
        new("ModelContextProtocol.Core", "2.5.0", "Apache-2.0 / MIT",
            "Local MCP integration. The project explains its license transition below.",
            "https://github.com/modelcontextprotocol/csharp-sdk", "Mcp"),
        new("SkiaSharp", "3.119.4", "MIT",
            "Graphics rendering and native assets, including Skia.",
            "https://github.com/mono/SkiaSharp", "SkiaSharp", "SkiaSharp-notices"),
        new("PDFsharp", "6.2.4", "MIT",
            "Optional layer composition for vector PDF output.",
            "https://github.com/empira/PDFsharp", "PDFsharp"),
        new("System.Security.Cryptography.Pkcs", "10.0.16", "MIT",
            "Runtime dependency of PDFsharp.",
            "https://github.com/dotnet/runtime", "DotNet", "DotNet-notices"),
        new("System.Drawing.Common", "10.0.16", "MIT",
            "Windows print jobs and printer settings.",
            "https://github.com/dotnet/winforms", "DotNet", "Drawing-notices"),
        new("Microsoft.Win32.SystemEvents", "10.0.16", "MIT",
            "Windows system events for System.Drawing.Common.",
            "https://github.com/dotnet/runtime", "DotNet", "DotNet-notices"),
        new("HarfBuzzSharp", "8.3.1.3", "MIT",
            "Text shaping and native assets, including HarfBuzz.",
            "https://github.com/mono/SkiaSharp", "SkiaSharp", "SkiaSharp-notices"),
        new("ANGLE", "2.1.27548.20260419", "BSD-3-Clause",
            "Windows graphics translation through Avalonia.Angle.Windows.Natives.",
            "https://github.com/AvaloniaUI/angle", "Angle"),
        new(".NET runtime", Environment.Version.ToString(), "MIT",
            "Application runtime. The notices cover the Windows runtime bundled in the self-contained build.",
            "https://github.com/dotnet/runtime", "DotNet", "DotNet-notices"),
        new(".NET libraries", "11.0.1", "MIT",
            "Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Logging.Abstractions and System.Diagnostics.DiagnosticSource.",
            "https://github.com/dotnet/runtime", "DotNet", "RuntimeLibraries-notices"),
        new("Microsoft AI abstractions", "11.1.0", "MIT",
            "Microsoft.Extensions.AI.Abstractions provides shared interfaces for the MCP SDK.",
            "https://github.com/dotnet/extensions", "Extensions"),
        new("Recyclable memory streams", "3.0.1", "MIT",
            "Microsoft.IO.RecyclableMemoryStream provides reusable memory streams.",
            "https://github.com/microsoft/Microsoft.IO.RecyclableMemoryStream", "RecyclableMemoryStream"),
        new("MicroCom.Runtime", "0.11.6", "MIT",
            "Native component interoperability for Avalonia.",
            "https://github.com/kekekeks/MicroCom", "MicroCom"),
        new("Tmds.DBus.Protocol", "0.94.1", "MIT",
            "D-Bus communication for Linux desktop integration.",
            "https://github.com/tmds/Tmds.DBus", "Tmds"),
        new("AvaloniaUI.DiagnosticsSupport", "2.2.3", "Vendor notice",
            "Integration with Avalonia Developer Tools for debugging.",
            "https://docs.avaloniaui.net/tools/faq", "DiagnosticsSupport")
    ];
}
