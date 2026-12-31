namespace DatumForge.Core.Models;

public static class FontFamilyName
{
    public const string DrawingDefault = "osifont";

    // Files carry a single family name, never a font source URI or a fallback list.
    public static bool IsValid(string? name) =>
        name is { Length: > 0 and <= 128 } && !string.IsNullOrWhiteSpace(name) &&
        !name.AsSpan().ContainsAny("#,:/\\\";{}") && !name.Any(char.IsControl);

    public static string Normalize(string? name, string fallback) =>
        IsValid(name) ? name!.Trim() : fallback;
}
