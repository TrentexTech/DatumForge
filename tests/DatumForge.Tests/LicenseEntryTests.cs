using DatumForge.App.ViewModels;

namespace DatumForge.Tests;

public sealed class LicenseEntryTests
{
    [Fact]
    public void EveryDocumentIsPackagedAndReachable()
    {
        var entries = LicenseEntry.All;
        Assert.Equal(entries.Count, entries.Select(e => e.Name).Distinct().Count());
        var names = new HashSet<string>();
        foreach (var entry in entries)
        {
            Assert.Equal("https", new Uri(entry.Source).Scheme);
            Assert.NotEmpty(entry.Version);
            Assert.NotEmpty(entry.License);
            Assert.Contains("Copyright", entry.ReadText(), StringComparison.OrdinalIgnoreCase);
            names.Add($"Licenses.{entry.Document}.txt");
            if (!entry.HasNotices) continue;
            Assert.Contains("Copyright", entry.ReadText(true), StringComparison.OrdinalIgnoreCase);
            names.Add($"Licenses.{entry.Notices}.txt");
        }
        var packaged = typeof(LicenseEntry).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("Licenses.", StringComparison.Ordinal));
        Assert.Equal(names.Order(), packaged.Order());
    }

    [Theory]
    [InlineData("DatumForge", "MIT", "TrentexTech")]
    [InlineData("Inter", "SIL OFL 1.1", "SIL OPEN FONT LICENSE Version 1.1")]
    [InlineData("JetBrains Mono", "SIL OFL 1.1", "The JetBrains Mono Project Authors")]
    [InlineData("osifont", "LGPL-3.0 + FE", "GNU LESSER GENERAL PUBLIC LICENSE")]
    [InlineData("osifont", "LGPL-3.0 + FE", "GNU GENERAL PUBLIC LICENSE")]
    [InlineData("osifont", "LGPL-3.0 + FE", "As a special exception, if you create a document")]
    [InlineData("Avalonia", "MIT", "AvaloniaUI")]
    [InlineData("ModelContextProtocol.Core", "Apache-2.0 / MIT", "licensing transition")]
    [InlineData("ANGLE", "BSD-3-Clause", "ANGLE Project Authors")]
    public void DisplaysTheMatchingLicense(string name, string license, string text)
    {
        var entry = Assert.Single(LicenseEntry.All, e => e.Name == name);
        Assert.Equal(license, entry.License);
        Assert.Contains(text, entry.ReadText());
    }
}
